using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class MonedaControllerTests
    {
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<IDolarApiService> _dolarService = new();
        private readonly MonedaController _controller;

        public MonedaControllerTests()
        {
            _controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                _monedaService.Object,
                _dolarService.Object);

            // ActualizarCotizacion es una escritura sobre la moneda global y
            // exige SuperAdmin; [Authorize] rechaza anónimos en el pipeline.
            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "tester"),
                new Claim(ClaimTypes.Role, ((int)Roles.SuperAdmin).ToString()),
                new Claim("Licencia", "1")
            }, "AgroFormAuth"));

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(MonedaController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task ActualizarCotizacion_CuandoApiResponde_DebeActualizarYRetornarOk()
        {
            var cotizaciones = new List<DolarInfo>
            {
                new() { Nombre = "Oficial", Venta = 1500m }
            };
            _dolarService.Setup(s => s.ObtenerCotizacionesAsync())
                .ReturnsAsync(OperationResult<List<DolarInfo>>.SuccessResult(cotizaciones));
            _monedaService.Setup(s => s.ActualizarMonedasCotizacionAsync(cotizaciones))
                .ReturnsAsync(true);
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Oficial", Codigo = "USD" });

            var result = await _controller.ActualizarCotizacion();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AgroForm.Web.Models.MonedaVM>>(ok.Value);
            Assert.True(response.Success);
            _monedaService.Verify(s => s.ActualizarMonedasCotizacionAsync(cotizaciones), Times.Once);
        }

        [Fact]
        public async Task ActualizarCotizacion_CuandoApiFalla_DebeRetornarNotFound()
        {
            _dolarService.Setup(s => s.ObtenerCotizacionesAsync())
                .ReturnsAsync(OperationResult<List<DolarInfo>>.Failure("API caída", "HTTP_CLIENT_FAILED"));

            var result = await _controller.ActualizarCotizacion();

            Assert.IsType<NotFoundObjectResult>(result);
            _monedaService.Verify(s => s.ActualizarMonedasCotizacionAsync(It.IsAny<List<DolarInfo>>()), Times.Never);
        }
    }
}
