using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class AutomationControllerTests
    {
        private const string ApiKey = "clave-de-test";
        private readonly Mock<IDolarApiService> _dolarService = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<ILluviaAutomaticaService> _lluviaService = new();
        private readonly AutomationController _controller;

        public AutomationControllerTests()
        {
            _controller = CrearController(CrearConfiguracion(ApiKey));
        }

        private AutomationController CrearController(IConfiguration configuration)
        {
            return new AutomationController(
                Mock.Of<ILogger<AutomationController>>(),
                configuration,
                _dolarService.Object,
                _monedaService.Object,
                _lluviaService.Object);
        }

        private static IConfiguration CrearConfiguracion(string? apiKey)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Automation:ApiKey"] = apiKey
                })
                .Build();
        }

        private static ResumenLluviaAutomaticaDto CrearResumen(DateTime fecha)
        {
            return new ResumenLluviaAutomaticaDto
            {
                FechaDesde = fecha.Date,
                FechaHasta = fecha.Date,
                CamposProcesados = 1,
                RegistrosCreados = 1
            };
        }

        private static string Serializar(object? value)
        {
            return JsonSerializer.Serialize(value, new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
        }

        [Fact]
        public async Task ActualizarDolar_SinApiKey_DevuelveUnauthorized()
        {
            var result = await _controller.ActualizarDolar(null);

            Assert.IsType<UnauthorizedResult>(result);
            _dolarService.Verify(s => s.ObtenerCotizacionesAsync(), Times.Never);
        }

        [Fact]
        public async Task ActualizarDolar_ConApiKeyValida_ActualizaCotizaciones()
        {
            var cotizaciones = new List<DolarInfo>
            {
                new() { Nombre = "Oficial", Venta = 1500m }
            };

            _dolarService
                .Setup(s => s.ObtenerCotizacionesAsync())
                .ReturnsAsync(OperationResult<List<DolarInfo>>.SuccessResult(cotizaciones));
            _monedaService
                .Setup(s => s.ActualizarMonedasCotizacionAsync(cotizaciones))
                .ReturnsAsync(true);
            _monedaService
                .Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Oficial", Codigo = "USD" });

            var result = await _controller.ActualizarDolar(ApiKey);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"message\":\"Cotizaciones actualizadas\"", body);
            Assert.Contains("\"date\":", body);
            _dolarService.Verify(s => s.ObtenerCotizacionesAsync(), Times.Once);
            _monedaService.Verify(
                s => s.ActualizarMonedasCotizacionAsync(cotizaciones),
                Times.Once);
            _monedaService.Verify(s => s.ObtenerTipoCambioActualAsync(), Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_SinApiKey_DevuelveUnauthorized()
        {
            var result = await _controller.ConsultarLluvia("incorrecta");

            Assert.IsType<UnauthorizedResult>(result);
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConApiKeyNula_DevuelveUnauthorized()
        {
            var result = await _controller.ConsultarLluvia(null);

            Assert.IsType<UnauthorizedResult>(result);
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConConfiguracionVacia_DevuelveUnauthorizedSinLlamarServicio()
        {
            var controllerVacia = CrearController(CrearConfiguracion(""));
            var controllerEspacios = CrearController(CrearConfiguracion("   "));

            Assert.IsType<UnauthorizedResult>(await controllerVacia.ConsultarLluvia("cualquier-clave"));
            Assert.IsType<UnauthorizedResult>(await controllerEspacios.ConsultarLluvia("cualquier-clave"));
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConApiKeyValida_DevuelveOkYProcesaAyer()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(ayer)));

            var result = await _controller.ConsultarLluvia(ApiKey);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            _lluviaService.Verify(
                s => s.ProcesarDiaAsync(ayer, null, true, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConNotificarFalse_PropagaFalse()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(ayer)));

            var result = await _controller.ConsultarLluvia(ApiKey, notificar: false);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":1", body);
            _lluviaService.Verify(
                s => s.ProcesarDiaAsync(ayer, null, false, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConFecha_ProcesaDiaPuntual()
        {
            var fecha = new DateTime(2026, 12, 15);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(fecha, null, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(fecha)));

            var result = await _controller.ConsultarLluvia(ApiKey, fecha: "2026-12-15");

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":1", body);
            _lluviaService.Verify(
                s => s.ProcesarDiaAsync(fecha, null, true, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConFechaYNotificarFalse_PropagaFalse()
        {
            var fecha = new DateTime(2026, 12, 15);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(fecha, null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(fecha)));

            var result = await _controller.ConsultarLluvia(ApiKey, fecha: "2026-12-15", notificar: false);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":1", body);
            _lluviaService.Verify(
                s => s.ProcesarDiaAsync(fecha, null, false, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConRango_UsaNotificarFalsePorDefecto()
        {
            var desde = new DateTime(2026, 12, 1);
            var hasta = new DateTime(2026, 12, 5);
            _lluviaService
                .Setup(s => s.ProcesarRangoAsync(desde, hasta, null, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(new ResumenLluviaAutomaticaDto
                {
                    FechaDesde = desde,
                    FechaHasta = hasta,
                    RegistrosCreados = 2
                }));

            var result = await _controller.ConsultarLluvia(ApiKey, desde: "2026-12-01", hasta: "2026-12-05");

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":2", body);
            _lluviaService.Verify(
                s => s.ProcesarRangoAsync(desde, hasta, null, false, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConRangoYNotificarTrue_PropagaTrue()
        {
            var desde = new DateTime(2026, 12, 1);
            var hasta = new DateTime(2026, 12, 5);
            _lluviaService
                .Setup(s => s.ProcesarRangoAsync(desde, hasta, null, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(new ResumenLluviaAutomaticaDto
                {
                    FechaDesde = desde,
                    FechaHasta = hasta
                }));

            var result = await _controller.ConsultarLluvia(
                ApiKey,
                desde: "2026-12-01",
                hasta: "2026-12-05",
                notificar: true);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":0", body);
            _lluviaService.Verify(
                s => s.ProcesarRangoAsync(desde, hasta, null, true, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConFechaInvalida_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await _controller.ConsultarLluvia(ApiKey, fecha: "15/12/2026");

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("\"success\":false", Serializar(badRequest.Value));
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConRangoConFechaInvalida_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await _controller.ConsultarLluvia(
                ApiKey,
                desde: "2026-12-01",
                hasta: "fecha-mala");

            Assert.IsType<BadRequestObjectResult>(result);
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConFechaYDesded_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await _controller.ConsultarLluvia(
                ApiKey,
                fecha: "2026-12-15",
                desde: "2026-12-01");

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("No combine fecha con desde/hasta.", Serializar(badRequest.Value));
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_SoloDesdeOSoloHasta_DevuelveBadRequestSinLlamarServicio()
        {
            var soloDesde = await _controller.ConsultarLluvia(ApiKey, desde: "2026-12-01");
            var soloHasta = await _controller.ConsultarLluvia(ApiKey, hasta: "2026-12-05");

            Assert.IsType<BadRequestObjectResult>(soloDesde);
            Assert.IsType<BadRequestObjectResult>(soloHasta);
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_CuandoValidacionFalla_DevuelveBadRequest()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.Failure(
                    "Solo se pueden procesar días cerrados.", "VALIDATION_ERROR"));

            var result = await _controller.ConsultarLluvia(ApiKey);

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var body = Serializar(badRequest.Value);
            Assert.Contains("\"success\":false", body);
            Assert.Contains("Solo se pueden procesar días cerrados.", body);
        }

        [Fact]
        public async Task ConsultarLluvia_CuandoServicioFalla_Devuelve500SinExponerDetalle()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.Failure(
                    "detalle interno sensible", "DATABASE_ERROR"));

            var result = await _controller.ConsultarLluvia(ApiKey);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, error.StatusCode);
            var body = Serializar(error.Value);
            Assert.Contains("\"success\":false", body);
            Assert.Contains("No se pudo procesar la lluvia automática.", body);
            Assert.DoesNotContain("detalle interno sensible", body);
        }

        [Fact]
        public async Task ConsultarLluvia_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, true, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom interno"));

            var result = await _controller.ConsultarLluvia(ApiKey);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, error.StatusCode);
            var body = Serializar(error.Value);
            Assert.Contains("\"ok\":false", body);
            Assert.Contains("\"success\":false", body);
            Assert.Contains("Error interno al procesar la solicitud.", body);
            Assert.DoesNotContain("boom interno", body);
        }

        [Fact]
        public async Task ConsultarLluvia_ConIdLicencia_PropagaIdLicencia()
        {
            var fecha = new DateTime(2026, 12, 15);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(fecha, 7, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(fecha)));

            var result = await _controller.ConsultarLluvia(ApiKey, fecha: "2026-12-15", idLicencia: 7);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":1", body);
            _lluviaService.Verify(
                s => s.ProcesarDiaAsync(fecha, 7, true, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConRangoYIdLicencia_PropagaIdLicencia()
        {
            var desde = new DateTime(2026, 12, 1);
            var hasta = new DateTime(2026, 12, 5);
            _lluviaService
                .Setup(s => s.ProcesarRangoAsync(desde, hasta, 7, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(new ResumenLluviaAutomaticaDto
                {
                    FechaDesde = desde,
                    FechaHasta = hasta
                }));

            var result = await _controller.ConsultarLluvia(
                ApiKey,
                desde: "2026-12-01",
                hasta: "2026-12-05",
                idLicencia: 7);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":0", body);
            _lluviaService.Verify(
                s => s.ProcesarRangoAsync(desde, hasta, 7, false, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_ConRangoConDesdeInvalido_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await _controller.ConsultarLluvia(
                ApiKey,
                desde: "fecha-mala",
                hasta: "2026-12-05");

            Assert.IsType<BadRequestObjectResult>(result);
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConDesdeValidoYHastaInvalido_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await _controller.ConsultarLluvia(
                ApiKey,
                desde: "2026-12-01",
                hasta: "2026-12-99");

            Assert.IsType<BadRequestObjectResult>(result);
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConFechaYHasta_DevuelveBadRequestSinLlamarServicio()
        {
            var result = await _controller.ConsultarLluvia(
                ApiKey,
                fecha: "2026-12-15",
                hasta: "2026-12-20");

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("No combine fecha con desde/hasta.", Serializar(badRequest.Value));
            _lluviaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_CuandoServicioLanzaAccessViolation_ReLanzaExcepcion()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, true, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => _controller.ConsultarLluvia(ApiKey));
        }

        [Fact]
        public async Task ConsultarLluvia_SinHttpContext_UsaCancellationTokenNone()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, true, CancellationToken.None))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(ayer)));

            var result = await _controller.ConsultarLluvia(ApiKey);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":1", body);
            _lluviaService.Verify(
                s => s.ProcesarDiaAsync(ayer, null, true, CancellationToken.None),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_RegistraAuditoriaConIdLicenciaSinApiKeyNiPayload()
        {
            var fecha = new DateTime(2026, 12, 15);
            var logger = new LoggerLista<AutomationController>();
            var controller = new AutomationController(
                logger,
                CrearConfiguracion(ApiKey),
                _dolarService.Object,
                _monedaService.Object,
                _lluviaService.Object);
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(fecha, 7, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(fecha)));

            var result = await controller.ConsultarLluvia(ApiKey, fecha: "2026-12-15", idLicencia: 7);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":1", body);
            var auditoria = Assert.Single(logger.Entradas, e => e.Nivel == LogLevel.Information);
            Assert.Contains("lluvia/consultar", auditoria.Mensaje, StringComparison.Ordinal);
            Assert.Contains("idLicencia", auditoria.Mensaje, StringComparison.Ordinal);
            Assert.Contains("7", auditoria.Mensaje, StringComparison.Ordinal);
            Assert.All(logger.Entradas, entrada =>
            {
                Assert.DoesNotContain(ApiKey, entrada.Mensaje, StringComparison.Ordinal);
                Assert.DoesNotContain("2026-12-15", entrada.Mensaje, StringComparison.Ordinal);
            });
        }

        private sealed class LoggerLista<T> : ILogger<T>
        {
            public List<(LogLevel Nivel, string Mensaje)> Entradas { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
                => Entradas.Add((logLevel, formatter(state, exception)));
        }

        [Fact]
        public async Task ConsultarLluvia_ConRequestAborted_PropagaElTokenDelRequest()
        {
            var ayer = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            using var cts = new CancellationTokenSource();
            var httpContext = new DefaultHttpContext { RequestAborted = cts.Token };
            var controller = CrearController(CrearConfiguracion(ApiKey));
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            };

            CancellationToken tokenRecibido = default;
            _lluviaService
                .Setup(s => s.ProcesarDiaAsync(ayer, null, true, It.IsAny<CancellationToken>()))
                .Callback<DateTime, int?, bool, CancellationToken>((_, _, _, ct) => tokenRecibido = ct)
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(CrearResumen(ayer)));

            var result = await controller.ConsultarLluvia(ApiKey);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Serializar(ok.Value);
            Assert.Contains("\"ok\":true", body);
            Assert.Contains("\"success\":true", body);
            Assert.Contains("\"message\":\"Lluvia consultada\"", body);
            Assert.Contains("\"data\":", body);
            Assert.Contains("\"RegistrosCreados\":1", body);
            Assert.Equal(cts.Token, tokenRecibido);
            Assert.Equal(httpContext.RequestAborted, tokenRecibido);
        }
    }
}
