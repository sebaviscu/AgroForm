using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class AutomationControllerTests
    {
        private const string ApiKey = "clave-de-test";
        private readonly Mock<IDolarApiService> _dolarService = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly AutomationController _controller;

        public AutomationControllerTests()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Automation:ApiKey"] = ApiKey
                })
                .Build();

            _controller = new AutomationController(
                Mock.Of<ILogger<AutomationController>>(),
                configuration,
                _dolarService.Object,
                _monedaService.Object);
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

            Assert.IsType<OkObjectResult>(result);
            _monedaService.Verify(
                s => s.ActualizarMonedasCotizacionAsync(cotizaciones),
                Times.Once);
        }

        [Fact]
        public async Task ConsultarLluvia_SinApiKey_DevuelveUnauthorized()
        {
            var result = await _controller.ConsultarLluvia("incorrecta");

            Assert.IsType<UnauthorizedResult>(result);
        }

        [Fact]
        public async Task ConsultarLluvia_ConApiKeyValida_DevuelveOk()
        {
            var result = await _controller.ConsultarLluvia(ApiKey);

            Assert.IsType<OkObjectResult>(result);
        }
    }
}
