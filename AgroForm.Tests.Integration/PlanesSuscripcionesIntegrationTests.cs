using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class PlanesSuscripcionesIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public PlanesSuscripcionesIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private AppDbContext CrearContexto(TenantScopeAccessor accessor)
    {
        var connectionString = new SqlConnectionStringBuilder(_fixture.AppConnectionString)
        {
            PersistSecurityInfo = true
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int idLicencia)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("it-mp");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.IsAuthenticated).Returns(true);
        return mock.Object;
    }

    private static async Task<object?> ScalarAsync(string connectionString, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        return await command.ExecuteScalarAsync();
    }

    private static async Task EjecutarAsync(string connectionString, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task PlanesSeedYTablasSuscripcion_ExistenConRlsYAislamiento()
    {
        var planes = await ScalarAsync(
            _fixture.AppConnectionString,
            "SELECT COUNT(*) FROM dbo.PlanesLicencia WHERE Codigo IN (N'Gratuito', N'Premium', N'AsesorEmpresa')");
        Assert.Equal(3, Convert.ToInt32(planes));

        var precioPremium = await ScalarAsync(
            _fixture.AppConnectionString,
            "SELECT PrecioMensual FROM dbo.PlanesLicencia WHERE Codigo = N'Premium'");
        Assert.Equal(29900m, Convert.ToDecimal(precioPremium));

        var limitesGratuito = await ScalarAsync(
            _fixture.AppConnectionString,
            "SELECT CONCAT(MaxCampos, '|', MaxHectareas, '|', MaxLotes, '|', MaxUsuarios, '|', MaxCampanias, '|', MaxPdfPorCampania, '|', PermiteMarcaAsesor) FROM dbo.PlanesLicencia WHERE Codigo = N'Gratuito'");
        Assert.Equal("1|200.00|10|1|1|1|0", Convert.ToString(limitesGratuito));

        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var licenciaA = Convert.ToInt32(await ScalarAsync(
            _fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito) OUTPUT INSERTED.Id VALUES (@R, 1, 0, 1);",
            ("@R", $"Plan IT A {sufijo}")));
        var licenciaB = Convert.ToInt32(await ScalarAsync(
            _fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito) OUTPUT INSERTED.Id VALUES (@R, 1, 0, 1);",
            ("@R", $"Plan IT B {sufijo}")));

        await EjecutarAsync(
            _fixture.AdminConnectionString,
            """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
INSERT INTO dbo.SuscripcionesMercadoPago (IdLicencia, PreapprovalId, ExternalReference, Estado, Monto, Moneda, FrecuenciaMeses)
VALUES (@LicenciaA, @PreapprovalA, @RefA, 'authorized', 29900, 'ARS', 1);
INSERT INTO dbo.SuscripcionesMercadoPago (IdLicencia, PreapprovalId, ExternalReference, Estado, Monto, Moneda, FrecuenciaMeses)
VALUES (@LicenciaB, @PreapprovalB, @RefB, 'authorized', 59900, 'ARS', 1);
""",
            ("@LicenciaA", licenciaA), ("@LicenciaB", licenciaB),
            ("@PreapprovalA", $"preapproval-a-{sufijo}"), ("@PreapprovalB", $"preapproval-b-{sufijo}"),
            ("@RefA", $"ref-a-{sufijo}"), ("@RefB", $"ref-b-{sufijo}"));

        var visiblesA = await ScalarAsync(
            _fixture.AppConnectionString,
            """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=@Licencia, @read_only=0;
SELECT COUNT(*) FROM dbo.SuscripcionesMercadoPago WHERE PreapprovalId IN (@PreapprovalA, @PreapprovalB);
""",
            ("@Licencia", licenciaA), ("@PreapprovalA", $"preapproval-a-{sufijo}"), ("@PreapprovalB", $"preapproval-b-{sufijo}"));
        Assert.Equal(1, Convert.ToInt32(visiblesA));

        // Un INSERT de suscripción con IdLicencia ajena debe ser bloqueado por RLS.
        var error = await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(
            _fixture.AppConnectionString,
            """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=@Licencia, @read_only=0;
INSERT INTO dbo.SuscripcionesMercadoPago (IdLicencia, PreapprovalId, ExternalReference, Estado, Monto, Moneda, FrecuenciaMeses)
VALUES (@OtraLicencia, @Preapproval, @Ref, 'authorized', 100, 'ARS', 1);
""",
            ("@Licencia", licenciaA), ("@OtraLicencia", licenciaB),
            ("@Preapproval", $"preapproval-x-{sufijo}"), ("@Ref", $"ref-x-{sufijo}")));
        Assert.Contains("block predicate", error.Message, StringComparison.OrdinalIgnoreCase);

        await EjecutarAsync(
            _fixture.AdminConnectionString,
            """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.SuscripcionesMercadoPago WHERE IdLicencia IN (@A, @B);
DELETE FROM dbo.Licencias WHERE Id IN (@A, @B);
""",
            ("@A", licenciaA), ("@B", licenciaB));
    }

    [Fact]
    public async Task VigenciaSuscripcion_EnSql_ActualizaGraciaNotificaYAuditaEnSystemScope()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = Convert.ToInt32(await ScalarAsync(
            _fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito) OUTPUT INSERTED.Id VALUES (@R, 1, 0, 0);",
            ("@R", $"Vigencia IT {sufijo}")));
        var preapprovalId = $"pre-vig-{sufijo}";
        var ahora = new DateTime(2026, 12, 23, 10, 0, 0);

        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
