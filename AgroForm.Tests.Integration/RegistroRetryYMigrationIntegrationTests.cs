using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Business.Utilities;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class RegistroRetryYMigrationIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public RegistroRetryYMigrationIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private static async Task SetContextAsync(SqlConnection connection, int? idLicencia, bool sistema)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = @EsSistema, @read_only = 0;
""";
        command.Parameters.AddWithValue("@IdLicencia", (object?)idLicencia ?? DBNull.Value);
        command.Parameters.AddWithValue("@EsSistema", sistema ? 1 : 0);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<SqlConnection> OpenAsync(string connectionString, int? idLicencia, bool sistema)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, idLicencia, sistema);
        return connection;
    }

    private static async Task<object?> ScalarAsync(SqlConnection connection, string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        return await command.ExecuteScalarAsync();
    }

    private static async Task ExecAsync(SqlConnection connection, string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        await command.ExecuteNonQueryAsync();
    }

    private static string ExtraerTokenDeHtml(string html)
    {
        var match = Regex.Match(html, @"token=([A-Za-z0-9_\-]+)");
        Assert.True(match.Success, "No se encontró el token en el CuerpoHtml auditado.");
        return match.Groups[1].Value;
    }

    private static string LeerScript(string fileName)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null)
        {
            var candidate = Path.Combine(root.FullName, "Script SQL", fileName);
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
            root = root.Parent;
        }
        throw new FileNotFoundException($"No se encontró Script SQL/{fileName}");
    }

    private static async Task ExecuteScriptAsync(string connectionString, string script)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        var batches = Regex.Split(script, @"(?im)^\s*GO\s*$")
            .Where(b => !string.IsNullOrWhiteSpace(b));
        foreach (var batch in batches)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync();
        }
    }

    private string MasterConnectionString
    {
        get
        {
            var builder = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
            {
                InitialCatalog = "master"
            };
            return builder.ConnectionString;
        }
    }

    private sealed class TransientTestException : Exception
    {
    }

    /// <summary>
    /// Fuerza exactamente un reintento del execution strategy para validar que los
    /// lambdas de RegistroService/LicenciaService son idempotentes tras un rollback.
    /// </summary>
    private sealed class ReintentarUnaVezStrategy : ExecutionStrategy
    {
        private int _reintentos;

        public ReintentarUnaVezStrategy(ExecutionStrategyDependencies dependencies)
            : base(dependencies, maxRetryCount: 2, maxRetryDelay: TimeSpan.FromSeconds(1))
        {
        }

        protected override bool ShouldRetryOn(Exception exception)
            => exception is TransientTestException && _reintentos++ == 0;

        protected override TimeSpan? GetNextDelay(Exception lastException) => TimeSpan.Zero;
    }

    [Fact]
    public async Task RegistroReenvioYActivacion_ConEnableRetryOnFailure_FuncionanContraSqlReal()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var email = $"retry-{sufijo}@test.local";
        var razonSocial = $"Campo Retry {sufijo}";
        var nombre = new string('N', 120); // cubre NombreContacto NVARCHAR(150) y Usuario.Nombre 150
        var accessor = new TenantScopeAccessor();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString, sql =>
                sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(30), null))
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Registro:TokenHorasVigencia"] = "24",
                ["Email:OmitirEnvios"] = "true",
                ["Email:FromName"] = "RindeCampo"
            })
            .Build();

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            // Cada operación usa su propio DbContext, igual que un request HTTP real.
            async Task<OperationResult> EjecutarAsync(Func<RegistroService, Task<OperationResult>> accion)
            {
                await using var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
                var uow = new UnitOfWork(context);
                var auditoria = new EmailAuditoriaService(uow, NullLogger<EmailAuditoriaService>.Instance, Mock.Of<IUserContext>(), accessor);
                var emailService = new EmailService(config, NullLogger<EmailService>.Instance, auditoria);
                var registroService = new RegistroService(
                    uow,
                    NullLogger<RegistroService>.Instance,
                    accessor,
                    emailService,
                    config);
                return await accion(registroService);
            }

            var registro = await EjecutarAsync(s => s.RegistrarAsync(new RegistroUsuarioRequest
            {
                Nombre = nombre,
                Email = email,
                Password = "Password123!",
                RazonSocial = razonSocial,
                AceptaTerminos = true
            }));
            Assert.True(registro.Success, registro.ErrorMessage);

            var reenvio = await EjecutarAsync(s => s.ReenviarActivacionAsync(email));
            Assert.True(reenvio.Success, reenvio.ErrorMessage);

            var duplicado = await EjecutarAsync(s => s.RegistrarAsync(new RegistroUsuarioRequest
            {
                Nombre = "Otro",
                Email = email,
                Password = "Password123!",
                RazonSocial = "Otro campo",
                AceptaTerminos = true
            }));
            Assert.False(duplicado.Success);
            Assert.Equal("EMAIL_ALREADY_EXISTS", duplicado.ErrorCode);

            // El reenvío invalidó el primer token: solo el segundo es válido.
            var cuerpos = new List<string>();
            await using (var leerMails = admin.CreateCommand())
            {
                leerMails.CommandText = """
