using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class PlanGratisIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public PlanGratisIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        // PersistSecurityInfo evita que SqlConnection descarte la clave de la
        // cadena al abrir/cerrar entre consultas y scopes de sistema en el mismo
        // contexto reutilizado por esta prueba de integración.
        var appConnectionString = new SqlConnectionStringBuilder(_fixture.AppConnectionString)
        {
            PersistSecurityInfo = true
        }.ConnectionString;

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(appConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int idLicencia, int? idCampania)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
        mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("it-plan");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.IsAuthenticated).Returns(true);
        mock.SetupGet(u => u.User).Returns(new UserAuth
        {
            IdLicencia = idLicencia,
            IdCampaña = idCampania,
            IdUsuario = 1,
            UserName = "it-plan",
            Moneda = Monedas.Peso
        });
        return mock.Object;
    }

    private static async Task<int> CrearLicenciaGratuitaAsync(string connectionString, string razonSocial, bool esPlanGratuito = true)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@RazonSocial, 1, 0, @EsPlanGratuito);
""";
        command.Parameters.AddWithValue("@RazonSocial", razonSocial);
        command.Parameters.AddWithValue("@EsPlanGratuito", esPlanGratuito);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> CrearCampoAdminAsync(
        string connectionString,
        int idLicencia,
        string nombre,
        decimal? superficieHectareas = null)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Campos (IdLicencia, Nombre, SuperficieHectareas, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, @Superficie, -34, -58);
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Nombre", nombre);
        command.Parameters.AddWithValue("@Superficie", (object?)superficieHectareas ?? DBNull.Value);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> CrearCampaniaAsync(
        string connectionString,
        int idLicencia,
        string nombre,
        int estado = 1,
        DateTime? fechaFin = null)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio, FechaFin)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Estado, @Nombre, GETDATE(), @FechaFin);
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Estado", estado);
        command.Parameters.AddWithValue("@Nombre", nombre);
        command.Parameters.AddWithValue("@FechaFin", (object?)fechaFin ?? DBNull.Value);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task EjecutarAdminSistemaAsync(
        string connectionString,
        string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;\n" + sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task PlanGratuito_ConEfYSqlReal_AplicaLimitesYAislamiento()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var razonSocial = $"IT Plan Gratis {sufijo}";
        var email1 = $"plan-gratis-1-{sufijo}@test.local";
        var email2 = $"plan-gratis-2-{sufijo}@test.local";
        var nombreCampoPago = $"Campo pago {sufijo}";
        var idLicencia = await CrearLicenciaGratuitaAsync(_fixture.AdminConnectionString, razonSocial);
        var idCampania = await CrearCampaniaAsync(_fixture.AdminConnectionString, idLicencia, $"Campaña gratis {sufijo}");

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-plan", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var userContext = CrearUserContext(idLicencia, idCampania);
                var plan = new PlanLicenciaService(
                    unitOfWork, NullLogger<PlanLicenciaService>.Instance, userContext);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, userContext, plan);
                var loteService = new LoteService(
                    unitOfWork, NullLogger<LoteService>.Instance, userContext, plan);
                var usuarioService = new UsuarioService(
                    unitOfWork, NullLogger<ServiceBase<Usuario>>.Instance, userContext, accessor, plan);
                var onboardingService = new OnboardingService(
                    unitOfWork, NullLogger<OnboardingService>.Instance, userContext, plan);
                var campaniaService = new CampaniaService(
                    unitOfWork, NullLogger<ServiceBase<Campania>>.Instance, userContext, accessor, plan);

                var infoInicial = await plan.ObtenerInfoPlanAsync();
                Assert.True(infoInicial.Success, infoInicial.ErrorMessage);
                Assert.True(infoInicial.Data!.EsPlanGratuito);
                Assert.Equal(0, infoInicial.Data.CamposActuales);

                var onboardingInicial = await onboardingService.ObtenerOnboardingAsync();
                Assert.True(onboardingInicial.Success, onboardingInicial.ErrorMessage);
                Assert.False(onboardingInicial.Data!.TieneCampo);
                Assert.False(onboardingInicial.Data.TieneLote);
                Assert.True(onboardingInicial.Data.TieneCampania);
                Assert.False(onboardingInicial.Data.TieneLabor);
                Assert.False(onboardingInicial.Data.TieneCierreCampania);
                Assert.Equal(1, onboardingInicial.Data.PasosCompletados);
                Assert.Equal(20, onboardingInicial.Data.Porcentaje);

                var campo1 = await campoService.CreateAsync(new Campo
                {
                    Nombre = $"Campo único {sufijo}",
                    SuperficieHectareas = 100,
                    Latitud = -34,
                    Longitud = -58
                });
                Assert.True(campo1.Success, campo1.ErrorMessage);

                var campo2 = await campoService.CreateAsync(new Campo
                {
                    Nombre = $"Campo extra {sufijo}",
                    Latitud = -34,
                    Longitud = -58
                });
                Assert.False(campo2.Success);
                Assert.Equal("PLAN_LIMIT", campo2.ErrorCode);

                // La importación también pasa por los servicios de dominio y respeta el límite.
                var importacionService = new ImportacionService(
                    unitOfWork,
                    campoService,
                    loteService,
                    plan,
                    userContext,
                    Mock.Of<IConfiguration>(),
                    NullLogger<ImportacionService>.Instance);
                var csv = "Campo,Lote,Latitud,Longitud\n" +
                          $"Campo importado {sufijo},Lote importado {sufijo},-34,-58\n";
                var importacion = await importacionService.ConfirmarAsync(
                    "plan-gratis.csv", Encoding.UTF8.GetBytes(csv));
                Assert.True(importacion.Success, importacion.ErrorMessage);
                Assert.Equal(0, importacion.Data!.CamposCreados);
                Assert.Equal(1, importacion.Data.Errores);
                Assert.Contains("1 campo", importacion.Data.Filas[0].Mensaje);

                var lote1 = await loteService.CreateAsync(new Lote
                {
                    Nombre = $"Lote 1 {sufijo}",
                    SuperficieHectareas = 120,
                    IdCampo = campo1.Data!.Id,
                    IdCampania = idCampania
                });
                Assert.True(lote1.Success, lote1.ErrorMessage);

                var lote2 = await loteService.CreateAsync(new Lote
                {
                    Nombre = $"Lote 2 {sufijo}",
                    SuperficieHectareas = 100,
                    IdCampo = campo1.Data.Id,
                    IdCampania = idCampania
                });
                Assert.False(lote2.Success);
                Assert.Equal("PLAN_LIMIT", lote2.ErrorCode);

                // La creación de campaña con lotes anidados también respeta el límite:
                // 120 ha existentes + 50 + 50 supera las 200 ha del Plan Gratuito.
                var campaniaExcedida = await campaniaService.CreateAsync(new Campania
                {
                    Nombre = $"Campaña anidada excedida {sufijo}",
                    EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    Lotes = new List<Lote>
                    {
                        new() { Nombre = $"Lote anidado A {sufijo}", SuperficieHectareas = 50, IdCampo = campo1.Data.Id },
                        new() { Nombre = $"Lote anidado B {sufijo}", SuperficieHectareas = 50, IdCampo = campo1.Data.Id }
                    }
                });
                Assert.False(campaniaExcedida.Success);
                Assert.Equal("PLAN_LIMIT", campaniaExcedida.ErrorCode);
                Assert.Contains("1 campa\u00f1a", campaniaExcedida.ErrorMessage);
                Assert.Equal(1, await context.Campanias.CountAsync(c => c.IdLicencia == idLicencia));
                Assert.Equal(1, await context.Lotes.CountAsync(l => l.IdLicencia == idLicencia));

                var usuario1 = await usuarioService.CreateAsync(new Usuario
                {
                    Nombre = "Admin gratis",
                    Email = email1,
                    Rol = Roles.Administrador,
                    Activo = true,
                    PasswordHash = UsuarioService.HashPassword("Password123!")
                });
                Assert.True(usuario1.Success, usuario1.ErrorMessage);

                var usuario2 = await usuarioService.CreateAsync(new Usuario
                {
                    Nombre = "Operador extra",
                    Email = email2,
                    Rol = Roles.Operador,
                    Activo = true,
                    PasswordHash = UsuarioService.HashPassword("Password123!")
                });
                Assert.False(usuario2.Success);
                Assert.Equal("PLAN_LIMIT", usuario2.ErrorCode);

                var infoFinal = await plan.ObtenerInfoPlanAsync();
                Assert.True(infoFinal.Success, infoFinal.ErrorMessage);
                Assert.Equal(1, infoFinal.Data!.CamposActuales);
                Assert.Equal(1, infoFinal.Data.LotesActuales);
                Assert.Equal(120m, infoFinal.Data.HectareasActuales);
                Assert.Equal(1, infoFinal.Data.UsuariosActuales);

                var onboarding = await onboardingService.ObtenerOnboardingAsync();
                Assert.True(onboarding.Success, onboarding.ErrorMessage);
                Assert.True(onboarding.Data!.TieneCampo);
                Assert.True(onboarding.Data.TieneLote);
                Assert.True(onboarding.Data.TieneCampania);
                Assert.False(onboarding.Data.TieneLabor);
                Assert.False(onboarding.Data.TieneCierreCampania);
                Assert.Equal(3, onboarding.Data.PasosCompletados);
                Assert.Equal(60, onboarding.Data.Porcentaje);

                // Dentro del límite (120 + 50 = 170 ha, 2 lotes) la campaña con lote
                // anidado se persiste correctamente.
                var campaniaAnidada = await campaniaService.CreateAsync(new Campania
                {
                    Nombre = $"Campaña anidada {sufijo}",
                    EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    Lotes = new List<Lote>
                    {
                        new() { Nombre = $"Lote anidado {sufijo}", SuperficieHectareas = 50, IdCampo = campo1.Data!.Id }
                    }
                });
                Assert.False(campaniaAnidada.Success);
                Assert.Equal("PLAN_LIMIT", campaniaAnidada.ErrorCode);
                Assert.Contains("1 campa\u00f1a", campaniaAnidada.ErrorMessage);

                // Cierre/PDF: un único reporte por campaña (regenerar reemplaza) y
                // campaña de otra licencia rechazada de forma controlada.
                var pdfMock = new Mock<IPdfService>();
                pdfMock.Setup(p => p.GenerarPdfCierreCampaniaAsync(
                        It.IsAny<ReporteCierreCampania>(), It.IsAny<MarcaAsesor?>()))
                    .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1, 2, 3 }));
                var cierreService = new CierreCampaniaService(
                    unitOfWork,
                    NullLogger<ServiceBase<ReporteCierreCampania>>.Instance,
                    userContext,
                    pdfMock.Object,
                    plan);

                var cierre1 = await cierreService.GenerarReporteCierreAsync(idCampania);
                Assert.True(cierre1.Success, cierre1.ErrorMessage);
                var cierre2 = await cierreService.GenerarReporteCierreAsync(idCampania);
                Assert.True(cierre2.Success, cierre2.ErrorMessage);
                Assert.Equal(1, await context.ReportesCierreCampania.CountAsync(r => r.IdCampania == idCampania));

                var pdf = await cierreService.GenerarPdfReporteAsync(cierre2.Data!);
                Assert.True(pdf.Success, pdf.ErrorMessage);

                var cierreAjeno = await cierreService.GenerarReporteCierreAsync(2);
                Assert.False(cierreAjeno.Success);
                Assert.Equal("NOT_FOUND", cierreAjeno.ErrorCode);
            }

            // La licencia 2 (no gratuita) sigue pudiendo crear campos: el límite
            // no se filtra entre licencias.
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "it-plan-2", esSuperAdmin: false)))
            {
                await using var context2 = CrearContexto(accessor2);
                var unitOfWork2 = new UnitOfWork(context2);
                var userContext2 = CrearUserContext(2, 2);
                var plan2 = new PlanLicenciaService(
                    unitOfWork2, NullLogger<PlanLicenciaService>.Instance, userContext2);
                var campoService2 = new CampoService(
                    unitOfWork2, NullLogger<ServiceBase<Campo>>.Instance, userContext2, plan2);

                var campoPago = await campoService2.CreateAsync(new Campo
                {
                    Nombre = nombreCampoPago,
                    Latitud = -34,
                    Longitud = -58
                });
                Assert.True(campoPago.Success, campoPago.ErrorMessage);
            }
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Campos WHERE Nombre = @Nombre; DELETE FROM dbo.Licencias WHERE Id = @Id;",
                ("@Nombre", nombreCampoPago), ("@Id", idLicencia));
        }
    }

    private static async Task<long> ContarAdminSistemaAsync(
        string connectionString,
        string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;\n" + sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        var valorScalar = await command.ExecuteScalarAsync();
        return valorScalar == null || valorScalar == DBNull.Value ? 0 : Convert.ToInt64(valorScalar);
    }

    private static void ConfigurarController(Controller controller, int idLicencia, int idCampania)
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "1"),
                    new Claim(ClaimTypes.Name, "it-plan"),
                    new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                    new Claim("Licencia", idLicencia.ToString()),
                    new Claim("Campania", idCampania.ToString()),
                    new Claim("Moneda", ((int)Monedas.Peso).ToString())
                }, "AgroFormAuth"))
            },
            ActionDescriptor = new ControllerActionDescriptor
            {
                ControllerName = controller.GetType().Name,
                ActionName = "Test"
            }
        };
    }

    private static CampoController CrearCampoController(
        ICampoService campoService,
        IUserContext userContext,
        int idLicencia,
        int idCampania)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "it-plan"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", idLicencia.ToString()),
                new Claim("Campania", idCampania.ToString()),
                new Claim("Moneda", ((int)Monedas.Peso).ToString())
            }, "AgroFormAuth"))
        };

        return new CampoController(
            Mock.Of<ILogger<CampoController>>(),
            campoService,
            Mock.Of<IActividadService>(),
            userContext)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(CampoController),
                    ActionName = nameof(CampoController.Create)
                }
            }
        };
    }

    private async Task<OperationResult<Campo>> CrearCampoConContextoAsync(
        int idLicencia,
        int idCampania,
        string nombre)
    {
        var accessor = new TenantScopeAccessor();
        using var scope = accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-conc", false));
        await using var context = CrearContexto(accessor);
        var unitOfWork = new UnitOfWork(context);
        var user = CrearUserContext(idLicencia, idCampania);
        var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
        var campoService = new CampoService(
            unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);
        return await campoService.CreateAsync(new Campo
        {
            Nombre = nombre,
            Latitud = -34,
            Longitud = -58
        });
    }

    private async Task<OperationResult<Lote>> CrearLoteConContextoAsync(
        int idLicencia,
        int idCampania,
        int idCampo,
        string nombre)
    {
        var accessor = new TenantScopeAccessor();
        using var scope = accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-conc", false));
        await using var context = CrearContexto(accessor);
        var unitOfWork = new UnitOfWork(context);
        var user = CrearUserContext(idLicencia, idCampania);
        var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
        var loteService = new LoteService(
            unitOfWork, NullLogger<LoteService>.Instance, user, plan);
        return await loteService.CreateAsync(new Lote
        {
            Nombre = nombre,
            IdCampo = idCampo,
            IdCampania = idCampania
        });
    }

    private async Task<OperationResult<Usuario>> CrearUsuarioConContextoAsync(
        int idLicencia,
        int idCampania,
        string email)
    {
        var accessor = new TenantScopeAccessor();
        using var scope = accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-conc", false));
        await using var context = CrearContexto(accessor);
        var unitOfWork = new UnitOfWork(context);
        var user = CrearUserContext(idLicencia, idCampania);
        var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
        var usuarioService = new UsuarioService(
            unitOfWork, NullLogger<ServiceBase<Usuario>>.Instance, user, accessor, plan);
        return await usuarioService.CreateAsync(new Usuario
        {
            Nombre = "Usuario concurrencia",
            Email = email,
            Rol = Roles.Operador,
            Activo = true,
            PasswordHash = UsuarioService.HashPassword("Password123!")
        });
    }

    private async Task<OperationResult<Campania>> CrearCampaniaConLotesConContextoAsync(
        int idLicencia,
        int? idCampania,
        int idCampo,
        string nombre,
        int cantidadLotes)
    {
        var accessor = new TenantScopeAccessor();
        using var scope = accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-conc", false));
        await using var context = CrearContexto(accessor);
        var unitOfWork = new UnitOfWork(context);
        var user = CrearUserContext(idLicencia, idCampania);
        var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
        var campaniaService = new CampaniaService(
            unitOfWork, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, plan);
        return await campaniaService.CreateAsync(new Campania
        {
            Nombre = nombre,
            EstadosCampania = EstadosCamapaña.Planificada,
            FechaInicio = TimeHelper.GetArgentinaTime(),
            Lotes = Enumerable.Range(1, cantidadLotes)
                .Select(i => new Lote { Nombre = $"Lote {i}", IdCampo = idCampo })
                .ToList()
        });
    }

    [Fact]
    public async Task CampoController_Create_ConLotesAnidadosDentroDelLimite_SanitizaIdCampania()
    {
        MapsterConfig.Configure();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var razonSocial = $"IT Campo Anidado {sufijo}";
        var idLicencia = await CrearLicenciaGratuitaAsync(_fixture.AdminConnectionString, razonSocial);
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña campo anidado {sufijo}");

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-controller", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(idLicencia, idCampania);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);
                var controller = CrearCampoController(campoService, user, idLicencia, idCampania);

                var result = await controller.Create(new CampoVM
                {
                    Nombre = $"Campo anidado {sufijo}",
                    SuperficieHectareas = 100,
                    Latitud = -34,
                    Longitud = -58,
                    Lotes = new List<LoteVM>
                    {
                        new()
                        {
                            Nombre = $"Lote anidado {sufijo}",
                            SuperficieHectareas = 50,
                            IdCampania = 2 // campaña de otra licencia: debe ignorarse
                        }
                    }
                });

                Assert.IsType<OkObjectResult>(result);
                var lote = await context.Lotes.AsNoTracking().SingleAsync(l => l.IdLicencia == idLicencia);
                Assert.Equal(idCampania, lote.IdCampania);
                Assert.NotEqual(2, lote.IdCampania);
                Assert.Equal(1, await context.Campos.CountAsync(c => c.IdLicencia == idLicencia));
            }
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task CampoController_Create_ConLotesAnidadosFueraDelLimite_RechazaSinPersistir()
    {
        MapsterConfig.Configure();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var razonSocial = $"IT Campo Excedido {sufijo}";
        var idLicencia = await CrearLicenciaGratuitaAsync(_fixture.AdminConnectionString, razonSocial);
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña campo excedido {sufijo}");

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-controller", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(idLicencia, idCampania);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var campoService = new CampoService(
                    unitOfWork, NullLogger<ServiceBase<Campo>>.Instance, user, plan);
                var controller = CrearCampoController(campoService, user, idLicencia, idCampania);

                var porCantidad = await controller.Create(new CampoVM
                {
                    Nombre = $"Campo muchos lotes {sufijo}",
                    Latitud = -34,
                    Longitud = -58,
                    Lotes = Enumerable.Range(1, 11)
                        .Select(i => new LoteVM { Nombre = $"Lote {i}", SuperficieHectareas = 10 })
                        .ToList()
                });
                Assert.IsType<BadRequestObjectResult>(porCantidad);

                var porSuperficie = await controller.Create(new CampoVM
                {
                    Nombre = $"Campo mucha superficie {sufijo}",
                    Latitud = -34,
                    Longitud = -58,
                    Lotes = new List<LoteVM>
                    {
                        new() { Nombre = "Lote 1", SuperficieHectareas = 150 },
                        new() { Nombre = "Lote 2", SuperficieHectareas = 60 }
                    }
                });
                Assert.IsType<BadRequestObjectResult>(porSuperficie);

                Assert.Equal(0, await context.Campos.CountAsync(c => c.IdLicencia == idLicencia));
                Assert.Equal(0, await context.Lotes.CountAsync(l => l.IdLicencia == idLicencia));
            }
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task Concurrencia_PlanGratuitoDosCamposParalelos_NoExcedeLimite()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaGratuitaAsync(
            _fixture.AdminConnectionString, $"IT Conc Campos {sufijo}");
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña conc campos {sufijo}");

        try
        {
            var resultados = await Task.WhenAll(
                CrearCampoConContextoAsync(idLicencia, idCampania, $"Campo A {sufijo}"),
                CrearCampoConContextoAsync(idLicencia, idCampania, $"Campo B {sufijo}"));

            Assert.Equal(1, resultados.Count(r => r.Success));
            Assert.Equal(1, resultados.Count(r => !r.Success && r.ErrorCode == "PLAN_LIMIT"));
            Assert.Equal(1, await ContarAdminSistemaAsync(_fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campos WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task Concurrencia_PlanGratuitoOnceLotesParalelos_NoExcedeLimite()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaGratuitaAsync(
            _fixture.AdminConnectionString, $"IT Conc Lotes {sufijo}");
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña conc lotes {sufijo}");
        var idCampo = await CrearCampoAdminAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campo conc lotes {sufijo}");

        try
        {
            var resultados = await Task.WhenAll(
                Enumerable.Range(1, 11).Select(i =>
                    CrearLoteConContextoAsync(idLicencia, idCampania, idCampo, $"Lote {i} {sufijo}")));

            Assert.Equal(10, resultados.Count(r => r.Success));
            Assert.Equal(1, resultados.Count(r => !r.Success && r.ErrorCode == "PLAN_LIMIT"));
            Assert.Equal(10, await ContarAdminSistemaAsync(_fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task Concurrencia_PlanGratuitoDosUsuariosParalelos_NoExcedeLimite()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaGratuitaAsync(
            _fixture.AdminConnectionString, $"IT Conc Usuarios {sufijo}");
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña conc usuarios {sufijo}");

        try
        {
            var resultados = await Task.WhenAll(
                CrearUsuarioConContextoAsync(idLicencia, idCampania, $"conc1-{sufijo}@test.local"),
                CrearUsuarioConContextoAsync(idLicencia, idCampania, $"conc2-{sufijo}@test.local"));

            Assert.Equal(1, resultados.Count(r => r.Success));
            Assert.Equal(1, resultados.Count(r => !r.Success && r.ErrorCode == "PLAN_LIMIT"));
            Assert.Equal(1, await ContarAdminSistemaAsync(_fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task Concurrencia_PlanGratuitoDosCampaniasConLotesAnidados_NoExcedeLimite()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaGratuitaAsync(
            _fixture.AdminConnectionString, $"IT Conc Campanias {sufijo}");
        var idCampo = await CrearCampoAdminAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campo conc campanias {sufijo}");

        try
        {
            var resultados = await Task.WhenAll(
                CrearCampaniaConLotesConContextoAsync(idLicencia, null, idCampo, $"Campaña A {sufijo}", 6),
                CrearCampaniaConLotesConContextoAsync(idLicencia, null, idCampo, $"Campaña B {sufijo}", 6));

            Assert.Equal(1, resultados.Count(r => r.Success));
            Assert.Equal(1, resultados.Count(r => !r.Success && r.ErrorCode == "PLAN_LIMIT"));
            Assert.Equal(1, await ContarAdminSistemaAsync(_fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Campanias WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
            Assert.Equal(6, await ContarAdminSistemaAsync(_fixture.AdminConnectionString,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @Id;", ("@Id", idLicencia)));
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task UpdateCampania_ConservaEstadoYFechaFinYCreaLotesEnLaCampaniaEditada()
    {
        MapsterConfig.Configure();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaGratuitaAsync(
            _fixture.AdminConnectionString, $"IT Update Estado {sufijo}");
        var idCampaniaActiva = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña activa {sufijo}", estado: 1);
        var idCampaniaEditada = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña editada {sufijo}", estado: 0);
        var idCampo = await CrearCampoAdminAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campo update {sufijo}", 100);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampaniaActiva, 1, "it-update", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(idLicencia, idCampaniaActiva);
                var plan = new PlanLicenciaService(
                    unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var loteService = new LoteService(
                    unitOfWork, NullLogger<LoteService>.Instance, user, plan);
                var campaniaService = new CampaniaService(
                    unitOfWork, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, plan);
                var controller = new CampaniaController(
                    Mock.Of<ILogger<CampaniaController>>(),
                    campaniaService,
                    loteService,
                    Mock.Of<ICierreCampaniaService>(),
                    user,
                    plan);
                ConfigurarController(controller, idLicencia, idCampaniaActiva);

                var payload = new CampaniaVM
                {
                    Id = idCampaniaEditada,
                    Nombre = $"Campaña editada {sufijo}",
                    EstadosCampania = EstadosCamapaña.Finalizada,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    FechaFin = new DateTime(2026, 12, 31),
                    Lotes = new List<LoteVM>
                    {
                        new()
                        {
                            Nombre = $"Lote editado {sufijo}",
                            IdCampo = idCampo,
                            SuperficieHectareas = 10
                        }
                    }
                };
                Assert.IsType<OkObjectResult>(await controller.Update(payload));

                context.ChangeTracker.Clear();
                var editada = await context.Campanias.AsNoTracking()
                    .SingleAsync(c => c.Id == idCampaniaEditada);
                Assert.Equal(EstadosCamapaña.Planificada, editada.EstadosCampania);
                Assert.Null(editada.FechaFin);

                var lote = await context.Lotes.AsNoTracking()
                    .SingleAsync(l => l.IdLicencia == idLicencia);
                Assert.Equal(idCampaniaEditada, lote.IdCampania);
                Assert.NotEqual(idCampaniaActiva, lote.IdCampania);

                // Editar la campaña activa EnCurso con otro estado/fecha no la resetea.
                var payloadActiva = new CampaniaVM
                {
                    Id = idCampaniaActiva,
                    Nombre = $"Campaña activa editada {sufijo}",
                    EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    FechaFin = new DateTime(2026, 12, 31)
                };
                Assert.IsType<OkObjectResult>(await controller.Update(payloadActiva));

                context.ChangeTracker.Clear();
                var activa = await context.Campanias.AsNoTracking()
                    .SingleAsync(c => c.Id == idCampaniaActiva);
                Assert.Equal(EstadosCamapaña.EnCurso, activa.EstadosCampania);
                Assert.Null(activa.FechaFin);

                // Editar una campaña finalizada no la desfinaliza ni borra su FechaFin.
                var fechaFinFinal = new DateTime(2026, 3, 15, 9, 0, 0);
                await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                    "UPDATE dbo.Campanias SET EstadosCampania = 2, FechaFin = @FechaFin WHERE Id = @Id;",
                    ("@FechaFin", fechaFinFinal), ("@Id", idCampaniaEditada));
                context.ChangeTracker.Clear();

                var payloadDesfinalizar = new CampaniaVM
                {
                    Id = idCampaniaEditada,
                    Nombre = $"Campaña finalizada editada {sufijo}",
                    EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    FechaFin = null
                };
                Assert.IsType<OkObjectResult>(await controller.Update(payloadDesfinalizar));

                context.ChangeTracker.Clear();
                var finalizada = await context.Campanias.AsNoTracking()
                    .SingleAsync(c => c.Id == idCampaniaEditada);
                Assert.Equal(EstadosCamapaña.Finalizada, finalizada.EstadosCampania);
                Assert.Equal(fechaFinFinal, finalizada.FechaFin);
            }
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
    }

    [Fact]
    public async Task NavegacionCampoAnidadoEnLotes_NoCreaCampoExtraYUpdateEsAtomico()
    {
        MapsterConfig.Configure();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaGratuitaAsync(
            _fixture.AdminConnectionString, $"IT Nav Campo {sufijo}", esPlanGratuito: false);
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña nav {sufijo}");
        var idCampo = await CrearCampoAdminAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campo real {sufijo}", 100);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-nav", false)))
            {
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var user = CrearUserContext(idLicencia, idCampania);
                var plan = new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, user);
                var loteService = new LoteService(
                    unitOfWork, NullLogger<LoteService>.Instance, user, plan);
                var campaniaService = new CampaniaService(
                    unitOfWork, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, plan);

                var loteController = new LoteController(Mock.Of<ILogger<LoteController>>(), loteService);
                ConfigurarController(loteController, idLicencia, idCampania);
                var loteVm = new LoteVM
                {
                    Nombre = $"Lote controller {sufijo}",
                    IdCampo = idCampo,
                    IdCampania = idCampania,
                    SuperficieHectareas = 50,
                    Campo = new CampoVM
                    {
                        Nombre = "Campo falso",
                        SuperficieHectareas = 1000,
                        Latitud = -34,
                        Longitud = -58
                    }
                };
                Assert.IsType<OkObjectResult>(await loteController.Create(loteVm));

                var campaniaController = new CampaniaController(
                    Mock.Of<ILogger<CampaniaController>>(),
                    campaniaService,
                    loteService,
                    Mock.Of<ICierreCampaniaService>(),
                    user,
                    plan);
                ConfigurarController(campaniaController, idLicencia, idCampania);

                var crearVm = new CampaniaVM
                {
                    Nombre = $"Campaña nav nueva {sufijo}",
                    EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    Lotes = new List<LoteVM>
                    {
                        new()
                        {
                            Nombre = "Lote nav",
                            IdCampo = idCampo,
                            SuperficieHectareas = 50,
                            Campo = new CampoVM { Nombre = "Campo falso", SuperficieHectareas = 1000 }
                        }
                    }
                };
                Assert.IsType<OkObjectResult>(await campaniaController.Create(crearVm));

                var actualizarVm = new CampaniaVM
                {
                    Id = idCampania,
                    Nombre = $"Campaña editada {sufijo}",
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    Lotes = new List<LoteVM>
                    {
                        new()
                        {
                            Nombre = "Lote editado",
                            IdCampo = idCampo,
                            SuperficieHectareas = 10,
                            Campo = new CampoVM { Nombre = "Campo falso", SuperficieHectareas = 1000 }
                        }
                    }
                };
                Assert.IsType<OkObjectResult>(await campaniaController.Update(actualizarVm));

                var rechazoVm = new CampaniaVM
                {
                    Id = idCampania,
                    Nombre = "No debe cambiar",
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    Lotes = new List<LoteVM>
                    {
                        new() { Nombre = "Lote ajeno", IdCampo = 2, SuperficieHectareas = 10 }
                    }
                };
                Assert.IsType<BadRequestObjectResult>(await campaniaController.Update(rechazoVm));

                var campaniaGuardada = await context.Campanias.AsNoTracking()
                    .SingleAsync(c => c.Id == idCampania);
                Assert.Equal($"Campaña editada {sufijo}", campaniaGuardada.Nombre);

                var loteRange = await loteService.CreateRangeAsync(new List<Lote>
                {
                    new()
                    {
                        Nombre = "Lote range 1", IdCampo = idCampo, SuperficieHectareas = 10,
                        Campo = new Campo { Nombre = "Falso", SuperficieHectareas = 1000, IdLicencia = idLicencia }
                    },
                    new()
                    {
                        Nombre = "Lote range 2", IdCampo = idCampo, SuperficieHectareas = 10,
                        Campo = new Campo { Nombre = "Falso", SuperficieHectareas = 1000, IdLicencia = idLicencia }
                    }
                });
                Assert.True(loteRange.Success, loteRange.ErrorMessage);

                var campaniaAnidada = await campaniaService.CreateAsync(new Campania
                {
                    Nombre = $"Campaña directa {sufijo}",
                    EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = TimeHelper.GetArgentinaTime(),
                    Lotes = new List<Lote>
                    {
                        new()
                        {
                            Nombre = "Lote directo", IdCampo = idCampo, SuperficieHectareas = 10,
                            Campo = new Campo { Nombre = "Falso", SuperficieHectareas = 1000, IdLicencia = idLicencia }
                        }
                    }
                });
                Assert.True(campaniaAnidada.Success, campaniaAnidada.ErrorMessage);

                var campaniaRange = await campaniaService.CreateRangeAsync(new List<Campania>
                {
                    new()
                    {
                        Nombre = $"Campaña rango {sufijo}",
                        EstadosCampania = EstadosCamapaña.Planificada,
                        FechaInicio = TimeHelper.GetArgentinaTime(),
                        Lotes = new List<Lote>
                        {
                            new()
                            {
                                Nombre = "Lote rango", IdCampo = idCampo, SuperficieHectareas = 10,
                                Campo = new Campo { Nombre = "Falso", SuperficieHectareas = 1000, IdLicencia = idLicencia }
                            }
                        }
                    }
                });
                Assert.True(campaniaRange.Success, campaniaRange.ErrorMessage);

                var loteNormal = await loteService.CreateAsync(new Lote
                {
                    Nombre = "Lote normal",
                    IdCampo = idCampo,
                    SuperficieHectareas = 5
                });
                Assert.True(loteNormal.Success, loteNormal.ErrorMessage);

                context.ChangeTracker.Clear();
                Assert.Equal(1, await context.Campos.CountAsync(c => c.IdLicencia == idLicencia));
                var campo = await context.Campos.AsNoTracking().SingleAsync(c => c.Id == idCampo);
                Assert.Equal($"Campo real {sufijo}", campo.Nombre);
                Assert.Equal(100m, campo.SuperficieHectareas);
                var lotes = await context.Lotes.AsNoTracking()
                    .Where(l => l.IdLicencia == idLicencia)
                    .ToListAsync();
                Assert.Equal(8, lotes.Count);
                Assert.All(lotes, l => Assert.Equal(idCampo, l.IdCampo));
                Assert.Equal(155m, lotes.Sum(l => l.SuperficieHectareas ?? 0m));
            }
        }
        finally
        {
            await EjecutarAdminSistemaAsync(_fixture.AdminConnectionString,
                "DELETE FROM dbo.Licencias WHERE Id = @Id;", ("@Id", idLicencia));
        }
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
            command.CommandTimeout = 120;
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task<long> ScalarLongAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var value = await command.ExecuteScalarAsync();
        return value == null || value == DBNull.Value ? 0 : Convert.ToInt64(value);
    }

    [Fact]
    public async Task Migracion_EsPlanGratuitoYUnicidadReporte_IdempotenteDesdeEsquemaPrevio()
    {
        var dbName = "AgroForm_PlanGratisMig_" + Guid.NewGuid().ToString("N")[..8];
        var masterConnectionString = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;
        var tempConnectionString = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
        {
            InitialCatalog = dbName
        }.ConnectionString;

        try
        {
            await using (var master = new SqlConnection(masterConnectionString))
            {
                await master.OpenAsync();
                await using var create = master.CreateCommand();
                create.CommandText = $"CREATE DATABASE [{dbName}];";
                await create.ExecuteNonQueryAsync();
            }

            await using (var connection = new SqlConnection(tempConnectionString))
            {
                await connection.OpenAsync();
                await using var schema = connection.CreateCommand();
                schema.CommandText = """
