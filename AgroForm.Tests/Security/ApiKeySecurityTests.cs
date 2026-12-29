using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Comparación de Automation:ApiKey en tiempo constante y rechazo
    /// fail-closed de los endpoints de automatización antes de tocar services.
    /// </summary>
    public class ApiKeySecurityTests
    {
        private const string ClaveValida = "clave-segura-de-prueba-0123456789";

        private static AutomationController CrearController(
            string? apiKeyConfig,
            IDolarApiService? dolarService = null,
            IMonedaService? monedaService = null)
        {
            var valores = new Dictionary<string, string?>();
            if (apiKeyConfig != null)
                valores["Automation:ApiKey"] = apiKeyConfig;

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(valores)
                .Build();

            var lluviaService = new Mock<ILluviaAutomaticaService>();
            lluviaService
                .Setup(s => s.ProcesarDiaAsync(It.IsAny<DateTime>(), It.IsAny<int?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(new ResumenLluviaAutomaticaDto()));
            lluviaService
                .Setup(s => s.ProcesarRangoAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(new ResumenLluviaAutomaticaDto()));

            return new AutomationController(
                Mock.Of<ILogger<AutomationController>>(),
                configuration,
                dolarService ?? new Mock<IDolarApiService>(MockBehavior.Strict).Object,
                monedaService ?? new Mock<IMonedaService>(MockBehavior.Strict).Object,
                lluviaService.Object);
        }

        [Fact]
        public void ApiKeyComparer_ConKeyValida_DevuelveTrue()
        {
            Assert.True(ApiKeyComparer.IsMatch(ClaveValida, ClaveValida));
        }

        [Theory]
        [InlineData("clave-invalida")]
        [InlineData("corta")]
        [InlineData("clave-segura-de-prueba-0123456789-extra")]
        [InlineData("Clave-Segura-De-Prueba-0123456789")]
        public void ApiKeyComparer_ConKeyInvalida_DevuelveFalse(string provided)
        {
            Assert.False(ApiKeyComparer.IsMatch(provided, ClaveValida));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ApiKeyComparer_ConKeyRecibidaVacia_DevuelveFalse(string? provided)
        {
            Assert.False(ApiKeyComparer.IsMatch(provided, ClaveValida));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ApiKeyComparer_ConKeyConfiguradaVacia_DevuelveFalse(string? expected)
        {
            Assert.False(ApiKeyComparer.IsMatch(ClaveValida, expected));
        }

        [Fact]
        public async Task ActualizarDolar_ConKeyInvalida_DevuelveUnauthorizedYNoLlamaServicios()
        {
            var dolarService = new Mock<IDolarApiService>(MockBehavior.Strict);
            var monedaService = new Mock<IMonedaService>(MockBehavior.Strict);
            var controller = CrearController(ClaveValida, dolarService.Object, monedaService.Object);

            var result = await controller.ActualizarDolar("clave-invalida");

            Assert.IsType<UnauthorizedResult>(result);
            dolarService.VerifyNoOtherCalls();
            monedaService.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ActualizarDolar_ConKeyVacia_DevuelveUnauthorizedYNoLlamaServicios(string? apiKey)
        {
            var dolarService = new Mock<IDolarApiService>(MockBehavior.Strict);
            var monedaService = new Mock<IMonedaService>(MockBehavior.Strict);
            var controller = CrearController(ClaveValida, dolarService.Object, monedaService.Object);

            var result = await controller.ActualizarDolar(apiKey);

            Assert.IsType<UnauthorizedResult>(result);
            dolarService.VerifyNoOtherCalls();
            monedaService.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ActualizarDolar_ConConfiguracionVacia_RechazaCualquierKey(string? apiKeyConfigurada)
        {
            var dolarService = new Mock<IDolarApiService>(MockBehavior.Strict);
            var monedaService = new Mock<IMonedaService>(MockBehavior.Strict);
            var controller = CrearController(apiKeyConfigurada, dolarService.Object, monedaService.Object);

            var result = await controller.ActualizarDolar(ClaveValida);

            Assert.IsType<UnauthorizedResult>(result);
            dolarService.VerifyNoOtherCalls();
            monedaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ActualizarDolar_ConKeyValida_LlegaAlServicio()
        {
            var cotizaciones = new List<DolarInfo>
            {
                new() { Nombre = "Oficial", Venta = 1500m }
            };

            var dolarService = new Mock<IDolarApiService>(MockBehavior.Strict);
            dolarService
                .Setup(s => s.ObtenerCotizacionesAsync())
                .ReturnsAsync(OperationResult<List<DolarInfo>>.SuccessResult(cotizaciones));

            var monedaService = new Mock<IMonedaService>(MockBehavior.Strict);
            monedaService
                .Setup(s => s.ActualizarMonedasCotizacionAsync(cotizaciones))
                .ReturnsAsync(true);
            monedaService
                .Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Oficial", Codigo = "USD" });

            var controller = CrearController(ClaveValida, dolarService.Object, monedaService.Object);

            var result = await controller.ActualizarDolar(ClaveValida);

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"ok\":true", json);
            Assert.Contains("\"message\":\"Cotizaciones actualizadas\"", json);
            Assert.Contains("\"date\":", json);
            dolarService.Verify(s => s.ObtenerCotizacionesAsync(), Times.Once);
            monedaService.Verify(s => s.ActualizarMonedasCotizacionAsync(cotizaciones), Times.Once);
            monedaService.Verify(s => s.ObtenerTipoCambioActualAsync(), Times.Once);
            dolarService.VerifyNoOtherCalls();
            monedaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ConsultarLluvia_ConKeyInvalida_DevuelveUnauthorized()
        {
            var controller = CrearController(ClaveValida);

            var result = await controller.ConsultarLluvia("incorrecta");

            Assert.IsType<UnauthorizedResult>(result);
        }

        [Fact]
        public async Task ConsultarLluvia_ConKeyValida_DevuelveOk()
        {
            var controller = CrearController(ClaveValida);

            var result = await controller.ConsultarLluvia(ClaveValida);

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"ok\":true", json);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("\"message\":\"Lluvia consultada\"", json);
            Assert.Contains("\"data\":", json);
            Assert.Contains("\"date\":", json);
        }

        [Fact]
        public async Task GenerarResumenSemanal_ConKeyInvalida_DevuelveUnauthorized()
        {
            var controller = CrearController(ClaveValida);

            var result = await controller.GenerarResumenSemanal("otra-clave");

            Assert.IsType<UnauthorizedResult>(result);
        }

        [Fact]
        public async Task GenerarResumenSemanal_ConKeyValida_DevuelveOk()
        {
            var controller = CrearController(ClaveValida);

            var result = await controller.GenerarResumenSemanal(ClaveValida);

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"ok\":true", json);
            Assert.Contains("\"message\":\"Resumen semanal generado\"", json);
            Assert.Contains("\"date\":", json);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ApiKeyComparer_FingerprintDeValorVacio_DevuelveVacio(string? value)
        {
            Assert.Equal(string.Empty, ApiKeyComparer.Fingerprint(value));
        }

        [Fact]
        public void ApiKeyComparer_FingerprintEsDeterministaYNoExponeLaKey()
        {
            var huella1 = ApiKeyComparer.Fingerprint(ClaveValida);
            var huella2 = ApiKeyComparer.Fingerprint(ClaveValida);

            Assert.Equal(huella1, huella2);
            Assert.Equal(64, huella1.Length);
            Assert.Matches("^[0-9A-F]{64}$", huella1);
            Assert.DoesNotContain(ClaveValida, huella1);
            Assert.NotEqual(huella1, ApiKeyComparer.Fingerprint(ClaveValida + "-otra"));
        }
    }
}