INSERT INTO dbo.SuscripcionesMercadoPago (IdLicencia, PreapprovalId, ExternalReference, Estado, Monto, Moneda, FrecuenciaMeses, FechaFinPeriodo)
VALUES (@L, @Pre, @Ref, 'authorized', 29900, 'ARS', 1, @Fin);
INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
VALUES (@L, 'Admin Vigencia', @Email, 0, 1, 'hash', 0x00, 0);
""", ("@L", idLicencia), ("@Pre", preapprovalId), ("@Ref", $"licencia-{idLicencia}-{sufijo}"),
            ("@Fin", ahora.AddDays(-1)), ("@Email", $"vig-{sufijo}@test.local"));

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, null, 1, "it-vig", false)))
            {
                await using var context = CrearContexto(accessor);
                var uow = new UnitOfWork(context);
                var email = new Mock<IEmailService>();
                var service = new SuscripcionVigenciaService(
                    uow,
                    NullLogger<SuscripcionVigenciaService>.Instance,
                    accessor,
                    email.Object,
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["MercadoPago:GraciaDias"] = "5"
                    }).Build());

                Assert.Equal(1, await service.EvaluarAsync(ahora));
                email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                    $"vig-{sufijo}@test.local", "Admin Vigencia", It.IsAny<string>(),
                    It.Is<string>(m => m.Contains("renovación")), $"Licencia:{idLicencia}"), Times.Once);
            }

            await using var verificacion = new SqlConnection(_fixture.AdminConnectionString);
            await verificacion.OpenAsync();
            await using (var cmd = verificacion.CreateCommand())
            {
                cmd.CommandText = """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
SELECT CONCAT(
    (SELECT COUNT(*) FROM dbo.Notificaciones WHERE IdLicencia = @L AND Tipo = 2),
    '|',
    (SELECT COUNT(*) FROM dbo.AuditoriaAdmin WHERE IdLicenciaAfectada = @L AND Accion = N'Suscripción en período de gracia'),
    '|',
    (SELECT CASE WHEN GraciaHasta IS NOT NULL THEN 1 ELSE 0 END FROM dbo.SuscripcionesMercadoPago WHERE PreapprovalId = @Pre));