SELECT CuerpoHtml FROM dbo.EmailEnviado
WHERE Destinatarios = @Email ORDER BY Id;
""";
                leerMails.Parameters.AddWithValue("@Email", email);
                await using var reader = await leerMails.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                    cuerpos.Add(reader.GetString(0));
            }
            Assert.Equal(2, cuerpos.Count);

            var tokenViejo = ExtraerTokenDeHtml(cuerpos[0]);
            var tokenNuevo = ExtraerTokenDeHtml(cuerpos[1]);
            Assert.NotEqual(tokenViejo, tokenNuevo);

            var activacionVieja = await EjecutarAsync(s => s.ActivarCuentaAsync(tokenViejo));
            Assert.False(activacionVieja.Success);
            Assert.Equal("INVALID_TOKEN", activacionVieja.ErrorCode);

            // Dos POST concurrentes con el mismo token: uno solo debe ganar.
            var concurrentes = await Task.WhenAll(
                EjecutarAsync(s => s.ActivarCuentaAsync(tokenNuevo)),
                EjecutarAsync(s => s.ActivarCuentaAsync(tokenNuevo)));
            Assert.Equal(1, concurrentes.Count(r => r.Success));
            Assert.Equal(1, concurrentes.Count(r => !r.Success && r.ErrorCode == "INVALID_TOKEN"));

            var segundaActivacion = await EjecutarAsync(s => s.ActivarCuentaAsync(tokenNuevo));
            Assert.False(segundaActivacion.Success);
            Assert.Equal("INVALID_TOKEN", segundaActivacion.ErrorCode);

            var emailConfirmado = await ScalarAsync(admin,
                "SELECT EmailConfirmed FROM dbo.Usuarios WHERE Email = @Email",
                ("@Email", email));
            Assert.True(Convert.ToBoolean(emailConfirmado));

            var nombreContacto = await ScalarAsync(admin,
                "SELECT NombreContacto FROM dbo.Licencias WHERE RazonSocial = @Razon",
                ("@Razon", razonSocial));
            Assert.Equal(nombre, Assert.IsType<string>(nombreContacto));
        }
        finally
        {
            await LimpiarRegistroAsync(admin, email);
        }
    }

    private static async Task LimpiarRegistroAsync(SqlConnection admin, string email)
    {
        await ExecAsync(admin, """
DECLARE @IdUsuario INT = (SELECT TOP 1 Id FROM dbo.Usuarios WHERE Email = @Email);
DECLARE @IdLicencia INT = (SELECT IdLicencia FROM dbo.Usuarios WHERE Id = @IdUsuario);

DELETE FROM dbo.EmailEnviado WHERE Destinatarios = @Email;
IF @IdUsuario IS NOT NULL
BEGIN
    DELETE FROM dbo.TokensUsuario WHERE IdUsuario = @IdUsuario;
    DELETE FROM dbo.LicenciasCultivos WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.LicenciasCatalogos WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.Usuarios WHERE Id = @IdUsuario;
    DELETE FROM dbo.Licencias WHERE Id = @IdLicencia;
