using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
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
    public class GastoControllerTests
    {
        private readonly Mock<IGastoService> _service = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly GastoController _controller;

        public GastoControllerTests()
        {
            MapsterConfig.Configure();
            _controller = new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                _service.Object,
                _monedaService.Object,
                _actividadService.Object);

            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Admin"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1")
            }, "AgroFormAuth"));

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(GastoController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task Create_EnDolares_DebeCalcularCostosYAsignarCampania()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.SuccessResult(new Gasto
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdCampania = 1
                }));

            var result = await _controller.Create(new GastoVM
            {
                TipoGasto = TipoGastoEnum.Combustible,
                Observacion = "Nafta",
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Costo = 10m,
                EsDolar = true
            });

            Assert.IsType<OkObjectResult>(result);
            _service.Verify(s => s.CreateAsync(It.Is<Gasto>(g =>
                g.CostoARS == 10000m &&
                g.CostoUSD == 10m &&
                g.IdMoneda == (int)Monedas.DolarOficial &&
                g.IdCampania == 1)), Times.Once);
        }

        [Fact]
        public async Task GetGatosIndex_DebeUnirLaboresYGastos()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, null, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>
                {
                    new()
                    {
                        Id = 1,
                        TipoActividad = "Siembra",
                        Fecha = TimeHelper.GetArgentinaTime(),
                        Costo = 100m,
                        CostoARS = 100m
                    }
                }));
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<Gasto>>.SuccessResult(new List<Gasto>
                {
                    new()
                    {
                        Id = 2,
                        TipoGasto = TipoGastoEnum.Otros,
                        Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                        Costo = 50m,
                        CostoARS = 50m,
                        IdLicencia = 1,
                        IdCampania = 1
                    }
                }));

            var result = await _controller.GetGatosIndex();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.ListObject!.Count);
        }
    }
}
