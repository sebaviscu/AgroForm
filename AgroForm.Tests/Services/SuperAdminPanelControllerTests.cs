using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SuperAdminPanelControllerTests
    {
        private readonly Mock<ISuperAdminPanelService> _service = new();

        private SuperAdminPanelController CrearController(Roles? rol = Roles.SuperAdmin, bool autenticado = true)
        {
            var controller = new SuperAdminPanelController(_service.Object, Mock.Of<ILogger<SuperAdminPanelController>>());
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester")
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            var identity = autenticado ? new ClaimsIdentity(claims, "AgroFormAuth") : new ClaimsIdentity();
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(SuperAdminPanelController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static int StatusDe(IActionResult result) => result switch
        {
            NotFoundObjectResult n => n.StatusCode ?? 404,
            BadRequestObjectResult b => b.StatusCode ?? 400,
            ObjectResult o => o.StatusCode ?? 0,
            _ => -1
        };

        [Fact]
        public void Controller_TieneAtributosYVerbos()
        {
            var authorize = typeof(SuperAdminPanelController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>().ToList();
            Assert.NotEmpty(authorize);
            Assert.All(authorize, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
            var routes = typeof(SuperAdminPanelController).GetCustomAttributes(typeof(RouteAttribute), inherit: true)
                .Cast<RouteAttribute>().ToList();
            Assert.Contains(routes, r => r.Template == "[controller]/[action]");

            foreach (var accion in new[]
            {
                nameof(SuperAdminPanelController.Index), nameof(SuperAdminPanelController.Dashboard),
                nameof(SuperAdminPanelController.Clientes), nameof(SuperAdminPanelController.Nuevas),
                nameof(SuperAdminPanelController.Riesgo), nameof(SuperAdminPanelController.Metricas),
                nameof(SuperAdminPanelController.ExportarMetricas), nameof(SuperAdminPanelController.Ficha),
                nameof(SuperAdminPanelController.Notas), nameof(SuperAdminPanelController.EventosWebhook)
            })
            {
                Assert.NotNull(typeof(SuperAdminPanelController).GetMethod(accion)!.GetCustomAttribute<HttpGetAttribute>());
            }

            foreach (var accion in new[]
            {
                nameof(SuperAdminPanelController.CrearNota), nameof(SuperAdminPanelController.ExtenderPrueba),
                nameof(SuperAdminPanelController.Suspender), nameof(SuperAdminPanelController.Reactivar)
            })
            {
                var metodo = typeof(SuperAdminPanelController).GetMethod(accion)!;
                Assert.NotNull(metodo.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
        }

        [Fact]
        public void Index_ExigeSuperAdminYDevuelveVista()
        {
            Assert.IsType<ViewResult>(CrearController().Index());
            Assert.Throws<AccessViolationException>(() => CrearController(Roles.Administrador).Index());
            Assert.Throws<AccessViolationException>(() => CrearController(Roles.Operador).Index());
            Assert.Throws<AccessViolationException>(() => CrearController(null, autenticado: false).Index());
        }

        [Fact]
        public async Task Dashboard_ExitoErrorExcepcionYRol()
        {
            _service.Setup(s => s.ObtenerDashboardAsync())
                .ReturnsAsync(OperationResult<AdminDashboardDto>.SuccessResult(new AdminDashboardDto()));
            var controller = CrearController();
            Assert.IsType<OkObjectResult>(await controller.Dashboard());
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"]);

            _service.Setup(s => s.ObtenerDashboardAsync())
                .ReturnsAsync(OperationResult<AdminDashboardDto>.Failure("Error", "DATABASE_ERROR"));
            Assert.Equal(500, StatusDe(await controller.Dashboard()));

            _service.Setup(s => s.ObtenerDashboardAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Dashboard()));

            _service.Setup(s => s.ObtenerDashboardAsync()).ThrowsAsync(new UnauthorizedAccessException("no auth"));
            var redirect = await CrearController().Dashboard();
            var redirectResult = Assert.IsType<RedirectToActionResult>(redirect);
            Assert.Equal("Login", redirectResult.ActionName);
            Assert.Equal("Access", redirectResult.ControllerName);

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Administrador).Dashboard());
        }

        [Fact]
        public async Task Clientes_ExitoErrorExcepcionYRol()
        {
            _service.Setup(s => s.ObtenerClientesAsync("activas", "Premium", "Alto", "x"))
                .ReturnsAsync(OperationResult<List<AdminClienteDto>>.SuccessResult(new List<AdminClienteDto>()));
            Assert.IsType<OkObjectResult>(await CrearController().Clientes("activas", "Premium", "Alto", "x"));

            _service.Setup(s => s.ObtenerClientesAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<List<AdminClienteDto>>.SuccessResult(null!));
            var clientesNull = await CrearController().Clientes();
            Assert.Empty(Assert.IsType<GenericResponse<AdminClienteDto>>(
                Assert.IsType<OkObjectResult>(clientesNull).Value).ListObject!);
            _service.Setup(s => s.ObtenerClientesAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<List<AdminClienteDto>>.Failure("Error", "FORBIDDEN"));
            Assert.Equal(403, StatusDe(await CrearController().Clientes()));

            _service.Setup(s => s.ObtenerClientesAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Clientes()));

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Clientes());
        }

        [Fact]
        public async Task Nuevas_RiesgoYEventos_ExitoErrorExcepcionYRol()
        {
            _service.Setup(s => s.ObtenerNuevasAsync(30))
                .ReturnsAsync(OperationResult<AdminNuevasDto>.SuccessResult(new AdminNuevasDto()));
            Assert.IsType<OkObjectResult>(await CrearController().Nuevas(30));
            _service.Setup(s => s.ObtenerNuevasAsync(30))
                .ReturnsAsync(OperationResult<AdminNuevasDto>.Failure("Error", "VALIDATION_ERROR"));
            Assert.Equal(400, StatusDe(await CrearController().Nuevas(30)));
            _service.Setup(s => s.ObtenerNuevasAsync(30)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Nuevas(30)));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Nuevas());

            _service.Setup(s => s.ObtenerRiesgoAsync())
                .ReturnsAsync(OperationResult<List<AdminRiesgoItemDto>>.SuccessResult(new List<AdminRiesgoItemDto>()));
            Assert.IsType<OkObjectResult>(await CrearController().Riesgo());
            _service.Setup(s => s.ObtenerRiesgoAsync())
                .ReturnsAsync(OperationResult<List<AdminRiesgoItemDto>>.SuccessResult(null!));
            var riesgoNull = await CrearController().Riesgo();
            Assert.Empty(Assert.IsType<GenericResponse<AdminRiesgoItemDto>>(
                Assert.IsType<OkObjectResult>(riesgoNull).Value).ListObject!);
            _service.Setup(s => s.ObtenerRiesgoAsync())
                .ReturnsAsync(OperationResult<List<AdminRiesgoItemDto>>.Failure(null!, "DATABASE_ERROR"));
            Assert.Equal(500, StatusDe(await CrearController().Riesgo()));
            _service.Setup(s => s.ObtenerRiesgoAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Riesgo()));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Riesgo());

            _service.Setup(s => s.ObtenerEventosWebhookAsync("error", "x"))
                .ReturnsAsync(OperationResult<List<AdminEventoWebhookDto>>.SuccessResult(new List<AdminEventoWebhookDto>()));
            Assert.IsType<OkObjectResult>(await CrearController().EventosWebhook("error", "x"));
            _service.Setup(s => s.ObtenerEventosWebhookAsync(It.IsAny<string?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<List<AdminEventoWebhookDto>>.SuccessResult(null!));
            var eventosNull = await CrearController().EventosWebhook();
            Assert.Empty(Assert.IsType<GenericResponse<AdminEventoWebhookDto>>(
                Assert.IsType<OkObjectResult>(eventosNull).Value).ListObject!);
            _service.Setup(s => s.ObtenerEventosWebhookAsync(It.IsAny<string?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<List<AdminEventoWebhookDto>>.Failure(null!, "DATABASE_ERROR"));
            Assert.Equal(500, StatusDe(await CrearController().EventosWebhook()));
            _service.Setup(s => s.ObtenerEventosWebhookAsync(It.IsAny<string?>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().EventosWebhook()));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).EventosWebhook());
        }

        [Fact]
        public async Task MetricasYExportacion_ExitoErrorExcepcionYRol()
        {
            _service.Setup(s => s.ObtenerMetricasAsync(12))
                .ReturnsAsync(OperationResult<AdminMetricasDto>.SuccessResult(new AdminMetricasDto()));
            Assert.IsType<OkObjectResult>(await CrearController().Metricas(12));
            _service.Setup(s => s.ObtenerMetricasAsync(12))
                .ReturnsAsync(OperationResult<AdminMetricasDto>.Failure("Error", "VALIDATION_ERROR"));
            Assert.Equal(400, StatusDe(await CrearController().Metricas(12)));
            _service.Setup(s => s.ObtenerMetricasAsync(12)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Metricas(12)));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Metricas());

            _service.Setup(s => s.ExportarMetricasCsvAsync(12))
                .ReturnsAsync(OperationResult<string>.SuccessResult("csv"));
            var file = await CrearController().ExportarMetricas(12);
            var fileResult = Assert.IsType<FileContentResult>(file);
            Assert.Equal("text/csv; charset=utf-8", fileResult.ContentType);
            Assert.Equal("metricas-superadmin.csv", fileResult.FileDownloadName);
            _service.Setup(s => s.ExportarMetricasCsvAsync(12))
                .ReturnsAsync(OperationResult<string>.Failure("Error", "VALIDATION_ERROR"));
            Assert.Equal(400, StatusDe(await CrearController().ExportarMetricas(12)));
            _service.Setup(s => s.ExportarMetricasCsvAsync(12)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().ExportarMetricas(12)));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).ExportarMetricas());
        }

        [Fact]
        public async Task FichaYNotas_ExitoErrorExcepcionYRol()
        {
            _service.Setup(s => s.ObtenerFichaAsync(1))
                .ReturnsAsync(OperationResult<AdminFichaDto>.SuccessResult(new AdminFichaDto()));
            Assert.IsType<OkObjectResult>(await CrearController().Ficha(1));
            _service.Setup(s => s.ObtenerFichaAsync(1))
                .ReturnsAsync(OperationResult<AdminFichaDto>.Failure("No", "NOT_FOUND"));
            Assert.Equal(404, StatusDe(await CrearController().Ficha(1)));
            _service.Setup(s => s.ObtenerFichaAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Ficha(1)));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Ficha(1));

            _service.Setup(s => s.ListarNotasAsync(1))
                .ReturnsAsync(OperationResult<List<AdminNotaDto>>.SuccessResult(new List<AdminNotaDto>()));
            Assert.IsType<OkObjectResult>(await CrearController().Notas(1));
            _service.Setup(s => s.ListarNotasAsync(1))
                .ReturnsAsync(OperationResult<List<AdminNotaDto>>.SuccessResult(null!));
            var notasNull = await CrearController().Notas(1);
            Assert.Empty(Assert.IsType<GenericResponse<AdminNotaDto>>(
                Assert.IsType<OkObjectResult>(notasNull).Value).ListObject!);
            _service.Setup(s => s.ListarNotasAsync(1))
                .ReturnsAsync(OperationResult<List<AdminNotaDto>>.Failure(null!, "NOT_FOUND"));
            Assert.Equal(404, StatusDe(await CrearController().Notas(1)));
            _service.Setup(s => s.ListarNotasAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Notas(1)));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Notas(1));

            _service.Setup(s => s.CrearNotaAsync(1, "nota", true))
                .ReturnsAsync(OperationResult<AdminNotaDto>.SuccessResult(new AdminNotaDto { Id = 1, Contenido = "nota" }));
            Assert.IsType<OkObjectResult>(await CrearController().CrearNota(new CrearNotaAdminRequest { IdLicencia = 1, Contenido = "nota", Importante = true }));
            Assert.IsType<BadRequestObjectResult>(await CrearController().CrearNota(null));
            _service.Setup(s => s.CrearNotaAsync(It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<bool>()))
                .ReturnsAsync(OperationResult<AdminNotaDto>.Failure("Error", "VALIDATION_ERROR"));
            Assert.Equal(400, StatusDe(await CrearController().CrearNota(new CrearNotaAdminRequest())));
            _service.Setup(s => s.CrearNotaAsync(It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<bool>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().CrearNota(new CrearNotaAdminRequest())));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).CrearNota(new CrearNotaAdminRequest()));
        }

        [Fact]
        public async Task AccionesDeLicencia_ExitoErrorExcepcionYRol()
        {
            _service.Setup(s => s.ExtenderPruebaAsync(1, 5)).ReturnsAsync(OperationResult.SuccessResult());
            Assert.IsType<OkObjectResult>(await CrearController().ExtenderPrueba(new ExtenderPruebaRequest { IdLicencia = 1, Dias = 5 }));
            Assert.IsType<BadRequestObjectResult>(await CrearController().ExtenderPrueba(null));
            _service.Setup(s => s.ExtenderPruebaAsync(It.IsAny<int>(), It.IsAny<int>()))
                .ReturnsAsync(OperationResult.Failure("Error", "VALIDATION_ERROR"));
            Assert.Equal(400, StatusDe(await CrearController().ExtenderPrueba(new ExtenderPruebaRequest())));
            _service.Setup(s => s.ExtenderPruebaAsync(It.IsAny<int>(), It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().ExtenderPrueba(new ExtenderPruebaRequest())));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).ExtenderPrueba(new ExtenderPruebaRequest()));

            _service.Setup(s => s.SuspenderAsync(1, "motivo")).ReturnsAsync(OperationResult.SuccessResult());
            Assert.IsType<OkObjectResult>(await CrearController().Suspender(new AdminAccionLicenciaRequest { IdLicencia = 1, Motivo = "motivo" }));
            Assert.IsType<BadRequestObjectResult>(await CrearController().Suspender(null));
            _service.Setup(s => s.SuspenderAsync(It.IsAny<int>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult.Failure("No", "NOT_FOUND"));
            Assert.Equal(404, StatusDe(await CrearController().Suspender(new AdminAccionLicenciaRequest())));
            _service.Setup(s => s.SuspenderAsync(It.IsAny<int>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Suspender(new AdminAccionLicenciaRequest())));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Suspender(new AdminAccionLicenciaRequest()));

            _service.Setup(s => s.ReactivarAsync(1, "motivo")).ReturnsAsync(OperationResult.SuccessResult());
            Assert.IsType<OkObjectResult>(await CrearController().Reactivar(new AdminAccionLicenciaRequest { IdLicencia = 1, Motivo = "motivo" }));
            Assert.IsType<BadRequestObjectResult>(await CrearController().Reactivar(null));
            _service.Setup(s => s.ReactivarAsync(It.IsAny<int>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult.Failure("Error", "VALIDATION_ERROR"));
            Assert.Equal(400, StatusDe(await CrearController().Reactivar(new AdminAccionLicenciaRequest())));
            _service.Setup(s => s.ReactivarAsync(It.IsAny<int>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Reactivar(new AdminAccionLicenciaRequest())));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Reactivar(new AdminAccionLicenciaRequest()));
        }
    }
}
