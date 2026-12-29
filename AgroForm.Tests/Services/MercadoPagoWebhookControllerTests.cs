using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class MercadoPagoWebhookControllerTests
    {
        private const string Secreto = "secreto-webhook-test";
        private readonly Mock<ISuscripcionMercadoPagoService> _service = new();

        private static string Firmar(string dataId, string requestId, string? ts = null)
        {
            ts ??= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
            var manifest = $"id:{dataId};request-id:{requestId};ts:{ts};";
            var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secreto), Encoding.UTF8.GetBytes(manifest));
            return $"ts={ts},v1={Convert.ToHexString(hash).ToLowerInvariant()}";
        }

        private MercadoPagoWebhookController CrearController(
            string? secret = Secreto,
            string? body = "{}",
            string? signature = null,
            string? requestId = "req-1")
        {
            var settings = new Dictionary<string, string?>();
            if (secret != null)
                settings["MercadoPago:WebhookSecret"] = secret;
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(settings)
                .Build();

            var controller = new MercadoPagoWebhookController(
                Mock.Of<ILogger<MercadoPagoWebhookController>>(),
                _service.Object,
                configuration);

            var httpContext = new DefaultHttpContext();
            if (body != null)
                httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
            if (signature != null)
                httpContext.Request.Headers["x-signature"] = signature;
            if (requestId != null)
                httpContext.Request.Headers["x-request-id"] = requestId;

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(MercadoPagoWebhookController),
                    ActionName = nameof(MercadoPagoWebhookController.Recibir)
                }
            };
            return controller;
        }

        private void ConfigurarExito(WebhookProcesamientoDto? data = null, bool duplicado = false)
        {
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.SuccessResult(data ?? new WebhookProcesamientoDto
                {
                    EventKey = "key",
                    Procesado = true,
                    Duplicado = duplicado,
                    IdSuscripcion = 10,
                    EstadoSuscripcion = "authorized"
                }));
        }

        private static int StatusDe(IActionResult result)
        {
            return result switch
            {
                ObjectResult objectResult => objectResult.StatusCode ?? 0,
                UnauthorizedResult => StatusCodes.Status401Unauthorized,
                _ => 0
            };
        }

        [Fact]
        public void Controller_TieneAtributosDeSeguridadYRuta()
        {
            var tipo = typeof(MercadoPagoWebhookController);
            Assert.NotNull(tipo.GetCustomAttribute<ApiControllerAttribute>());
            Assert.NotNull(tipo.GetCustomAttribute<AllowAnonymousAttribute>());
            var route = tipo.GetCustomAttribute<RouteAttribute>();
            Assert.NotNull(route);
            Assert.Equal("api/pagos/mercadopago/webhook", route!.Template);

            var metodo = tipo.GetMethod(nameof(MercadoPagoWebhookController.Recibir));
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(metodo.GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>());
            var rateLimit = metodo.GetCustomAttribute<EnableRateLimitingAttribute>();
            Assert.NotNull(rateLimit);
            Assert.Equal("webhook", rateLimit!.PolicyName);
        }

        [Fact]
        public async Task Recibir_SinSecreto_Devuelve500SinLlamarServicio()
        {
            var controller = CrearController(secret: null);

            var result = await controller.Recibir(CancellationToken.None);

            Assert.Equal(StatusCodes.Status500InternalServerError, StatusDe(result));
            var body = Assert.IsType<GenericResponse<object>>(Assert.IsType<ObjectResult>(result).Value);
            Assert.False(body.Success);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Recibir_SinDataId_DevuelveBadRequestSinValidarFirma()
        {
            var controller = CrearController(body: "{}", signature: null, requestId: null);

            var result = await controller.Recibir(CancellationToken.None);

            Assert.IsType<BadRequestObjectResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Recibir_FirmaInvalidaOFaltante_Devuelve401()
        {
            var invalida = CrearController(
                body: "{}",
                signature: "ts=123,v1=abcdef",
                requestId: "req-1");
            var result = await invalida.Recibir(CancellationToken.None, "123", "subscription_preapproval");
            Assert.IsType<UnauthorizedObjectResult>(result);

            var sinHeaders = CrearController(body: "{}", signature: null, requestId: null);
            var resultSinHeaders = await sinHeaders.Recibir(CancellationToken.None, "123", "payment");
            Assert.IsType<UnauthorizedObjectResult>(resultSinHeaders);

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Recibir_TsFueraDeRangoEnFirma_Devuelve401SinLlamarServicio()
        {
            var controller = CrearController(
                body: "{}",
                signature: $"ts=9223372036854775807,v1={new string('a', 64)}",
                requestId: "req-1");

            var result = await controller.Recibir(CancellationToken.None, "123", "subscription_preapproval");

            Assert.IsType<UnauthorizedObjectResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Recibir_ExtraeDatosDelBodyYProcesa()
        {
            const string body = """
            {
              "id": 999,
              "type": "subscription_preapproval",
              "action": "updated",
              "data": { "id": 777 }
            }
            """;
            var signature = Firmar("777", "req-body");
            var controller = CrearController(body: body, signature: signature, requestId: "req-body");
            ProcesarWebhookRequest? capturado = null;
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .Callback<ProcesarWebhookRequest, CancellationToken>((r, _) => capturado = r)
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto
                {
                    EventKey = "key",
                    Procesado = true,
                    IdSuscripcion = 10,
                    EstadoSuscripcion = "authorized"
                }));

            var result = await controller.Recibir(CancellationToken.None);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Contains("procesado", response.Message, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(capturado);
            Assert.Equal("777", capturado!.ResourceId);
            Assert.Equal("subscription_preapproval", capturado.Tipo);
            Assert.Equal("updated", capturado.Accion);
            Assert.Equal("999", capturado.EventId);
            Assert.Equal(body, capturado.Payload);
        }

        [Fact]
        public async Task Recibir_QuerySobrescribeBodyYMensajeDuplicado()
        {
            const string body = """
            {
              "id": "evt-body",
              "type": "tipo-body",
              "action": "accion-body",
              "data": { "id": "body-id" }
            }
            """;
            var signature = Firmar("query-id", "req-query");
            var controller = CrearController(body: body, signature: signature, requestId: "req-query");
            ProcesarWebhookRequest? capturado = null;
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .Callback<ProcesarWebhookRequest, CancellationToken>((r, _) => capturado = r)
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto
                {
                    EventKey = "key",
                    Procesado = true,
                    Duplicado = true
                }));

            var result = await controller.Recibir(
                CancellationToken.None, "query-id", "query-type", "query-action");

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok.Value);
            Assert.Contains("ya procesado", response.Message, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(capturado);
            Assert.Equal("query-id", capturado!.ResourceId);
            Assert.Equal("query-type", capturado.Tipo);
            Assert.Equal("query-action", capturado.Accion);
            Assert.Equal("evt-body", capturado.EventId);
        }

        [Fact]
        public async Task Recibir_BodyInvalidoOVacio_UsaQueryYNoRompe()
        {
            var signature = Firmar("123", "req-1");
            var service = new Mock<ISuscripcionMercadoPagoService>();
            service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto { Procesado = true }));

            var conBodyInvalido = new MercadoPagoWebhookController(
                Mock.Of<ILogger<MercadoPagoWebhookController>>(),
                service.Object,
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:WebhookSecret"] = Secreto
                }).Build());
            var httpInvalido = new DefaultHttpContext();
            httpInvalido.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("no-json"));
            httpInvalido.Request.Headers["x-signature"] = signature;
            httpInvalido.Request.Headers["x-request-id"] = "req-1";
            conBodyInvalido.ControllerContext = new ControllerContext { HttpContext = httpInvalido };

            var r1 = await conBodyInvalido.Recibir(CancellationToken.None, "123", "payment", "created");
            var ok1 = Assert.IsType<OkObjectResult>(r1);
            var body1 = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok1.Value);
            Assert.True(body1.Success);
            Assert.Equal("Evento de Mercado Pago procesado correctamente.", body1.Message);
            Assert.NotNull(body1.Object);
            Assert.True(body1.Object!.Procesado);
            service.Verify(s => s.ProcesarWebhookAsync(
                It.Is<ProcesarWebhookRequest>(r =>
                    r.ResourceId == "123" &&
                    r.Tipo == "payment" &&
                    r.Accion == "created" &&
                    r.EventId == null &&
                    r.Payload == "no-json"),
                It.IsAny<CancellationToken>()), Times.Once);

            var conBodyArray = new MercadoPagoWebhookController(
                Mock.Of<ILogger<MercadoPagoWebhookController>>(),
                service.Object,
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:WebhookSecret"] = Secreto
                }).Build());
            var httpArray = new DefaultHttpContext();
            httpArray.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("[]"));
            httpArray.Request.Headers["x-signature"] = signature;
            httpArray.Request.Headers["x-request-id"] = "req-1";
            conBodyArray.ControllerContext = new ControllerContext { HttpContext = httpArray };

            var r2 = await conBodyArray.Recibir(CancellationToken.None, "123", "payment", "created");
            var ok2 = Assert.IsType<OkObjectResult>(r2);
            var body2 = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok2.Value);
            Assert.True(body2.Success);
            Assert.Equal("Evento de Mercado Pago procesado correctamente.", body2.Message);
            Assert.NotNull(body2.Object);
            Assert.True(body2.Object!.Procesado);
            service.Verify(s => s.ProcesarWebhookAsync(
                It.Is<ProcesarWebhookRequest>(r =>
                    r.ResourceId == "123" &&
                    r.Tipo == "payment" &&
                    r.Accion == "created" &&
                    r.EventId == null &&
                    r.Payload == "[]"),
                It.IsAny<CancellationToken>()), Times.Once);

            var conBodyRaro = new MercadoPagoWebhookController(
                Mock.Of<ILogger<MercadoPagoWebhookController>>(),
                service.Object,
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:WebhookSecret"] = Secreto
                }).Build());
            var httpRaro = new DefaultHttpContext();
            httpRaro.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{ "data": "no-objeto", "type": null, "id": 55 }"""));
            httpRaro.Request.Headers["x-signature"] = signature;
            httpRaro.Request.Headers["x-request-id"] = "req-1";
            conBodyRaro.ControllerContext = new ControllerContext { HttpContext = httpRaro };

            var r3 = await conBodyRaro.Recibir(CancellationToken.None, "123", "payment");
            var ok3 = Assert.IsType<OkObjectResult>(r3);
            var body3 = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok3.Value);
            Assert.True(body3.Success);
            Assert.Equal("Evento de Mercado Pago procesado correctamente.", body3.Message);
            Assert.NotNull(body3.Object);
            Assert.True(body3.Object!.Procesado);
            service.Verify(s => s.ProcesarWebhookAsync(
                It.Is<ProcesarWebhookRequest>(r =>
                    r.ResourceId == "123" &&
                    r.Tipo == "payment" &&
                    r.Accion == null &&
                    r.EventId == "55" &&
                    r.Payload == """{ "data": "no-objeto", "type": null, "id": 55 }"""),
                It.IsAny<CancellationToken>()), Times.Once);

            var conBodyVacio = new MercadoPagoWebhookController(
                Mock.Of<ILogger<MercadoPagoWebhookController>>(),
                service.Object,
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:WebhookSecret"] = Secreto
                }).Build());
            var httpVacio = new DefaultHttpContext();
            httpVacio.Request.Body = new MemoryStream();
            httpVacio.Request.Headers["x-signature"] = signature;
            httpVacio.Request.Headers["x-request-id"] = "req-1";
            conBodyVacio.ControllerContext = new ControllerContext { HttpContext = httpVacio };

            var r4 = await conBodyVacio.Recibir(CancellationToken.None, "123", "payment");
            var ok4 = Assert.IsType<OkObjectResult>(r4);
            var body4 = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok4.Value);
            Assert.True(body4.Success);
            Assert.Equal("Evento de Mercado Pago procesado correctamente.", body4.Message);
            Assert.NotNull(body4.Object);
            Assert.True(body4.Object!.Procesado);
            service.Verify(s => s.ProcesarWebhookAsync(
                It.Is<ProcesarWebhookRequest>(r =>
                    r.ResourceId == "123" &&
                    r.Tipo == "payment" &&
                    r.Accion == null &&
                    r.EventId == null &&
                    r.Payload == null),
                It.IsAny<CancellationToken>()), Times.Once);
            service.Verify(s => s.ProcesarWebhookAsync(
                It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(4));
        }

        [Fact]
        public async Task Recibir_BodyConDataIdStringYBodySinData()
        {
            var signature = Firmar("body-id", "req-1");
            var controller = CrearController(
                body: """{ "data": { "id": "body-id" }, "type": "payment", "action": "created" }""",
                signature: signature,
                requestId: "req-1");
            ConfigurarExito();

            var result = await controller.Recibir(CancellationToken.None);
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Evento de Mercado Pago procesado correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal("key", response.Object!.EventKey);
            Assert.True(response.Object.Procesado);
            Assert.Equal(10, response.Object.IdSuscripcion);
            Assert.Equal("authorized", response.Object.EstadoSuscripcion);
            _service.Verify(s => s.ProcesarWebhookAsync(
                It.Is<ProcesarWebhookRequest>(r =>
                    r.ResourceId == "body-id" &&
                    r.Tipo == "payment" &&
                    r.Accion == "created" &&
                    r.EventId == null &&
                    r.Payload == """{ "data": { "id": "body-id" }, "type": "payment", "action": "created" }"""),
                It.IsAny<CancellationToken>()), Times.Once);

            var sinData = CrearController(
                body: """{ "type": "payment" }""",
                signature: Firmar("sin-data", "req-1"),
                requestId: "req-1");
            var resultSinData = await sinData.Recibir(CancellationToken.None, "sin-data");
            var okSinData = Assert.IsType<OkObjectResult>(resultSinData);
            var responseSinData = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(okSinData.Value);
            Assert.True(responseSinData.Success);
            Assert.Equal("Evento de Mercado Pago procesado correctamente.", responseSinData.Message);
            Assert.NotNull(responseSinData.Object);
            Assert.Equal("key", responseSinData.Object!.EventKey);
            _service.Verify(s => s.ProcesarWebhookAsync(
                It.Is<ProcesarWebhookRequest>(r =>
                    r.ResourceId == "sin-data" &&
                    r.Tipo == "payment" &&
                    r.Accion == null &&
                    r.EventId == null &&
                    r.Payload == """{ "type": "payment" }"""),
                It.IsAny<CancellationToken>()), Times.Once);
            _service.Verify(s => s.ProcesarWebhookAsync(
                It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task Recibir_ErrorDeValidacionDelServicio_Devuelve400()
        {
            var signature = Firmar("123", "req-1");
            var controller = CrearController(body: "{}", signature: signature, requestId: "req-1");
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.Failure("Evento inválido", "VALIDATION_ERROR"));

            var result = await controller.Recibir(CancellationToken.None, "123", "payment");

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Evento inválido", response.Message);
        }

        [Fact]
        public async Task Recibir_ConfigurationError_Devuelve503()
        {
            var signature = Firmar("123", "req-1");
            var controller = CrearController(body: "{}", signature: signature, requestId: "req-1");
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.Failure("Falta configurar", "CONFIGURATION_ERROR"));

            var result = await controller.Recibir(CancellationToken.None, "123", "payment");

            Assert.Equal(StatusCodes.Status503ServiceUnavailable, StatusDe(result));
        }

        [Fact]
        public async Task Recibir_ErrorDelServicioOExcepcion_Devuelve500SinDetalle()
        {
            var signature = Firmar("123", "req-1");
            var controller = CrearController(body: "{}", signature: signature, requestId: "req-1");
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.Failure("detalle interno", "MERCADO_PAGO_ERROR"));

            var error = await controller.Recibir(CancellationToken.None, "123", "payment");
            var errorObj = Assert.IsType<ObjectResult>(error);
            Assert.Equal(StatusCodes.Status500InternalServerError, errorObj.StatusCode);
            var body = Assert.IsType<GenericResponse<object>>(errorObj.Value);
            Assert.DoesNotContain("detalle interno", body.Message);

            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle secreto"));
            var excepcion = await CrearController(body: "{}", signature: signature, requestId: "req-1")
                .Recibir(CancellationToken.None, "123", "payment");
            var exObj = Assert.IsType<ObjectResult>(excepcion);
            Assert.Equal(StatusCodes.Status500InternalServerError, exObj.StatusCode);
            Assert.IsType<GenericResponse<object>>(exObj.Value);
        }

        [Fact]
        public async Task Recibir_CancelacionDelCaller_SePropaga()
        {
            var signature = Firmar("123", "req-1");
            var controller = CrearController(body: "{}", signature: signature, requestId: "req-1");
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException());

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                controller.Recibir(cts.Token, "123", "payment"));
        }

        [Fact]
        public async Task Recibir_SinTipoYRespuestaNulaDelServicio_UsaMensajeProcesado()
        {
            var signature = Firmar("123", "req-1");
            var controller = CrearController(body: "{}", signature: signature, requestId: "req-1");
            ProcesarWebhookRequest? capturado = null;
            _service.Setup(s => s.ProcesarWebhookAsync(It.IsAny<ProcesarWebhookRequest>(), It.IsAny<CancellationToken>()))
                .Callback<ProcesarWebhookRequest, CancellationToken>((r, _) => capturado = r)
                .ReturnsAsync(OperationResult<WebhookProcesamientoDto>.SuccessResult(null!));

            var result = await controller.Recibir(CancellationToken.None, "123");

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<WebhookProcesamientoDto>>(ok.Value);
            Assert.Contains("procesado correctamente", body.Message, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(capturado);
            Assert.Equal(string.Empty, capturado!.Tipo);
            Assert.Null(capturado.Accion);
            Assert.Null(capturado.EventId);
        }

        [Fact]
        public async Task Recibir_SinHttpContext_Responde401SinRomper()
        {
            var controller = CrearController(body: "{}", signature: null, requestId: null);
            controller.ControllerContext = new ControllerContext { HttpContext = null! };

            var result = await controller.Recibir(CancellationToken.None, "123", "payment");

            Assert.Equal(StatusCodes.Status401Unauthorized, StatusDe(result));
        }
    }
}