""";
                cmd.Parameters.AddWithValue("@L", idLicencia);
                cmd.Parameters.AddWithValue("@Pre", preapprovalId);
                Assert.Equal("1|1|1", Convert.ToString(await cmd.ExecuteScalarAsync()));
            }
        }
        finally
        {
            await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.Notificaciones WHERE IdLicencia = @L;
DELETE FROM dbo.AuditoriaAdmin WHERE IdLicenciaAfectada = @L;
DELETE FROM dbo.SuscripcionesMercadoPago WHERE PreapprovalId = @Pre;
DELETE FROM dbo.Usuarios WHERE IdLicencia = @L;
DELETE FROM dbo.Licencias WHERE Id = @L;
""", ("@L", idLicencia), ("@Pre", preapprovalId));
        }
    }

    [Fact]
    public async Task CheckoutYWebhookMercadoPago_EnSql_FlujoCompletoIdempotenteConRls()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = Convert.ToInt32(await ScalarAsync(
            _fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito) OUTPUT INSERTED.Id VALUES (@R, 1, 0, 1);",
            ("@R", $"MP IT {sufijo}")));
        var idPlanPremium = Convert.ToInt32(await ScalarAsync(
            _fixture.AdminConnectionString,
            "SELECT TOP 1 Id FROM dbo.PlanesLicencia WHERE Codigo = N'Premium'"));
        var preapprovalId = $"pre-it-{sufijo}";
        var eventKeyPayload = $"payload-{sufijo}";

        try
        {
            var client = new Mock<IMercadoPagoSuscripcionClient>();
            client.Setup(c => c.CrearPreapprovalAsync(It.IsAny<MercadoPagoPreapprovalRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = preapprovalId,
                    Estado = "pending",
                    InitPoint = "https://mp.test/checkout",
                    SandboxInitPoint = "https://sandbox.mp.test/checkout",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    ExternalReference = $"licencia-{idLicencia}-{sufijo}"
                });
            client.Setup(c => c.ObtenerPreapprovalAsync(preapprovalId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = preapprovalId,
                    Estado = "authorized",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = DateTime.Now.AddDays(-1),
                    FechaProximoPago = DateTime.Now.AddMonths(1),
                    PayerEmail = "payer@test.local"
                });

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:UseSandbox"] = "true",
                    ["MercadoPago:GraciaDias"] = "5",
                    ["App:PublicBaseUrl"] = "https://app.test"
                })
                .Build();

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, null, 1, "it-mp", false)))
            {
                await using var context = CrearContexto(accessor);
                var uow = new UnitOfWork(context);
                var service = new SuscripcionMercadoPagoService(
                    uow,
                    NullLogger<SuscripcionMercadoPagoService>.Instance,
                    CrearUserContext(idLicencia),
                    accessor,
                    client.Object,
                    config);

                var checkout = await service.CrearCheckoutAsync(new CrearCheckoutSuscripcionRequest
                {
                    CodigoPlan = PlanLicencia.CodigoPremium
                });

                Assert.True(checkout.Success, checkout.ErrorMessage);
                Assert.Equal("https://sandbox.mp.test/checkout", checkout.Data!.UrlCheckout);
                Assert.Equal(preapprovalId, checkout.Data.PreapprovalId);
            }

            using (accessor.BeginSystemScope("webhook test"))
            {
                await using var context = CrearContexto(accessor);
                var uow = new UnitOfWork(context);
                var service = new SuscripcionMercadoPagoService(
                    uow,
                    NullLogger<SuscripcionMercadoPagoService>.Instance,
                    CrearUserContext(idLicencia),
                    accessor,
                    client.Object,
                    config);

                var request = new ProcesarWebhookRequest
                {
                    Tipo = "subscription_preapproval",
                    Accion = "updated",
                    ResourceId = preapprovalId,
                    Payload = eventKeyPayload,
                    EventId = $"evt-{sufijo}"
                };
                var procesado = await service.ProcesarWebhookAsync(request);
                Assert.True(procesado.Success, procesado.ErrorMessage);
                Assert.True(procesado.Data!.Procesado);
                Assert.False(procesado.Data.Duplicado);

                var reintento = await service.ProcesarWebhookAsync(request);
                Assert.True(reintento.Success, reintento.ErrorMessage);
                Assert.True(reintento.Data!.Duplicado);
            }

            await using var verificacion = new SqlConnection(_fixture.AdminConnectionString);
            await verificacion.OpenAsync();
            await using (var cmd = verificacion.CreateCommand())
            {
                cmd.CommandText = """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
SELECT CONCAT(l.IdPlan, '|', l.Activo, '|', s.Estado, '|', (SELECT COUNT(*) FROM dbo.EventosWebhookMercadoPago WHERE ResourceId = @Pre))
FROM dbo.Licencias l
INNER JOIN dbo.SuscripcionesMercadoPago s ON s.IdLicencia = l.Id
WHERE l.Id = @Licencia AND s.PreapprovalId = @Pre;
""";
                cmd.Parameters.AddWithValue("@Licencia", idLicencia);
                cmd.Parameters.AddWithValue("@Pre", preapprovalId);
                var resultado = Convert.ToString(await cmd.ExecuteScalarAsync());
                Assert.Equal($"{idPlanPremium}|1|authorized|1", resultado);
            }

            await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.EventosWebhookMercadoPago WHERE ResourceId = @Pre;
DELETE FROM dbo.PagosSuscripcion WHERE PreapprovalId = @Pre;
DELETE FROM dbo.SuscripcionesMercadoPago WHERE PreapprovalId = @Pre;
DELETE FROM dbo.Licencias WHERE Id = @L;
""", ("@Pre", preapprovalId), ("@L", idLicencia));
        }
        finally
        {
            await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.EventosWebhookMercadoPago WHERE ResourceId = @Pre;
DELETE FROM dbo.SuscripcionesMercadoPago WHERE PreapprovalId = @Pre;
DELETE FROM dbo.Licencias WHERE Id = @L;
""", ("@Pre", preapprovalId), ("@L", idLicencia));
        }
    }
}
