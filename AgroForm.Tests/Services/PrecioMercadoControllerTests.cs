using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class PrecioMercadoControllerTests
    {
        private readonly Mock<IPrecioMercadoService> _service = new();

        private PrecioMercadoController CrearController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var controller = new PrecioMercadoController(_service.Object, Mock.Of<ILogger<PrecioMercadoController>>());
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
                    ControllerName = nameof(PrecioMercadoController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static GranosArPizarraDto PizarraDto() => new()
        {
            Fecha = new DateOnly(2026, 12, 22),
            Fuente = "granos.ar",
            Atribucion = "Datos de mercado: granos.ar",
            Granos = new Dictionary<string, GranosArGranoDto>
            {
                ["soja"] = new() { ArsTn = 577000m, UsdTn = 356.39m, VariacionPct = -0.52m }
            }
        };

        [Fact]
        public void Controller_TieneAtributosDeSeguridadYRateLimit()
        {
            var authorize = typeof(PrecioMercadoController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>().ToList();
            Assert.NotEmpty(authorize);
            Assert.All(authorize, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
            var routes = typeof(PrecioMercadoController).GetCustomAttributes(typeof(RouteAttribute), inherit: true).Cast<RouteAttribute>().ToList();
            Assert.Contains(routes, r => r.Template == "[controller]/[action]");

            foreach (var accion in new[]
            {
                nameof(PrecioMercadoController.Pizarra),
                nameof(PrecioMercadoController.Historico),
                nameof(PrecioMercadoController.Dolar),
                nameof(PrecioMercadoController.FasTeorico),
                nameof(PrecioMercadoController.Referencia)
            })
            {
                var metodo = typeof(PrecioMercadoController).GetMethod(accion)!;
                Assert.NotNull(metodo.GetCustomAttribute<HttpGetAttribute>());
                Assert.Equal(RateLimitPolicies.Reportes,
                    metodo.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName);
            }

            var actualizar = typeof(PrecioMercadoController).GetMethod(nameof(PrecioMercadoController.Actualizar))!;
            Assert.NotNull(actualizar.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(actualizar.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        private static int StatusDe(IActionResult result) => result switch
        {
            NotFoundObjectResult n => n.StatusCode ?? 404,
            BadRequestObjectResult b => b.StatusCode ?? 400,
            ObjectResult o => o.StatusCode ?? 0,
            _ => -1
        };

        [Fact]
        public void Index_DevuelveVista()
        {
            Assert.IsType<ViewResult>(CrearController().Index());
        }

        [Fact]
        public async Task Pizarra_ExitoYErroresMapeados()
        {
            _service.Setup(s => s.ObtenerPizarraAsync(false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(PizarraDto()));
            var controller = CrearController();

            var ok = await controller.Pizarra();
            var okResult = Assert.IsType<OkObjectResult>(ok);
            var body = Assert.IsType<GenericResponse<GranosArPizarraDto>>(okResult.Value);
            Assert.True(body.Success);
            Assert.Equal("soja", body.Object!.Granos.Keys.Single());
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"]);

            foreach (var (code, expectedStatus) in new[]
            {
                ("VALIDATION_ERROR", 400),
                ("NOT_FOUND", 404),
                ("GRANOS_AR_DESHABILITADO", 503),
                ("RATE_LIMIT", 502),
                ("TIMEOUT", 502),
                ("GRANOS_AR_ERROR", 502),
                ("OTRO", 500),
                (null, 500)
            })
            {
                _service.Setup(s => s.ObtenerPizarraAsync(true, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(OperationResult<GranosArPizarraDto>.Failure(
                        code == null ? null! : "Error", code ?? ""));
                var result = await controller.Pizarra(true);
                Assert.Equal(expectedStatus, StatusDe(result));
                var errorBody = Assert.IsType<GenericResponse<object>>(Assert.IsAssignableFrom<ObjectResult>(result).Value);
                Assert.False(errorBody.Success);
                Assert.False(string.IsNullOrWhiteSpace(errorBody.Message));
            }
        }

        [Fact]
        public async Task Pizarra_ExcepcionYAccessViolation()
        {
            _service.Setup(s => s.ObtenerPizarraAsync(false, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var result = await CrearController().Pizarra();
            Assert.Equal(500, StatusDe(result));

            _service.Setup(s => s.ObtenerPizarraAsync(true, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("denegado"));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().Pizarra(true));
        }

        [Fact]
        public async Task HistoricosDolarFasYReferencia_LlamaAlServicioYDevuelveDatos()
        {
            _service.Setup(s => s.ObtenerHistoricoAsync(2, "maiz", true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PrecioMercadoHistoricoDto>.SuccessResult(new PrecioMercadoHistoricoDto { Dias = 2 }));
            _service.Setup(s => s.ObtenerDolarAsync(true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.SuccessResult(new GranosArDolarDto { OficialVenta = 1655m }));
            _service.Setup(s => s.ObtenerFasTeoricoAsync(false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.SuccessResult(new GranosArFasTeoricoDto()));
            _service.Setup(s => s.ObtenerReferenciaAsync("soja", It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PrecioMercadoGranoItemDto>.SuccessResult(new PrecioMercadoGranoItemDto { Cultivo = "soja", Nombre = "Soja" }));
            var controller = CrearController();

            var historicoOk = Assert.IsType<OkObjectResult>(await controller.Historico(2, "maiz", true));
            var historicoBody = Assert.IsType<GenericResponse<PrecioMercadoHistoricoDto>>(historicoOk.Value);
            Assert.True(historicoBody.Success);
            Assert.Equal("Datos de mercado obtenidos correctamente.", historicoBody.Message);
            Assert.Equal(2, historicoBody.Object!.Dias);

            var dolarOk = Assert.IsType<OkObjectResult>(await controller.Dolar(true));
            var dolarBody = Assert.IsType<GenericResponse<GranosArDolarDto>>(dolarOk.Value);
            Assert.True(dolarBody.Success);
            Assert.Equal("Datos de mercado obtenidos correctamente.", dolarBody.Message);
            Assert.Equal(1655m, dolarBody.Object!.OficialVenta);

            var fasOk = Assert.IsType<OkObjectResult>(await controller.FasTeorico());
            var fasBody = Assert.IsType<GenericResponse<GranosArFasTeoricoDto>>(fasOk.Value);
            Assert.True(fasBody.Success);
            Assert.NotNull(fasBody.Object);

            var referenciaOk = Assert.IsType<OkObjectResult>(await controller.Referencia("soja"));
            var referenciaBody = Assert.IsType<GenericResponse<PrecioMercadoGranoItemDto>>(referenciaOk.Value);
            Assert.True(referenciaBody.Success);
            Assert.Equal("soja", referenciaBody.Object!.Cultivo);
            Assert.Equal("Soja", referenciaBody.Object.Nombre);

            _service.Verify(s => s.ObtenerHistoricoAsync(2, "maiz", true, It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ObtenerDolarAsync(true, It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ObtenerFasTeoricoAsync(false, It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ObtenerReferenciaAsync("soja", It.IsAny<CancellationToken>()), Times.Once);

            _service.Setup(s => s.ObtenerReferenciaAsync(null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PrecioMercadoGranoItemDto>.Failure("Falta cultivo", "VALIDATION_ERROR"));
            Assert.Equal(400, StatusDe(await controller.Referencia(null)));
        }

        [Fact]
        public async Task Forzar_SoloAdministradorOSuperAdmin_OperadorNoFuerzaCache()
        {
            _service.Setup(s => s.ObtenerPizarraAsync(false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(PizarraDto()));
            _service.Setup(s => s.ObtenerHistoricoAsync(7, "soja", false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PrecioMercadoHistoricoDto>.SuccessResult(new PrecioMercadoHistoricoDto()));
            _service.Setup(s => s.ObtenerDolarAsync(false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.SuccessResult(new GranosArDolarDto()));
            _service.Setup(s => s.ObtenerFasTeoricoAsync(false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.SuccessResult(new GranosArFasTeoricoDto()));

            var operador = CrearController(Roles.Operador);
            var operadorPizarra = Assert.IsType<OkObjectResult>(await operador.Pizarra(true));
            var operadorPizarraBody = Assert.IsType<GenericResponse<GranosArPizarraDto>>(operadorPizarra.Value);
            Assert.True(operadorPizarraBody.Success);
            Assert.NotNull(operadorPizarraBody.Object);
            Assert.Equal("soja", operadorPizarraBody.Object!.Granos.Keys.Single());

            var operadorHistorico = Assert.IsType<OkObjectResult>(await operador.Historico(7, "soja", true));
            var operadorHistoricoBody = Assert.IsType<GenericResponse<PrecioMercadoHistoricoDto>>(operadorHistorico.Value);
            Assert.True(operadorHistoricoBody.Success);
            Assert.NotNull(operadorHistoricoBody.Object);

            var operadorDolar = Assert.IsType<OkObjectResult>(await operador.Dolar(true));
            var operadorDolarBody = Assert.IsType<GenericResponse<GranosArDolarDto>>(operadorDolar.Value);
            Assert.True(operadorDolarBody.Success);
            Assert.NotNull(operadorDolarBody.Object);

            var operadorFas = Assert.IsType<OkObjectResult>(await operador.FasTeorico(true));
            var operadorFasBody = Assert.IsType<GenericResponse<GranosArFasTeoricoDto>>(operadorFas.Value);
            Assert.True(operadorFasBody.Success);
            Assert.NotNull(operadorFasBody.Object);

            _service.Verify(s => s.ObtenerPizarraAsync(false, It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ObtenerHistoricoAsync(7, "soja", false, It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ObtenerDolarAsync(false, It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ObtenerFasTeoricoAsync(false, It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ObtenerPizarraAsync(true, It.IsAny<CancellationToken>()), Times.Never);
            _service.Verify(s => s.ObtenerHistoricoAsync(It.IsAny<int>(), It.IsAny<string?>(), true, It.IsAny<CancellationToken>()), Times.Never);
            _service.Verify(s => s.ObtenerDolarAsync(true, It.IsAny<CancellationToken>()), Times.Never);
            _service.Verify(s => s.ObtenerFasTeoricoAsync(true, It.IsAny<CancellationToken>()), Times.Never);

            _service.Setup(s => s.ObtenerPizarraAsync(true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(PizarraDto()));
            var admin = CrearController(Roles.Administrador);
            var adminPizarra = Assert.IsType<OkObjectResult>(await admin.Pizarra(true));
            var adminPizarraBody = Assert.IsType<GenericResponse<GranosArPizarraDto>>(adminPizarra.Value);
            Assert.True(adminPizarraBody.Success);
            Assert.Equal("soja", adminPizarraBody.Object!.Granos.Keys.Single());
            _service.Verify(s => s.ObtenerPizarraAsync(true, It.IsAny<CancellationToken>()), Times.Once);

            _service.Setup(s => s.ObtenerDolarAsync(true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.SuccessResult(new GranosArDolarDto()));
            var super = CrearController(Roles.SuperAdmin);
            var superDolar = Assert.IsType<OkObjectResult>(await super.Dolar(true));
            var superDolarBody = Assert.IsType<GenericResponse<GranosArDolarDto>>(superDolar.Value);
            Assert.True(superDolarBody.Success);
            Assert.NotNull(superDolarBody.Object);
            _service.Verify(s => s.ObtenerDolarAsync(true, It.IsAny<CancellationToken>()), Times.Once);

            _service.Setup(s => s.ObtenerDolarAsync(false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.SuccessResult(new GranosArDolarDto()));
            var superDolarFalse = Assert.IsType<OkObjectResult>(await super.Dolar(false));
            var superDolarFalseBody = Assert.IsType<GenericResponse<GranosArDolarDto>>(superDolarFalse.Value);
            Assert.True(superDolarFalseBody.Success);
            Assert.NotNull(superDolarFalseBody.Object);
            _service.Verify(s => s.ObtenerDolarAsync(false, It.IsAny<CancellationToken>()), Times.Exactly(2));

            _service.Setup(s => s.ObtenerHistoricoAsync(3, "trigo", true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PrecioMercadoHistoricoDto>.SuccessResult(new PrecioMercadoHistoricoDto()));
            var adminHistorico = Assert.IsType<OkObjectResult>(await CrearController(Roles.Administrador).Historico(3, "trigo", true));
            var adminHistoricoBody = Assert.IsType<GenericResponse<PrecioMercadoHistoricoDto>>(adminHistorico.Value);
            Assert.True(adminHistoricoBody.Success);
            Assert.NotNull(adminHistoricoBody.Object);
            _service.Verify(s => s.ObtenerHistoricoAsync(3, "trigo", true, It.IsAny<CancellationToken>()), Times.Once);
            _service.Setup(s => s.ObtenerHistoricoAsync(3, "trigo", false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<PrecioMercadoHistoricoDto>.SuccessResult(new PrecioMercadoHistoricoDto()));
            var adminHistoricoFalse = Assert.IsType<OkObjectResult>(await CrearController(Roles.Administrador).Historico(3, "trigo", false));
            var adminHistoricoFalseBody = Assert.IsType<GenericResponse<PrecioMercadoHistoricoDto>>(adminHistoricoFalse.Value);
            Assert.True(adminHistoricoFalseBody.Success);
            Assert.NotNull(adminHistoricoFalseBody.Object);
            _service.Verify(s => s.ObtenerHistoricoAsync(3, "trigo", false, It.IsAny<CancellationToken>()), Times.Once);

            var anonimo = CrearController(null, autenticado: false);
            _service.Setup(s => s.ObtenerFasTeoricoAsync(false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.SuccessResult(new GranosArFasTeoricoDto()));
            var anonimoFas = Assert.IsType<OkObjectResult>(await anonimo.FasTeorico(true));
            var anonimoFasBody = Assert.IsType<GenericResponse<GranosArFasTeoricoDto>>(anonimoFas.Value);
            Assert.True(anonimoFasBody.Success);
            Assert.NotNull(anonimoFasBody.Object);
            _service.Verify(s => s.ObtenerFasTeoricoAsync(false, It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task Actualizar_ExitoErrorRolYExcepcion()
        {
            _service.Setup(s => s.ActualizarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(PizarraDto()));
            var admin = CrearController(Roles.Administrador);
            var ok = Assert.IsType<OkObjectResult>(await admin.Actualizar());
            var body = Assert.IsType<GenericResponse<GranosArPizarraDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Precios de mercado actualizados correctamente.", body.Message);
            Assert.Equal("soja", body.Object!.Granos.Keys.Single());
            Assert.Equal("no-store", admin.Response.Headers["Cache-Control"]);
            _service.Verify(s => s.ActualizarAsync(It.IsAny<CancellationToken>()), Times.Once);

            var super = CrearController(Roles.SuperAdmin);
            var superOk = Assert.IsType<OkObjectResult>(await super.Actualizar());
            var superBody = Assert.IsType<GenericResponse<GranosArPizarraDto>>(superOk.Value);
            Assert.True(superBody.Success);
            Assert.Equal("soja", superBody.Object!.Granos.Keys.Single());
            Assert.Equal("no-store", super.Response.Headers["Cache-Control"]);
            _service.Verify(s => s.ActualizarAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));

            var operador = CrearController(Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Actualizar());
            _service.Verify(s => s.ActualizarAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));

            _service.Setup(s => s.ActualizarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.Failure("Rate limit", "RATE_LIMIT"));
            var rateLimit = await CrearController().Actualizar();
            Assert.Equal(502, StatusDe(rateLimit));
            var rateLimitBody = Assert.IsType<GenericResponse<object>>(
                Assert.IsAssignableFrom<ObjectResult>(rateLimit).Value);
            Assert.False(rateLimitBody.Success);
            Assert.Equal("Rate limit", rateLimitBody.Message);

            _service.Setup(s => s.ActualizarAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var exception = await CrearController().Actualizar();
            Assert.Equal(500, StatusDe(exception));
            var exceptionBody = Assert.IsType<GenericResponse<object>>(
                Assert.IsAssignableFrom<ObjectResult>(exception).Value);
            Assert.False(exceptionBody.Success);
            Assert.Equal("No se pudieron actualizar los precios de mercado.", exceptionBody.Message);
            _service.Verify(s => s.ActualizarAsync(It.IsAny<CancellationToken>()), Times.Exactly(4));
        }
    }
}