END
""", ("@Email", email));
    }

    [Fact]
    public async Task RegistroService_ReintentoTransitorioTrasRollback_NoDuplicaDatos()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var email = $"retry-transitorio-{sufijo}@test.local";
        var razonSocial = $"Campo Retry Transitorio {sufijo}";
        var accessor = new TenantScopeAccessor();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString, sql =>
                sql.ExecutionStrategy(d => new ReintentarUnaVezStrategy(d)))
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Registro:TokenHorasVigencia"] = "24",
                ["Email:OmitirEnvios"] = "true"
            })
            .Build();

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            var llamadasSave = 0;
            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                context.SavingChanges += (_, _) =>
                {
                    llamadasSave++;
                    // Falla después de insertar la licencia dentro de la transacción:
                    // el rollback debe revertirla y el reintento no debe duplicarla.
                    if (llamadasSave == 2)
                        throw new TransientTestException();
                };

                var uow = new UnitOfWork(context);
                var auditoria = new EmailAuditoriaService(uow, NullLogger<EmailAuditoriaService>.Instance, Mock.Of<IUserContext>(), accessor);
                var emailService = new EmailService(config, NullLogger<EmailService>.Instance, auditoria);
                var registro = new RegistroService(
                    uow,
                    NullLogger<RegistroService>.Instance,
                    accessor,
                    emailService,
                    config);

                var resultado = await registro.RegistrarAsync(new RegistroUsuarioRequest
                {
                    Nombre = "Juan Retry",
                    Email = email,
                    Password = "Password123!",
                    RazonSocial = razonSocial,
                    AceptaTerminos = true
                });

                Assert.True(resultado.Success, resultado.ErrorMessage);
            }

            Assert.True(llamadasSave >= 3, $"Se esperaban reintentos de SaveChanges, hubo {llamadasSave}.");

            var licencias = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Licencias WHERE RazonSocial = @Razon",
                ("@Razon", razonSocial));
            var usuarios = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email",
                ("@Email", email));
            var tokens = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.TokensUsuario WHERE IdUsuario IN (SELECT Id FROM dbo.Usuarios WHERE Email = @Email)",
                ("@Email", email));
            var mails = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.EmailEnviado WHERE Destinatarios = @Email",
                ("@Email", email));
            Assert.Equal(1, licencias);
            Assert.Equal(1, usuarios);
            Assert.Equal(1, tokens);
            Assert.Equal(1, mails);
        }
        finally
        {
            await LimpiarRegistroAsync(admin, email);
        }
    }

    [Fact]
    public async Task LicenciaService_ReintentoTransitorioTrasRollback_NoDuplicaDatos()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var email = $"lic-retry-{sufijo}@test.local";
        var razonSocial = $"Licencia Retry {sufijo}";
        var accessor = new TenantScopeAccessor();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString, sql =>
                sql.ExecutionStrategy(d => new ReintentarUnaVezStrategy(d)))
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            var llamadasSave = 0;
            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                context.SavingChanges += (_, _) =>
                {
                    llamadasSave++;
                    if (llamadasSave == 2)
                        throw new TransientTestException();
                };

                var uow = new UnitOfWork(context);
                var userContext = new Mock<IUserContext>();
                userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
                var licenciaService = new LicenciaService(
                    uow,
                    NullLogger<ServiceBase<Licencia>>.Instance,
                    userContext.Object,
                    accessor);

                var licencia = new Licencia
                {
                    RazonSocial = razonSocial,
                    Activo = true,
                    TipoLicencia = EnumClass.TipoLicenciaEnum.Basica
                };

                var resultado = await licenciaService.CreateLicenseWithAdminAsync(
                    licencia, "Admin Retry", email, "Password123!");

                Assert.True(resultado.Success, resultado.ErrorMessage);
            }

            Assert.True(llamadasSave >= 3, $"Se esperaban reintentos de SaveChanges, hubo {llamadasSave}.");

            var licencias = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Licencias WHERE RazonSocial = @Razon",
                ("@Razon", razonSocial));
            var usuarios = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email",
                ("@Email", email));
            Assert.Equal(1, licencias);
            Assert.Equal(1, usuarios);
        }
        finally
        {
            await LimpiarRegistroAsync(admin, email);
        }
    }

    [Fact]
    public async Task RegistroService_CarreraEmailDuplicadoEnSqlReal_RollbackLicenciaYDevuelveEmailAlreadyExists()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var email = $"race-{sufijo}@test.local";
        var razonSocial = $"Campo Race {sufijo}";
        var accessor = new TenantScopeAccessor();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Registro:TokenHorasVigencia"] = "24"
            })
            .Build();

        var emailService = new Mock<IEmailService>();
        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            var llamadasSave = 0;
            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                // Inserta un competidor con el mismo email justo antes del INSERT del
                // usuario del registro, simulando la carrera contra IX_Usuarios_Email.
                context.SavingChanges += (_, _) =>
                {
                    llamadasSave++;
                    if (llamadasSave != 2)
                        return;

                    using var competitor = new SqlConnection(_fixture.AdminConnectionString);
                    competitor.Open();
                    using var cmd = competitor.CreateCommand();
                    cmd.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, EmailConfirmed, SuperAdmin)
VALUES (1, N'Competidor', @Email, 2, 1, N'hash', 0x00, 1, 0);
""";
                    cmd.Parameters.AddWithValue("@Email", email);
                    cmd.ExecuteNonQuery();
                };

                var uow = new UnitOfWork(context);
                var registro = new RegistroService(
                    uow,
                    NullLogger<RegistroService>.Instance,
                    accessor,
                    emailService.Object,
                    config);

                var resultado = await registro.RegistrarAsync(new RegistroUsuarioRequest
                {
                    Nombre = "Registro Race",
                    Email = email,
                    Password = "Password123!",
                    RazonSocial = razonSocial,
                    AceptaTerminos = true
                });

                Assert.False(resultado.Success);
                Assert.Equal("EMAIL_ALREADY_EXISTS", resultado.ErrorCode);
            }

            emailService.Verify(e => e.EnviarActivacionCuentaAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<int>(), It.IsAny<string?>()), Times.Never);

            var licenciasCreadas = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Licencias WHERE RazonSocial = @Razon",
                ("@Razon", razonSocial));
            var usuariosConEmail = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email",
                ("@Email", email));
            var esCompetidor = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email AND Nombre = N'Competidor'",
                ("@Email", email));
            Assert.Equal(0, licenciasCreadas);
            Assert.Equal(1, usuariosConEmail);
            Assert.Equal(1, esCompetidor);
        }
        finally
        {
            await ExecAsync(admin, """
DECLARE @IdLicencia INT = (SELECT TOP 1 Id FROM dbo.Licencias WHERE RazonSocial = @Razon);
IF @IdLicencia IS NOT NULL
BEGIN
    DELETE FROM dbo.TokensUsuario WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.LicenciasCultivos WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.LicenciasCatalogos WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.Usuarios WHERE IdLicencia = @IdLicencia;
    DELETE FROM dbo.Licencias WHERE Id = @IdLicencia;
END
DELETE FROM dbo.EmailEnviado WHERE Destinatarios = @Email;
DELETE FROM dbo.Usuarios WHERE Email = @Email;
""", ("@Razon", razonSocial), ("@Email", email));
        }
    }

    [Fact]
    public async Task Migracion_BackfillEmailConfirmedSoloEnPrimeraAplicacionYEsIdempotente()
    {
        var dbName = "AgroForm_MigTest_" + Guid.NewGuid().ToString("N")[..8];
        var master = MasterConnectionString;

        try
        {
            await ExecuteScriptAsync(master, $"CREATE DATABASE [{dbName}];");
            var baseScript = LeerScript("base_datos.sql")
                .Replace("AgroForm", dbName, StringComparison.Ordinal);
            await ExecuteScriptAsync(master, baseScript);

            var dbConnectionString = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
            {
                InitialCatalog = dbName
            }.ConnectionString;

            await using (var db = await OpenAsync(dbConnectionString, null, sistema: true))
            {
                // Simula una base existente previa a la feature: sin TokensUsuario ni
                // EmailEnviado y con Licencias.NombreContacto NVARCHAR(100).
                await ExecAsync(db, "DROP TABLE dbo.TokensUsuario;");
                await ExecAsync(db, "DROP TABLE dbo.EmailEnviado;");
                await ExecAsync(db, "ALTER TABLE dbo.Licencias ALTER COLUMN NombreContacto NVARCHAR(100) NULL;");
                await ExecAsync(db, """
SET IDENTITY_INSERT dbo.Licencias ON;
INSERT INTO dbo.Licencias (Id, RazonSocial, Activo, TipoLicencia) VALUES (1, N'Licencia Vieja', 1, 0);
SET IDENTITY_INSERT dbo.Licencias OFF;

INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, EmailConfirmed, SuperAdmin)
VALUES (1, N'Usuario Viejo', N'viejo@test.local', 0, 1, N'hash', 0x00, 0, 0),
       (1, N'Usuario Null', N'null@test.local', 0, 1, N'hash', 0x00, NULL, 0);
""");
            }

            var migrationScript = LeerScript("migracion_2026_12.sql")
                .Replace("AgroForm", dbName, StringComparison.Ordinal);
            await ExecuteScriptAsync(master, migrationScript);

            await using (var db = await OpenAsync(dbConnectionString, null, sistema: true))
            {
                var tablaCreada = Convert.ToInt32(await ScalarAsync(db,
                    "SELECT CASE WHEN OBJECT_ID(N'dbo.TokensUsuario', 'U') IS NULL THEN 0 ELSE 1 END"));
                Assert.Equal(1, tablaCreada);

                var tablaMailCreada = Convert.ToInt32(await ScalarAsync(db,
                    "SELECT CASE WHEN OBJECT_ID(N'dbo.EmailEnviado', 'U') IS NULL THEN 0 ELSE 1 END"));
                Assert.Equal(1, tablaMailCreada);

                var longitudNombreContacto = Convert.ToInt32(await ScalarAsync(db,
                    "SELECT COL_LENGTH('dbo.Licencias', 'NombreContacto')"));
                Assert.Equal(300, longitudNombreContacto);

                var viejoConfirmado = Convert.ToInt32(await ScalarAsync(db,
                    "SELECT EmailConfirmed FROM dbo.Usuarios WHERE Email = N'viejo@test.local'"));
                Assert.Equal(1, viejoConfirmado);

                var nullConfirmado = Convert.ToInt32(await ScalarAsync(db,
                    "SELECT EmailConfirmed FROM dbo.Usuarios WHERE Email = N'null@test.local'"));
                Assert.Equal(1, nullConfirmado);

                // Una cuenta pendiente creada después del primer deploy no debe
                // quedar confirmada si la migración se vuelve a ejecutar.
                await ExecAsync(db, """
INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, EmailConfirmed, SuperAdmin)
VALUES (1, N'Usuario Pendiente', N'pendiente@test.local', 0, 1, N'hash', 0x00, 0, 0);
""");
            }

            await ExecuteScriptAsync(master, migrationScript);

            await using (var db = await OpenAsync(dbConnectionString, null, sistema: true))
            {
                var pendienteConfirmado = Convert.ToInt32(await ScalarAsync(db,
                    "SELECT EmailConfirmed FROM dbo.Usuarios WHERE Email = N'pendiente@test.local'"));
                Assert.Equal(0, pendienteConfirmado);

                var viejoSigueConfirmado = Convert.ToInt32(await ScalarAsync(db,
                    "SELECT EmailConfirmed FROM dbo.Usuarios WHERE Email = N'viejo@test.local'"));
                Assert.Equal(1, viejoSigueConfirmado);
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var masterConn = new SqlConnection(master);
            await masterConn.OpenAsync();
            await using var drop = masterConn.CreateCommand();
            drop.CommandText = $"""
IF DB_ID(N'{dbName}') IS NOT NULL
BEGIN
    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{dbName}];
END
""";
            await drop.ExecuteNonQueryAsync();
        }
    }
}
