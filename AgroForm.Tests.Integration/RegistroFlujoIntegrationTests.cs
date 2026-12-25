using System.Security.Cryptography;
using System.Text;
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
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class RegistroFlujoIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public RegistroFlujoIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private static IConfiguration CrearConfiguracion() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Registro:TokenHorasVigencia"] = "24",
                ["Email:OmitirEnvios"] = "true"
            })
            .Build();

    private DbContextOptions<AppDbContext> CrearOpciones(ITenantScopeAccessor accessor) =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

    private static RegistroService CrearRegistroService(
        IUnitOfWork unitOfWork,
        ITenantScopeAccessor accessor,
        IConfiguration configuration)
    {
        var auditoria = new EmailAuditoriaService(unitOfWork, NullLogger<EmailAuditoriaService>.Instance, Mock.Of<IUserContext>(), accessor);
        var emailService = new EmailService(configuration, NullLogger<EmailService>.Instance, auditoria);
        return new RegistroService(
            unitOfWork,
            NullLogger<RegistroService>.Instance,
            accessor,
            emailService,
            configuration);
    }

    private async Task<SqlConnection> OpenAdminSystemAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await SetSessionContextAsync(connection, idLicencia: null, sistema: true);
        return connection;
    }

    private static async Task SetSessionContextAsync(SqlConnection connection, int? idLicencia, bool sistema)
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

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);

        var value = await command.ExecuteScalarAsync();
        return value == null || value == DBNull.Value ? 0 : Convert.ToInt64(value);
    }

    private static async Task CleanupAsync(SqlConnection admin, string email, string razonSocial)
    {
        await using var command = admin.CreateCommand();
        command.CommandText = """
DELETE FROM dbo.EmailEnviado WHERE Destinatarios = @Email;

DELETE FROM dbo.TokensUsuario
WHERE IdUsuario IN (SELECT Id FROM dbo.Usuarios WHERE Email = @Email)
   OR IdLicencia IN (SELECT Id FROM dbo.Licencias WHERE RazonSocial = @RazonSocial);

DELETE FROM dbo.LicenciasCultivos
WHERE IdLicencia IN (SELECT Id FROM dbo.Licencias WHERE RazonSocial = @RazonSocial);

DELETE FROM dbo.LicenciasCatalogos
WHERE IdLicencia IN (SELECT Id FROM dbo.Licencias WHERE RazonSocial = @RazonSocial);

DELETE FROM dbo.Usuarios WHERE Email = @Email;

DELETE FROM dbo.Licencias WHERE RazonSocial = @RazonSocial;
""";
        command.Parameters.AddWithValue("@Email", email);
        command.Parameters.AddWithValue("@RazonSocial", razonSocial);
        await command.ExecuteNonQueryAsync();
    }

    private static string HashToken(string token)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string ExtraerToken(string html)
    {
        const string marker = "/Access/Activar?token=";
        var inicio = html.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(inicio >= 0, "No se encontró el enlace de activación en el cuerpo del mail.");
        inicio += marker.Length;

        var fin = inicio;
        while (fin < html.Length
               && (char.IsLetterOrDigit(html[fin]) || html[fin] == '-' || html[fin] == '_'))
        {
            fin++;
        }

        return html[inicio..fin];
    }

    [Fact]
    public async Task RegistroPublicoYActivacion_ConSqlRealRls_CreaTodoAuditaMailYActivaCuenta()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var email = $"registro-{sufijo}@test.local";
        var razonSocial = $"Estancia IT {sufijo}";
        var accessor = new TenantScopeAccessor();
        var options = CrearOpciones(accessor);
        var configuracion = CrearConfiguracion();
        await using var admin = await OpenAdminSystemAsync();

        try
        {
            var request = new RegistroUsuarioRequest
            {
                Nombre = "  Juan Integración  ",
                Email = $"  {email.ToUpperInvariant()}  ",
                Password = "Password123!",
                RazonSocial = $"  {razonSocial}  ",
                Telefono = "  +5493410000000  ",
                AceptaTerminos = true
            };

            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var unitOfWork = new UnitOfWork(context);
                var service = CrearRegistroService(unitOfWork, accessor, configuracion);

                var result = await service.RegistrarAsync(request);

                Assert.True(result.Success);
            }

            var idLicencia = await ScalarLongAsync(
                admin,
                "SELECT Id FROM dbo.Licencias WHERE RazonSocial = @RazonSocial",
                ("@RazonSocial", razonSocial));
            var idUsuario = await ScalarLongAsync(
                admin,
                "SELECT Id FROM dbo.Usuarios WHERE Email = @Email",
                ("@Email", email));

            Assert.True(idLicencia > 2);
            Assert.True(idUsuario > 3);

            string rawToken;
            using (accessor.BeginSystemScope("verificación registro SQL"))
            {
                await using var verifyContext = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);

                var licencia = await verifyContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == idLicencia);
                Assert.Equal(razonSocial, licencia.RazonSocial);
                Assert.Equal("Juan Integración", licencia.NombreContacto);
                Assert.Equal("+5493410000000", licencia.NumeroContacto);
                Assert.Equal(TipoLicenciaEnum.Basica, licencia.TipoLicencia);
                Assert.True(licencia.Activo);
                Assert.False(licencia.EsPrueba);
                Assert.Null(licencia.FechaFinPrueba);
                Assert.True(licencia.EsPlanGratuito);
                Assert.Equal("registro-web", licencia.RegistrationUser);
                Assert.NotNull(licencia.RegistrationDate);

                var usuario = await verifyContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == idUsuario);
                Assert.Equal((int)idLicencia, usuario.IdLicencia);
                Assert.Equal("Juan Integración", usuario.Nombre);
                Assert.Equal(email, usuario.Email);
                Assert.Equal("+5493410000000", usuario.PhoneNumber);
                Assert.Equal(Roles.Administrador, usuario.Rol);
                Assert.True(usuario.Activo);
                Assert.False(usuario.EmailConfirmed);
                Assert.False(usuario.SuperAdmin);
                Assert.Equal((int)Monedas.DolarOficial, usuario.IdMonedaReferencia);
                Assert.False(string.IsNullOrWhiteSpace(usuario.PasswordHash));
                Assert.NotNull(usuario.PasswordSalt);
                Assert.Empty(usuario.PasswordSalt);
                Assert.Equal("registro-web", usuario.RegistrationUser);
                Assert.NotNull(usuario.RegistrationDate);

                var token = await verifyContext.TokensUsuario.AsNoTracking().SingleAsync(t => t.IdUsuario == idUsuario);
                Assert.Equal((int)idLicencia, token.IdLicencia);
                Assert.Equal(TipoTokenUsuario.ActivacionCuenta, token.Tipo);
                Assert.Null(token.FechaUso);
                Assert.Equal("registro-web", token.RegistrationUser);
                Assert.InRange((token.FechaExpiracion - token.FechaCreacion).TotalHours, 23.999, 24.001);

                var globalCultivos = await verifyContext.Cultivos.CountAsync(c => c.IdLicencia == null);
                var licenciaCultivos = await verifyContext.LicenciasCultivos.AsNoTracking()
                    .Where(l => l.IdLicencia == idLicencia)
                    .ToListAsync();
                Assert.True(globalCultivos >= 1);
                Assert.Equal(globalCultivos, licenciaCultivos.Count);
                Assert.All(licenciaCultivos, lc => Assert.True(lc.Activo));

                var globalCatalogos = await verifyContext.Catalogos.CountAsync(c => c.IdLicencia == null);
                var licenciaCatalogos = await verifyContext.LicenciasCatalogos.AsNoTracking()
                    .Where(l => l.IdLicencia == idLicencia)
                    .ToListAsync();
                Assert.True(globalCatalogos >= 1);
                Assert.Equal(globalCatalogos, licenciaCatalogos.Count);
                Assert.All(licenciaCatalogos, lc => Assert.True(lc.Activo));

                var mail = await verifyContext.EmailsEnviados.AsNoTracking()
                    .SingleAsync(e => e.Destinatarios == email);
                Assert.Equal(TipoEmail.ActivacionCuenta, mail.Tipo);
                Assert.Equal(EstadoEmailEnviado.Omitido, mail.Estado);
                Assert.Contains("Envío omitido", mail.Error);
                Assert.Equal("RindeCampo", mail.Emisor);
                Assert.Equal($"Licencia:{idLicencia};Usuario:{idUsuario}", mail.Referencia);
                Assert.Equal("Activá tu cuenta en RindeCampo", mail.Asunto);
                Assert.Contains("https://app.agroform.test/Access/Activar?token=", mail.CuerpoHtml);
                Assert.Contains("https://app.agroform.test/images/logo.png", mail.CuerpoHtml);
                Assert.Contains("24 horas", mail.CuerpoHtml);
                Assert.NotEqual(default, mail.Fecha);

                rawToken = ExtraerToken(mail.CuerpoHtml);
                Assert.False(string.IsNullOrWhiteSpace(rawToken));
                Assert.Equal(HashToken(rawToken), token.TokenHash);
            }

            await using (var appConnection = new SqlConnection(_fixture.AppConnectionString))
            {
                await appConnection.OpenAsync();
                await SetSessionContextAsync(appConnection, 1, sistema: false);

                Assert.Equal(0, await ScalarLongAsync(
                    appConnection,
                    "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email",
                    ("@Email", email)));
                Assert.Equal(0, await ScalarLongAsync(
                    appConnection,
                    "SELECT COUNT(*) FROM dbo.TokensUsuario WHERE IdUsuario = @IdUsuario",
                    ("@IdUsuario", idUsuario)));
            }

            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var unitOfWork = new UnitOfWork(context);
                var service = CrearRegistroService(unitOfWork, accessor, configuracion);

                var activacion = await service.ActivarCuentaAsync(rawToken);

                Assert.True(activacion.Success);
            }

            using (accessor.BeginSystemScope("verificación activación SQL"))
            {
                await using var verifyContext = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);

                var usuario = await verifyContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == idUsuario);
                Assert.True(usuario.EmailConfirmed);
                Assert.Equal("registro-web", usuario.ModificationUser);
                Assert.NotNull(usuario.ModificationDate);

                var token = await verifyContext.TokensUsuario.AsNoTracking().SingleAsync(t => t.IdUsuario == idUsuario);
                Assert.NotNull(token.FechaUso);
                Assert.Equal("registro-web", token.ModificationUser);
                Assert.NotNull(token.ModificationDate);
            }

            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var unitOfWork = new UnitOfWork(context);
                var service = CrearRegistroService(unitOfWork, accessor, configuracion);

                var segundoUso = await service.ActivarCuentaAsync(rawToken);

                Assert.False(segundoUso.Success);
                Assert.Equal("INVALID_TOKEN", segundoUso.ErrorCode);
            }
        }
        finally
        {
            await CleanupAsync(admin, email, razonSocial);
        }
    }

    [Fact]
    public async Task RegistroPublico_EmailDuplicadoEnSqlReal_DevuelveEmailAlreadyExistsYSinSegundaFila()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var email = $"duplicado-{sufijo}@test.local";
        var razonSocial = $"Estancia Dup IT {sufijo}";
        var accessor = new TenantScopeAccessor();
        var options = CrearOpciones(accessor);
        var configuracion = CrearConfiguracion();
        await using var admin = await OpenAdminSystemAsync();

        try
        {
            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var unitOfWork = new UnitOfWork(context);
                var service = CrearRegistroService(unitOfWork, accessor, configuracion);
                var primero = await service.RegistrarAsync(new RegistroUsuarioRequest
                {
                    Nombre = "Primero",
                    Email = email,
                    Password = "Password123!",
                    RazonSocial = razonSocial,
                    AceptaTerminos = true
                });
                Assert.True(primero.Success);
            }

            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var unitOfWork = new UnitOfWork(context);
                var service = CrearRegistroService(unitOfWork, accessor, configuracion);
                var segundo = await service.RegistrarAsync(new RegistroUsuarioRequest
                {
                    Nombre = "Segundo",
                    Email = $"  {email.ToUpperInvariant()}  ",
                    Password = "Password123!",
                    RazonSocial = razonSocial,
                    AceptaTerminos = true
                });

                Assert.False(segundo.Success);
                Assert.Equal("EMAIL_ALREADY_EXISTS", segundo.ErrorCode);
                Assert.Equal("El email ya está registrado.", segundo.ErrorMessage);
            }

            Assert.Equal(1, await ScalarLongAsync(
                admin,
                "SELECT COUNT(*) FROM dbo.Licencias WHERE RazonSocial = @RazonSocial",
                ("@RazonSocial", razonSocial)));
            Assert.Equal(1, await ScalarLongAsync(
                admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email",
                ("@Email", email)));
            Assert.Equal(1, await ScalarLongAsync(
                admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email AND Nombre = N'Primero'",
                ("@Email", email)));
            Assert.Equal(0, await ScalarLongAsync(
                admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE Email = @Email AND Nombre = N'Segundo'",
                ("@Email", email)));
            Assert.Equal(1, await ScalarLongAsync(
                admin,
                "SELECT COUNT(*) FROM dbo.TokensUsuario WHERE IdUsuario IN (SELECT Id FROM dbo.Usuarios WHERE Email = @Email)",
                ("@Email", email)));
            Assert.Equal(1, await ScalarLongAsync(
                admin,
                "SELECT COUNT(*) FROM dbo.EmailEnviado WHERE Destinatarios = @Email",
                ("@Email", email)));
        }
        finally
        {
            await CleanupAsync(admin, email, razonSocial);
        }
    }
}
