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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class RegistroMailsIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public RegistroMailsIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static async Task<long> ScalarAsync(SqlConnection connection, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task TokensUsuario_TieneRlsEstrictaYBloqueaEscrituraCruzada()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var hash1 = $"hash1-{sufijo}";
        var hash2 = $"hash2-{sufijo}";

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            var usuario1 = await ScalarAsync(admin,
                "SELECT Id FROM dbo.Usuarios WHERE Email = N'u1@test.local'");
            var usuario2 = await ScalarAsync(admin,
                "SELECT Id FROM dbo.Usuarios WHERE Email = N'u2@test.local'");

            await using (var insert = admin.CreateCommand())
            {
                insert.CommandText = """
INSERT INTO dbo.TokensUsuario (IdLicencia, IdUsuario, Tipo, TokenHash, FechaCreacion, FechaExpiracion)
VALUES (1, @IdUsuario1, N'Integracion', @Hash1, SYSUTCDATETIME(), DATEADD(HOUR, 1, SYSUTCDATETIME()));

INSERT INTO dbo.TokensUsuario (IdLicencia, IdUsuario, Tipo, TokenHash, FechaCreacion, FechaExpiracion)
VALUES (2, @IdUsuario2, N'Integracion', @Hash2, SYSUTCDATETIME(), DATEADD(HOUR, 1, SYSUTCDATETIME()));
""";
                insert.Parameters.AddWithValue("@IdUsuario1", usuario1);
                insert.Parameters.AddWithValue("@IdUsuario2", usuario2);
                insert.Parameters.AddWithValue("@Hash1", hash1);
                insert.Parameters.AddWithValue("@Hash2", hash2);
                await insert.ExecuteNonQueryAsync();
            }

            await using var app = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);
            var visiblesLicencia1 = await ScalarAsync(app,
                "SELECT COUNT(*) FROM dbo.TokensUsuario WHERE Tipo = N'Integracion'");
            Assert.Equal(1, visiblesLicencia1);

            await using (var insertAjeno = app.CreateCommand())
            {
                insertAjeno.CommandText = """
INSERT INTO dbo.TokensUsuario (IdLicencia, IdUsuario, Tipo, TokenHash, FechaCreacion, FechaExpiracion)
VALUES (2, @IdUsuario2, N'Integracion', @Hash, SYSUTCDATETIME(), DATEADD(HOUR, 1, SYSUTCDATETIME()));
""";
                insertAjeno.Parameters.AddWithValue("@IdUsuario2", usuario2);
                insertAjeno.Parameters.AddWithValue("@Hash", $"hash3-{sufijo}");
                await Assert.ThrowsAsync<SqlException>(() => insertAjeno.ExecuteNonQueryAsync());
            }

            await using var sinContexto = await OpenAsync(_fixture.AppConnectionString, null, sistema: false);
            var visiblesSinContexto = await ScalarAsync(sinContexto,
                "SELECT COUNT(*) FROM dbo.TokensUsuario WHERE Tipo = N'Integracion'");
            Assert.Equal(0, visiblesSinContexto);
        }
        finally
        {
            await using var cleanup = admin.CreateCommand();
            cleanup.CommandText = """
DELETE FROM dbo.TokensUsuario WHERE TokenHash = @Hash1 OR TokenHash = @Hash2 OR TokenHash = @Hash3;
""";
            cleanup.Parameters.AddWithValue("@Hash1", hash1);
            cleanup.Parameters.AddWithValue("@Hash2", hash2);
            cleanup.Parameters.AddWithValue("@Hash3", $"hash3-{sufijo}");
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    private static IUserContext CrearUserContextSuperAdmin()
    {
        var userContext = new Mock<IUserContext>();
        userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
        return userContext.Object;
    }

    [Fact]
    public async Task EmailEnviado_RequiereSystemScopeYAppNoTienePermiso()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var destinatario = $"integracion-{sufijo}@test.local";

        await using var appLicencia1 = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);
        try
        {
            await using (var select = appLicencia1.CreateCommand())
            {
                select.CommandText = "SELECT COUNT(*) FROM dbo.EmailEnviado;";
                await Assert.ThrowsAsync<SqlException>(() => select.ExecuteScalarAsync());
            }

            await using (var insert = appLicencia1.CreateCommand())
            {
                insert.CommandText = """
INSERT INTO dbo.EmailEnviado (Fecha, Tipo, Destinatarios, Asunto, CuerpoHtml, Estado, Emisor)
VALUES (SYSUTCDATETIME(), N'Integracion', @Destinatario, N'Asunto integración', N'<p>Hola</p>', N'Enviado', N'RindeCampo');
""";
                insert.Parameters.AddWithValue("@Destinatario", destinatario);
                await Assert.ThrowsAsync<SqlException>(() => insert.ExecuteNonQueryAsync());
            }

            await using var system = await OpenAsync(_fixture.SystemConnectionString, null, sistema: true);
            await using (var insertSystem = system.CreateCommand())
            {
                insertSystem.CommandText = """
INSERT INTO dbo.EmailEnviado (Fecha, Tipo, Destinatarios, Asunto, CuerpoHtml, Estado, Emisor)
VALUES (SYSUTCDATETIME(), N'Integracion', @Destinatario, N'Asunto integración', N'<p>Hola</p>', N'Enviado', N'RindeCampo');
""";
                insertSystem.Parameters.AddWithValue("@Destinatario", destinatario);
                await insertSystem.ExecuteNonQueryAsync();
            }

            var visibles = await ScalarAsync(system,
                "SELECT COUNT(*) FROM dbo.EmailEnviado WHERE Destinatarios = @Destinatario",
                ("@Destinatario", destinatario));
            Assert.Equal(1, visibles);
        }
        finally
        {
            // El login de aplicación no tiene DELETE sobre EmailEnviado:
            // la limpieza del test usa la conexión administradora.
            await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
            await using var cleanup = admin.CreateCommand();
            cleanup.CommandText = "DELETE FROM dbo.EmailEnviado WHERE Destinatarios = @Destinatario;";
            cleanup.Parameters.AddWithValue("@Destinatario", destinatario);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task EmailService_ConOmitirEnvios_AuditaEnEmailEnviadoSqlReal()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var destinatario = $"mail-{sufijo}@test.local";
        var accessor = new TenantScopeAccessor();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true"
            })
            .Build();

        await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
        {
            var uow = new UnitOfWork(context);
            var auditoria = new EmailAuditoriaService(
                uow,
                NullLogger<EmailAuditoriaService>.Instance,
                Mock.Of<IUserContext>(),
                accessor);
            var emailService = new EmailService(configuration, NullLogger<EmailService>.Instance, auditoria);

            await emailService.EnviarActivacionCuentaAsync(
                destinatario, "Juan", "https://app.agroform.test/Access/Activar?token=abc123", 24,
                "Licencia:0;Usuario:0");
        }

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            var cantidad = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.EmailEnviado WHERE Destinatarios = @Destinatario",
                ("@Destinatario", destinatario));
            Assert.Equal(1, cantidad);

            await using var verifyContext = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
            var verifyUow = new UnitOfWork(verifyContext);
            var verifyAuditoria = new EmailAuditoriaService(
                verifyUow,
                NullLogger<EmailAuditoriaService>.Instance,
                CrearUserContextSuperAdmin(),
                accessor);
            var resumenes = await verifyAuditoria.ListarAsync(new EmailEnviadoFiltro { Texto = destinatario });
            var resumen = Assert.Single(resumenes);

            var mail = await verifyAuditoria.ObtenerAsync(resumen.Id);
            Assert.NotNull(mail);
            Assert.Equal(TipoEmail.ActivacionCuenta, mail!.Tipo);
            Assert.Equal(EstadoEmailEnviado.Omitido, mail.Estado);
            Assert.Contains("token=abc123", mail.CuerpoHtml);
        }
        finally
        {
            await using var cleanup = admin.CreateCommand();
            cleanup.CommandText = "DELETE FROM dbo.EmailEnviado WHERE Destinatarios = @Destinatario;";
            cleanup.Parameters.AddWithValue("@Destinatario", destinatario);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task TokensUsuario_UpdateYDeleteCruzados_NoAfectanFilasDeOtraLicencia()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var hash = $"rls-write-{sufijo}";

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            var usuario2 = await ScalarAsync(admin,
                "SELECT Id FROM dbo.Usuarios WHERE Email = N'u2@test.local'");

            await using (var insert = admin.CreateCommand())
            {
                insert.CommandText = """
INSERT INTO dbo.TokensUsuario (IdLicencia, IdUsuario, Tipo, TokenHash, FechaCreacion, FechaExpiracion)
VALUES (2, @IdUsuario, N'Integracion', @Hash, SYSUTCDATETIME(), DATEADD(HOUR, 1, SYSUTCDATETIME()));
""";
                insert.Parameters.AddWithValue("@IdUsuario", usuario2);
                insert.Parameters.AddWithValue("@Hash", hash);
                await insert.ExecuteNonQueryAsync();
            }

            await using var app = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);

            var afectadasUpdate = 0;
            try
            {
                await using var update = app.CreateCommand();
                update.CommandText = "UPDATE dbo.TokensUsuario SET FechaUso = SYSUTCDATETIME() WHERE TokenHash = @Hash;";
                update.Parameters.AddWithValue("@Hash", hash);
                afectadasUpdate = await update.ExecuteNonQueryAsync();
            }
            catch (SqlException)
            {
                afectadasUpdate = 0;
            }
            Assert.Equal(0, afectadasUpdate);

            var afectadasDelete = 0;
            try
            {
                await using var delete = app.CreateCommand();
                delete.CommandText = "DELETE FROM dbo.TokensUsuario WHERE TokenHash = @Hash;";
                delete.Parameters.AddWithValue("@Hash", hash);
                afectadasDelete = await delete.ExecuteNonQueryAsync();
            }
            catch (SqlException)
            {
                afectadasDelete = 0;
            }
            Assert.Equal(0, afectadasDelete);

            var sigueExistiendo = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.TokensUsuario WHERE TokenHash = @Hash",
                ("@Hash", hash));
            Assert.Equal(1, sigueExistiendo);
        }
        finally
        {
            await using var cleanup = admin.CreateCommand();
            cleanup.CommandText = "DELETE FROM dbo.TokensUsuario WHERE TokenHash = @Hash;";
            cleanup.Parameters.AddWithValue("@Hash", hash);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task TokensUsuario_UpdatePropioPermitidoYMoveDeLicenciaBloqueadoPorRls()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var hash = $"rls-own-{sufijo}";

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            var usuario1 = await ScalarAsync(admin,
                "SELECT Id FROM dbo.Usuarios WHERE Email = N'u1@test.local'");

            await using (var insert = admin.CreateCommand())
            {
                insert.CommandText = """
INSERT INTO dbo.TokensUsuario (IdLicencia, IdUsuario, Tipo, TokenHash, FechaCreacion, FechaExpiracion)
VALUES (1, @IdUsuario, N'Integracion', @Hash, SYSUTCDATETIME(), DATEADD(HOUR, 1, SYSUTCDATETIME()));
""";
                insert.Parameters.AddWithValue("@IdUsuario", usuario1);
                insert.Parameters.AddWithValue("@Hash", hash);
                await insert.ExecuteNonQueryAsync();
            }

            await using var app = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);

            await using (var mover = app.CreateCommand())
            {
                mover.CommandText = "UPDATE dbo.TokensUsuario SET IdLicencia = 2 WHERE TokenHash = @Hash;";
                mover.Parameters.AddWithValue("@Hash", hash);
                await Assert.ThrowsAsync<SqlException>(() => mover.ExecuteNonQueryAsync());
            }

            await using (var propio = app.CreateCommand())
            {
                propio.CommandText = "UPDATE dbo.TokensUsuario SET FechaUso = SYSUTCDATETIME() WHERE TokenHash = @Hash;";
                propio.Parameters.AddWithValue("@Hash", hash);
                Assert.Equal(1, await propio.ExecuteNonQueryAsync());
            }

            await using (var borrar = app.CreateCommand())
            {
                borrar.CommandText = "DELETE FROM dbo.TokensUsuario WHERE TokenHash = @Hash;";
                borrar.Parameters.AddWithValue("@Hash", hash);
                Assert.Equal(1, await borrar.ExecuteNonQueryAsync());
            }

            var restantes = await ScalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.TokensUsuario WHERE TokenHash = @Hash",
                ("@Hash", hash));
            Assert.Equal(0, restantes);
        }
        finally
        {
            await using var cleanup = admin.CreateCommand();
            cleanup.CommandText = "DELETE FROM dbo.TokensUsuario WHERE TokenHash = @Hash;";
            cleanup.Parameters.AddWithValue("@Hash", hash);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
