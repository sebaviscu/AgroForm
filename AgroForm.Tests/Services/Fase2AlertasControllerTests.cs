using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2AlertasControllerTests
    {
        private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

        private static List<Claim> Claims(Roles? rol, string? licencia = "1")
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester")
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            if (licencia != null)
                claims.Add(new Claim("Licencia", licencia));
            return claims;
        }

        private static void Configurar(Controller controller, Roles? rol, string? licencia = "1", bool autenticado = true)
        {
            var httpContext = new DefaultHttpContext();
            if (autenticado)
            {
                httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(Claims(rol, licencia), "AgroFormAuth"));
            }
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        private static AlertasController CrearAlertas(
            IAlertasService servicio,
            string vapid = "clave",
            Roles? rol = Roles.Administrador,
            bool autenticado = true)
        {
            var controller = new AlertasController(
                Mock.Of<ILogger<AlertasController>>(),
                servicio,
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["WebPush:PublicKey"] = vapid
                }).Build());
            Configurar(controller, rol, autenticado: autenticado);
            return controller;
        }

        private static PushController CrearPush(
            ISuscripcionPushService servicio,
            Roles? rol = Roles.Administrador)
        {
            var controller = new PushController(Mock.Of<ILogger<PushController>>(), servicio);
            Configurar(controller, rol);
            return controller;
        }

        private static T LeerObject<T>(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<T>>(ok.Value);
            Assert.True(response.Success);
            return response.Object!;
        }

        private static GenericResponse<T> LeerResponse<T>(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            return Assert.IsType<GenericResponse<T>>(ok.Value);
        }

        // ============================================================
        // Atributos / seguridad estática
        // ============================================================

        [Fact]
        public void Controllers_TienenAuthorizeRouteYCsrfEnEscrituras()
        {
            foreach (var tipo in new[] { typeof(AlertasController), typeof(PushController) })
            {
                var authorize = tipo.GetCustomAttribute<AuthorizeAttribute>();
                Assert.NotNull(authorize);
                Assert.Equal("AgroFormAuth", authorize!.AuthenticationSchemes);
                var route = tipo.GetCustomAttribute<RouteAttribute>();
                Assert.NotNull(route);
                Assert.Equal("[controller]/[action]", route!.Template);
            }

            foreach (var accion in new[]
                     {
                         nameof(AlertasController.GuardarRegla),
                         nameof(AlertasController.EliminarRegla),
                         nameof(AlertasController.GuardarPreferencia),
                         nameof(AlertasController.EvaluarAhora),
                         nameof(PushController.Suscribir),
                         nameof(PushController.Desuscribir)
                     })
            {
                var controller = accion.StartsWith("Suscribir") || accion.StartsWith("Desuscribir")
                    ? typeof(PushController)
                    : typeof(AlertasController);
                var metodo = controller.GetMethod(accion)!;
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
                Assert.True(metodo.GetCustomAttribute<HttpPostAttribute>() != null || metodo.GetCustomAttribute<HttpDeleteAttribute>() != null);
            }

            Assert.NotNull(typeof(AlertasController).GetMethod(nameof(AlertasController.Index))!.GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(PushController).GetMethod(nameof(PushController.VapidPublicKey))!.GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(PushController).GetMethod(nameof(PushController.Suscribir))!.GetCustomAttribute<HttpPostAttribute>());
        }

        // ============================================================
        // AlertasController: autorización y roles
        // ============================================================

        [Fact]
        public void Index_AdminYOperador_OK_SinAuthFallido()
        {
            foreach (var rol in new[] { Roles.Administrador, Roles.Operador, Roles.SuperAdmin })
            {
                var controller = CrearAlertas(new Mock<IAlertasService>(MockBehavior.Strict).Object, vapid: " vapid-key ", rol: rol);
                var result = controller.Index();
                Assert.IsType<ViewResult>(result);
                Assert.Equal("vapid-key", (string?)controller.ViewBag.VapidPublicKey);
            }

            var sinAuth = CrearAlertas(new Mock<IAlertasService>(MockBehavior.Strict).Object, autenticado: false);
            Assert.Throws<UnauthorizedAccessException>(() => sinAuth.Index());

            var sinRol = CrearAlertas(new Mock<IAlertasService>(MockBehavior.Strict).Object, rol: null);
            Assert.Throws<AccessViolationException>(() => sinRol.Index());
        }

        [Fact]
        public async Task Operador_NoPuedeAdministrarReglasNiEvaluar()
        {
            var servicio = new Mock<IAlertasService>(MockBehavior.Strict);
            var controller = CrearAlertas(servicio.Object, rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                controller.GuardarRegla(new ReglaAlertaRequest { Tipo = TipoAlerta.Helada }));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.EliminarRegla(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.EvaluarAhora());
            servicio.VerifyNoOtherCalls();

            var sinRol = CrearAlertas(servicio.Object, rol: null);
            await Assert.ThrowsAsync<AccessViolationException>(() => sinRol.GuardarRegla(new ReglaAlertaRequest()));
        }

        [Fact]
        public async Task Operador_PuedeLeerYGuardarPreferencias()
        {
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarReglasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ReglaAlertaDto>>.SuccessResult(new List<ReglaAlertaDto>()));
            servicio.Setup(s => s.ObtenerOpcionesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OpcionesAlertasDto>.SuccessResult(new OpcionesAlertasDto()));
            servicio.Setup(s => s.ListarPreferenciasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PreferenciaAlertaDto>>.SuccessResult(new List<PreferenciaAlertaDto>()));
            servicio.Setup(s => s.GuardarPreferenciaAsync(It.IsAny<PreferenciaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PreferenciaAlertaDto>.SuccessResult(new PreferenciaAlertaDto { Id = 1, Canal = "app" }));
            servicio.Setup(s => s.ListarHistorialAsync(It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<AlertaEnviadaDto>>.SuccessResult(new List<AlertaEnviadaDto>()));
            var controller = CrearAlertas(servicio.Object, rol: Roles.Operador);

            Assert.IsType<OkObjectResult>(await controller.GetReglas());
            Assert.IsType<OkObjectResult>(await controller.GetOpciones());
            Assert.IsType<OkObjectResult>(await controller.GetPreferencias());
            Assert.IsType<OkObjectResult>(await controller.GuardarPreferencia(new PreferenciaAlertaRequest { Canal = "app" }));
            Assert.IsType<OkObjectResult>(await controller.GetHistorial(1));
        }

        [Fact]
        public async Task GuardarRegla_CreaOActualizaYMapeaErrores()
        {
            var request = new ReglaAlertaRequest
            {
                Id = 0,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "app"
            };
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.CrearReglaAsync(request, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ReglaAlertaDto>.SuccessResult(new ReglaAlertaDto { Id = 5, Tipo = TipoAlerta.Helada }));
            var controller = CrearAlertas(servicio.Object);

            var ok = await controller.GuardarRegla(request);
            var resp = LeerResponse<ReglaAlertaDto>(ok);
            Assert.Equal(5, resp.Object!.Id);
            Assert.Contains("creada", resp.Message);

            var updateRequest = new ReglaAlertaRequest { Id = 5, Tipo = TipoAlerta.Lluvia, Canales = "email" };
            servicio.Setup(s => s.ActualizarReglaAsync(5, updateRequest, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ReglaAlertaDto>.SuccessResult(new ReglaAlertaDto { Id = 5, Tipo = TipoAlerta.Lluvia }));
            var okUpdate = await controller.GuardarRegla(updateRequest);
            Assert.Contains("actualizada", LeerResponse<ReglaAlertaDto>(okUpdate).Message);

            var sinDatos = await controller.GuardarRegla(null);
            Assert.IsType<BadRequestObjectResult>(sinDatos);

            servicio.Setup(s => s.CrearReglaAsync(It.IsAny<ReglaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ReglaAlertaDto>.Failure("no existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.GuardarRegla(new ReglaAlertaRequest()));

            servicio.Setup(s => s.CrearReglaAsync(It.IsAny<ReglaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ReglaAlertaDto>.Failure("error db", "DATABASE_ERROR"));
            var dbResult = await controller.GuardarRegla(new ReglaAlertaRequest());
            Assert.Equal(500, Assert.IsType<ObjectResult>(dbResult).StatusCode);

            servicio.Setup(s => s.CrearReglaAsync(It.IsAny<ReglaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var exResult = await controller.GuardarRegla(new ReglaAlertaRequest());
            Assert.Equal(500, Assert.IsType<ObjectResult>(exResult).StatusCode);
        }

        [Fact]
        public async Task EndpointsLecturaYMapeoDeErrores()
        {
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarReglasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ReglaAlertaDto>>.SuccessResult(new List<ReglaAlertaDto>
                {
                    new() { Id = 1, Tipo = TipoAlerta.Helada, Canales = "app" }
                }));
            servicio.Setup(s => s.ObtenerOpcionesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OpcionesAlertasDto>.SuccessResult(new OpcionesAlertasDto
                {
                    Campos = new List<CampoOpcionAlerta> { new() { Id = 1, Nombre = "C" } }
                }));
            servicio.Setup(s => s.ListarPreferenciasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PreferenciaAlertaDto>>.SuccessResult(new List<PreferenciaAlertaDto>()));
            servicio.Setup(s => s.ListarHistorialAsync(7, 100, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<AlertaEnviadaDto>>.SuccessResult(new List<AlertaEnviadaDto>()));
            var controller = CrearAlertas(servicio.Object);

            var reglas = LeerResponse<ReglaAlertaDto>(await controller.GetReglas());
            Assert.Single(reglas.ListObject!);
            var json = JsonSerializer.Serialize((await controller.GetReglas() as OkObjectResult)!.Value, JsonWeb);
            Assert.Contains("\"listObject\":[", json);
            Assert.Contains("\"success\":true", json);

            var opciones = LeerObject<OpcionesAlertasDto>(await controller.GetOpciones());
            Assert.Single(opciones.Campos);
            Assert.IsType<OkObjectResult>(await controller.GetPreferencias());
            Assert.IsType<OkObjectResult>(await controller.GetHistorial(7));

            servicio.Setup(s => s.ListarReglasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ReglaAlertaDto>>.Failure("err", "DATABASE_ERROR"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.GetReglas()).StatusCode);
            servicio.Setup(s => s.ObtenerOpcionesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OpcionesAlertasDto>.Failure("err", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.GetOpciones());
            servicio.Setup(s => s.ListarPreferenciasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PreferenciaAlertaDto>>.Failure("err", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.GetPreferencias());
            servicio.Setup(s => s.ListarHistorialAsync(It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.GetHistorial()).StatusCode);
            servicio.Setup(s => s.ListarReglasAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.GetReglas()).StatusCode);
            servicio.Setup(s => s.ObtenerOpcionesAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.GetOpciones()).StatusCode);
            servicio.Setup(s => s.ListarPreferenciasAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.GetPreferencias()).StatusCode);
            servicio.Setup(s => s.ListarHistorialAsync(It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.GetHistorial()).StatusCode);
        }

        [Fact]
        public async Task EliminarPreferenciasEvaluar_ExitoYErrores()
        {
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.EliminarReglaAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(OperationResult.SuccessResult());
            servicio.Setup(s => s.EliminarReglaAsync(2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("no", "NOT_FOUND"));
            servicio.Setup(s => s.EliminarReglaAsync(3, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            servicio.Setup(s => s.GuardarPreferenciaAsync(It.IsAny<PreferenciaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PreferenciaAlertaDto>.SuccessResult(new PreferenciaAlertaDto { Id = 1, Canal = "app" }));
            servicio.Setup(s => s.EvaluarMiLicenciaAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoEvaluacionAlertasDto>.SuccessResult(new ResultadoEvaluacionAlertasDto
                {
                    ReglasEvaluadas = 2,
                    AlertasEnviadas = 3
                }));
            var controller = CrearAlertas(servicio.Object);

            Assert.IsType<OkObjectResult>(await controller.EliminarRegla(1));
            Assert.IsType<NotFoundObjectResult>(await controller.EliminarRegla(2));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.EliminarRegla(3)).StatusCode);

            Assert.IsType<BadRequestObjectResult>(await controller.GuardarPreferencia(null));
            servicio.Setup(s => s.GuardarPreferenciaAsync(It.IsAny<PreferenciaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PreferenciaAlertaDto>.Failure("mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.GuardarPreferencia(new PreferenciaAlertaRequest()));
            servicio.Setup(s => s.GuardarPreferenciaAsync(It.IsAny<PreferenciaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.GuardarPreferencia(new PreferenciaAlertaRequest())).StatusCode);

            var evaluado = await controller.EvaluarAhora();
            var respEval = LeerResponse<ResultadoEvaluacionAlertasDto>(evaluado);
            Assert.Equal(3, respEval.Object!.AlertasEnviadas);
            Assert.Contains("2 regla", respEval.Message);

            servicio.Setup(s => s.EvaluarMiLicenciaAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoEvaluacionAlertasDto>.Failure("sin licencia", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.EvaluarAhora());
            servicio.Setup(s => s.EvaluarMiLicenciaAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.EvaluarAhora()).StatusCode);
        }

        // ============================================================
        // PushController
        // ============================================================

        [Fact]
        public async Task Push_VapidKeyYListar()
        {
            var servicio = new Mock<ISuscripcionPushService>();
            servicio.Setup(s => s.ObtenerVapidPublicKeyAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<string>.SuccessResult("clave"));
            servicio.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<SuscripcionPushDto>>.SuccessResult(new List<SuscripcionPushDto>
                {
                    new() { Id = 1, Activa = true }
                }));
            var controller = CrearPush(servicio.Object, rol: Roles.Operador);

            var key = await controller.VapidPublicKey();
            Assert.Equal("clave", LeerObject<string>(key));

            var lista = await controller.Listar();
            var resp = LeerResponse<SuscripcionPushDto>(lista);
            Assert.Single(resp.ListObject!);

            servicio.Setup(s => s.ObtenerVapidPublicKeyAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<string>.SuccessResult(""));
            var vacia = await controller.VapidPublicKey();
            Assert.Contains("no está configurado", LeerResponse<string>(vacia).Message);

            servicio.Setup(s => s.ObtenerVapidPublicKeyAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<string>.Failure("err", "DATABASE_ERROR"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.VapidPublicKey()).StatusCode);
            servicio.Setup(s => s.ObtenerVapidPublicKeyAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.VapidPublicKey()).StatusCode);
            servicio.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<SuscripcionPushDto>>.Failure("no", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.Listar());
            servicio.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Listar()).StatusCode);
        }

        [Fact]
        public async Task Push_SuscribirYDesuscribir()
        {
            var servicio = new Mock<ISuscripcionPushService>();
            var request = new SuscribirPushRequest
            {
                Endpoint = "https://push.test/a",
                P256dh = "p",
                Auth = "a"
            };
            servicio.Setup(s => s.SuscribirAsync(request, "test-agent", It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionPushDto>.SuccessResult(new SuscripcionPushDto { Id = 4, Activa = true }));
            var controller = CrearPush(servicio.Object);
            controller.HttpContext.Request.Headers["User-Agent"] = "test-agent";

            var ok = await controller.Suscribir(request);
            Assert.Equal(4, LeerObject<SuscripcionPushDto>(ok).Id);
            var userAgentRecibido = servicio.Invocations
                .Where(i => i.Method.Name == nameof(ISuscripcionPushService.SuscribirAsync))
                .Select(i => i.Arguments[1] as string)
                .FirstOrDefault();
            Assert.Equal("test-agent", userAgentRecibido);

            Assert.IsType<BadRequestObjectResult>(await controller.Suscribir(null));

            servicio.Setup(s => s.SuscribirAsync(It.IsAny<SuscribirPushRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionPushDto>.Failure("mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.Suscribir(request));
            servicio.Setup(s => s.SuscribirAsync(It.IsAny<SuscribirPushRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionPushDto>.Failure("db", "DATABASE_ERROR"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Suscribir(request)).StatusCode);
            servicio.Setup(s => s.SuscribirAsync(It.IsAny<SuscribirPushRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Suscribir(request)).StatusCode);

            var baja = new DesuscribirPushRequest { Endpoint = "https://push.test/a" };
            servicio.Setup(s => s.DesuscribirAsync(baja, It.IsAny<CancellationToken>())).ReturnsAsync(OperationResult.SuccessResult());
            Assert.IsType<OkObjectResult>(await controller.Desuscribir(baja));
            Assert.IsType<BadRequestObjectResult>(await controller.Desuscribir(null));

            servicio.Setup(s => s.DesuscribirAsync(It.IsAny<DesuscribirPushRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("no", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.Desuscribir(baja));
            servicio.Setup(s => s.DesuscribirAsync(It.IsAny<DesuscribirPushRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("db", "DATABASE_ERROR"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Desuscribir(baja)).StatusCode);
            servicio.Setup(s => s.DesuscribirAsync(It.IsAny<DesuscribirPushRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Desuscribir(baja)).StatusCode);
        }
    }
}