CREATE TABLE dbo.Licencias (
    Id INT NOT NULL PRIMARY KEY,
    NombreContacto NVARCHAR(100) NULL
);
CREATE TABLE dbo.Campanias (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL
);
CREATE TABLE dbo.Cultivos (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NULL
);
CREATE TABLE dbo.Monedas (
    Id INT NOT NULL PRIMARY KEY
);
CREATE TABLE dbo.Usuarios (
    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdLicencia INT NULL,
    Email NVARCHAR(256) NOT NULL,
    EmailConfirmed BIT NOT NULL CONSTRAINT DF_Usuarios_EmailConfirmed DEFAULT 0
);
CREATE TABLE dbo.EstadosFenologicos (
    Id INT NOT NULL PRIMARY KEY,
    IdCultivo INT NOT NULL
);
CREATE TABLE dbo.Lotes (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL
);
CREATE TABLE dbo.LotesGeometria (
    Id INT NOT NULL PRIMARY KEY,
    IdLote INT NOT NULL
);
CREATE TABLE dbo.ReporteCierreCampania (
    Id INT NOT NULL PRIMARY KEY,
    IdCampania INT NOT NULL
);
CREATE TABLE dbo.RegistrosClima (
    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL,
    IdCampania INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Milimetros DECIMAL(10,2) NOT NULL,
    IdCampo INT NOT NULL,
    TipoClima INT NOT NULL,
    Observaciones NVARCHAR(MAX) NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL
);
INSERT INTO dbo.Licencias (Id) VALUES (1);
INSERT INTO dbo.Campanias (Id, IdLicencia) VALUES (1, 1);
INSERT INTO dbo.Cultivos (Id, IdLicencia) VALUES (1, 1);
INSERT INTO dbo.Monedas (Id) VALUES (1);
INSERT INTO dbo.ReporteCierreCampania (Id, IdCampania) VALUES (10, 1), (11, 1), (12, 2);
""";
                await schema.ExecuteNonQueryAsync();
            }

            var migrationScript = LeerScript("migracion_2026_12.sql")
                .Replace("AgroForm", dbName, StringComparison.Ordinal);
            await ExecuteScriptAsync(masterConnectionString, migrationScript);

            await using (var connection = new SqlConnection(tempConnectionString))
            {
                await connection.OpenAsync();
                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT CASE WHEN COL_LENGTH('dbo.Licencias', 'EsPlanGratuito') IS NULL THEN 0 ELSE 1 END;"));
                Assert.Equal(0, await ScalarLongAsync(connection,
                    "SELECT EsPlanGratuito FROM dbo.Licencias WHERE Id = 1;"));
                Assert.Equal(1, await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.default_constraints
WHERE parent_object_id = OBJECT_ID(N'dbo.Licencias')
  AND name = N'DF_Licencias_EsPlanGratuito';
"""));
                Assert.Equal(1, await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.indexes
WHERE object_id = OBJECT_ID(N'dbo.ReporteCierreCampania')
  AND name = N'UX_ReporteCierreCampania_IdCampania'
  AND is_unique = 1;
"""));
                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT COUNT(*) FROM dbo.ReporteCierreCampania WHERE IdCampania = 1;"));
                Assert.Equal(11, await ScalarLongAsync(connection,
                    "SELECT Id FROM dbo.ReporteCierreCampania WHERE IdCampania = 1;"));
                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT COUNT(*) FROM dbo.ReporteCierreCampania WHERE IdCampania = 2;"));

                await using var duplicado = connection.CreateCommand();
                duplicado.CommandText = "INSERT INTO dbo.ReporteCierreCampania (Id, IdCampania) VALUES (13, 1);";
                await Assert.ThrowsAsync<SqlException>(() => duplicado.ExecuteNonQueryAsync());
            }

            // Reaplicar la migración no falla ni duplica objetos.
            await ExecuteScriptAsync(masterConnectionString, migrationScript);
            await using (var connection = new SqlConnection(tempConnectionString))
            {
                await connection.OpenAsync();
                Assert.Equal(1, await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.indexes
WHERE object_id = OBJECT_ID(N'dbo.ReporteCierreCampania')
  AND name = N'UX_ReporteCierreCampania_IdCampania'
  AND is_unique = 1;
"""));
                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT COUNT(*) FROM dbo.ReporteCierreCampania WHERE IdCampania = 1;"));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            try
            {
                await using var master = new SqlConnection(masterConnectionString);
                await master.OpenAsync();
                await using var drop = master.CreateCommand();
                drop.CommandText = $"""
IF DB_ID(N'{dbName}') IS NOT NULL
BEGIN
    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{dbName}];
END
""";
                await drop.ExecuteNonQueryAsync();
            }
            catch
            {
                // La limpieza no debe ocultar el resultado del test.
            }
        }
    }
}
