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

            var reglas = LeerResponse<ReglaAlertaDto>(await controller.GetReglas());
            Assert.NotNull(reglas.ListObject);
            Assert.Empty(reglas.ListObject);
            Assert.Equal("Reglas de alerta obtenidas correctamente.", reglas.Message);

            var opciones = LeerResponse<OpcionesAlertasDto>(await controller.GetOpciones());
            Assert.NotNull(opciones.Object);
            Assert.Equal("Opciones de alertas obtenidas correctamente.", opciones.Message);

            var preferencias = LeerResponse<PreferenciaAlertaDto>(await controller.GetPreferencias());
            Assert.NotNull(preferencias.ListObject);
            Assert.Empty(preferencias.ListObject);
            Assert.Equal("Preferencias de alertas obtenidas correctamente.", preferencias.Message);

            var guardar = LeerResponse<PreferenciaAlertaDto>(
                await controller.GuardarPreferencia(new PreferenciaAlertaRequest { Canal = "app" }));
            Assert.Equal(1, guardar.Object!.Id);
            Assert.Equal("app", guardar.Object.Canal);
            Assert.Equal("Preferencia de alerta guardada correctamente.", guardar.Message);

            var historial = LeerResponse<AlertaEnviadaDto>(await controller.GetHistorial(1));
            Assert.NotNull(historial.ListObject);
            Assert.Empty(historial.ListObject);
            Assert.Equal("Historial de alertas obtenido correctamente.", historial.Message);

            servicio.Verify(s => s.ListarReglasAsync(It.IsAny<CancellationToken>()), Times.Once);
            servicio.Verify(s => s.ObtenerOpcionesAsync(It.IsAny<CancellationToken>()), Times.Once);
            servicio.Verify(s => s.ListarPreferenciasAsync(It.IsAny<CancellationToken>()), Times.Once);
            servicio.Verify(s => s.GuardarPreferenciaAsync(
                It.Is<PreferenciaAlertaRequest>(r => r.Canal == "app"),
                It.IsAny<CancellationToken>()), Times.Once);
            servicio.Verify(s => s.ListarHistorialAsync(1, It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
            servicio.VerifyNoOtherCalls();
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

            var eliminarOk = LeerResponse<bool>(await controller.EliminarRegla(1));
            Assert.True(eliminarOk.Object);
            Assert.Equal("Regla de alerta eliminada correctamente.", eliminarOk.Message);
            var eliminarNotFound = Assert.IsType<NotFoundObjectResult>(await controller.EliminarRegla(2));
            var eliminarNotFoundBody = Assert.IsType<GenericResponse<bool>>(eliminarNotFound.Value);
            Assert.False(eliminarNotFoundBody.Success);
            Assert.Equal("no", eliminarNotFoundBody.Message);
            var eliminarException = Assert.IsType<ObjectResult>(await controller.EliminarRegla(3));
            Assert.Equal(500, eliminarException.StatusCode);
            var eliminarExceptionBody = Assert.IsType<GenericResponse<object>>(eliminarException.Value);
            Assert.False(eliminarExceptionBody.Success);
            Assert.Equal("No se pudo eliminar la regla de alerta.", eliminarExceptionBody.Message);

            var preferenciaNula = Assert.IsType<BadRequestObjectResult>(await controller.GuardarPreferencia(null));
            var preferenciaNulaBody = Assert.IsType<GenericResponse<PreferenciaAlertaDto>>(preferenciaNula.Value);
            Assert.False(preferenciaNulaBody.Success);
            Assert.Equal("Los datos de la preferencia son inválidos.", preferenciaNulaBody.Message);
            servicio.Setup(s => s.GuardarPreferenciaAsync(It.IsAny<PreferenciaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PreferenciaAlertaDto>.Failure("mal", "VALIDATION_ERROR"));
            var preferenciaError = Assert.IsType<BadRequestObjectResult>(
                await controller.GuardarPreferencia(new PreferenciaAlertaRequest()));
            var preferenciaErrorBody = Assert.IsType<GenericResponse<PreferenciaAlertaDto>>(preferenciaError.Value);
            Assert.False(preferenciaErrorBody.Success);
            Assert.Equal("mal", preferenciaErrorBody.Message);
            servicio.Setup(s => s.GuardarPreferenciaAsync(It.IsAny<PreferenciaAlertaRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            var preferenciaException = Assert.IsType<ObjectResult>(
                await controller.GuardarPreferencia(new PreferenciaAlertaRequest()));
            Assert.Equal(500, preferenciaException.StatusCode);
            var preferenciaExceptionBody = Assert.IsType<GenericResponse<object>>(preferenciaException.Value);
            Assert.False(preferenciaExceptionBody.Success);
            Assert.Equal("No se pudo guardar la preferencia de alerta.", preferenciaExceptionBody.Message);

            var evaluado = await controller.EvaluarAhora();
            var respEval = LeerResponse<ResultadoEvaluacionAlertasDto>(evaluado);
            Assert.Equal(2, respEval.Object!.ReglasEvaluadas);
            Assert.Equal(3, respEval.Object.AlertasEnviadas);
            Assert.Contains("2 regla", respEval.Message);
            Assert.Equal("Evaluación completada: 3 alerta(s) enviada(s) en 2 regla(s).", respEval.Message);

            servicio.Setup(s => s.EvaluarMiLicenciaAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoEvaluacionAlertasDto>.Failure("sin licencia", "VALIDATION_ERROR"));
            var evaluarError = Assert.IsType<BadRequestObjectResult>(await controller.EvaluarAhora());
            var evaluarErrorBody = Assert.IsType<GenericResponse<ResultadoEvaluacionAlertasDto>>(evaluarError.Value);
            Assert.False(evaluarErrorBody.Success);
            Assert.Equal("sin licencia", evaluarErrorBody.Message);
            servicio.Setup(s => s.EvaluarMiLicenciaAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            var evaluarException = Assert.IsType<ObjectResult>(await controller.EvaluarAhora());
            Assert.Equal(500, evaluarException.StatusCode);
            var evaluarExceptionBody = Assert.IsType<GenericResponse<object>>(evaluarException.Value);
            Assert.False(evaluarExceptionBody.Success);
            Assert.Equal("No se pudieron evaluar las alertas.", evaluarExceptionBody.Message);

            servicio.Verify(s => s.EliminarReglaAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            servicio.Verify(s => s.EliminarReglaAsync(2, It.IsAny<CancellationToken>()), Times.Once);
            servicio.Verify(s => s.EliminarReglaAsync(3, It.IsAny<CancellationToken>()), Times.Once);
            servicio.Verify(s => s.GuardarPreferenciaAsync(
                It.IsAny<PreferenciaAlertaRequest>(),
                It.IsAny<CancellationToken>()), Times.Exactly(2));
            servicio.Verify(s => s.EvaluarMiLicenciaAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
            servicio.VerifyNoOtherCalls();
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
            var suscribirResp = LeerResponse<SuscripcionPushDto>(ok);
            Assert.Equal(4, suscribirResp.Object!.Id);
            Assert.True(suscribirResp.Object.Activa);
            Assert.Equal("Notificaciones push activadas correctamente.", suscribirResp.Message);
            var userAgentRecibido = servicio.Invocations
                .Where(i => i.Method.Name == nameof(ISuscripcionPushService.SuscribirAsync))
                .Select(i => i.Arguments[1] as string)
                .FirstOrDefault();
            Assert.Equal("test-agent", userAgentRecibido);
            servicio.Verify(s => s.SuscribirAsync(request, "test-agent", It.IsAny<CancellationToken>()), Times.Once);

            var suscribirNulo = Assert.IsType<BadRequestObjectResult>(await controller.Suscribir(null));
            var suscribirNuloBody = Assert.IsType<GenericResponse<SuscripcionPushDto>>(suscribirNulo.Value);
            Assert.False(suscribirNuloBody.Success);
            Assert.Equal("Los datos de la suscripción son inválidos.", suscribirNuloBody.Message);

            servicio.Setup(s => s.SuscribirAsync(It.IsAny<SuscribirPushRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionPushDto>.Failure("mal", "VALIDATION_ERROR"));
            var suscribirError = Assert.IsType<BadRequestObjectResult>(await controller.Suscribir(request));
            var suscribirErrorBody = Assert.IsType<GenericResponse<SuscripcionPushDto>>(suscribirError.Value);
            Assert.False(suscribirErrorBody.Success);
            Assert.Equal("mal", suscribirErrorBody.Message);
            servicio.Setup(s => s.SuscribirAsync(It.IsAny<SuscribirPushRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<SuscripcionPushDto>.Failure("db", "DATABASE_ERROR"));
            var suscribirDb = Assert.IsType<ObjectResult>(await controller.Suscribir(request));
            Assert.Equal(500, suscribirDb.StatusCode);
            var suscribirDbBody = Assert.IsType<GenericResponse<SuscripcionPushDto>>(suscribirDb.Value);
            Assert.False(suscribirDbBody.Success);
            Assert.Equal("db", suscribirDbBody.Message);
            servicio.Setup(s => s.SuscribirAsync(It.IsAny<SuscribirPushRequest>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            var suscribirException = Assert.IsType<ObjectResult>(await controller.Suscribir(request));
            Assert.Equal(500, suscribirException.StatusCode);
            var suscribirExceptionBody = Assert.IsType<GenericResponse<object>>(suscribirException.Value);
            Assert.False(suscribirExceptionBody.Success);
            Assert.Equal("No se pudo guardar la suscripción push.", suscribirExceptionBody.Message);

            var baja = new DesuscribirPushRequest { Endpoint = "https://push.test/a" };
            servicio.Setup(s => s.DesuscribirAsync(baja, It.IsAny<CancellationToken>())).ReturnsAsync(OperationResult.SuccessResult());
            var desuscribirOk = Assert.IsType<OkObjectResult>(await controller.Desuscribir(baja));
            var desuscribirBody = Assert.IsType<GenericResponse<bool>>(desuscribirOk.Value);
            Assert.True(desuscribirBody.Success);
            Assert.True(desuscribirBody.Object);
            Assert.Equal("Notificaciones push desactivadas correctamente.", desuscribirBody.Message);
            servicio.Verify(s => s.DesuscribirAsync(baja, It.IsAny<CancellationToken>()), Times.Once);

            var desuscribirNulo = Assert.IsType<BadRequestObjectResult>(await controller.Desuscribir(null));
            var desuscribirNuloBody = Assert.IsType<GenericResponse<bool>>(desuscribirNulo.Value);
            Assert.False(desuscribirNuloBody.Success);
            Assert.Equal("Los datos de la baja son inválidos.", desuscribirNuloBody.Message);

            servicio.Setup(s => s.DesuscribirAsync(It.IsAny<DesuscribirPushRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("no", "NOT_FOUND"));
            var desuscribirNotFound = Assert.IsType<NotFoundObjectResult>(await controller.Desuscribir(baja));
            var desuscribirNotFoundBody = Assert.IsType<GenericResponse<bool>>(desuscribirNotFound.Value);
            Assert.False(desuscribirNotFoundBody.Success);
            Assert.Equal("no", desuscribirNotFoundBody.Message);
            servicio.Setup(s => s.DesuscribirAsync(It.IsAny<DesuscribirPushRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("db", "DATABASE_ERROR"));
            var desuscribirDb = Assert.IsType<ObjectResult>(await controller.Desuscribir(baja));
            Assert.Equal(500, desuscribirDb.StatusCode);
            var desuscribirDbBody = Assert.IsType<GenericResponse<bool>>(desuscribirDb.Value);
            Assert.False(desuscribirDbBody.Success);
            Assert.Equal("db", desuscribirDbBody.Message);
            servicio.Setup(s => s.DesuscribirAsync(It.IsAny<DesuscribirPushRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("boom"));
            var desuscribirException = Assert.IsType<ObjectResult>(await controller.Desuscribir(baja));
            Assert.Equal(500, desuscribirException.StatusCode);
            var desuscribirExceptionBody = Assert.IsType<GenericResponse<object>>(desuscribirException.Value);
            Assert.False(desuscribirExceptionBody.Success);
            Assert.Equal("No se pudo dar de baja la suscripción push.", desuscribirExceptionBody.Message);

            servicio.Verify(s => s.SuscribirAsync(
                It.IsAny<SuscribirPushRequest>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Exactly(4));
            servicio.Verify(s => s.DesuscribirAsync(
                It.IsAny<DesuscribirPushRequest>(),
                It.IsAny<CancellationToken>()), Times.Exactly(4));
            servicio.VerifyNoOtherCalls();
        }
    }
}
