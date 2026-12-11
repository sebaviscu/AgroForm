using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models.IndexVM;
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
    public class ActividadControllerTests
    {
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ICicloCultivoService> _cicloService = new();
        private readonly ActividadController _controller;

        public ActividadControllerTests()
        {
            _controller = new ActividadController(
                Mock.Of<ILogger<ActividadController>>(),
                _actividadService.Object,
                _campoService.Object,
                _monedaService.Object,
                _campaniaService.Object,
                _cicloService.Object,
                Mock.Of<IUnidadMedidaService>());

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
                    ControllerName = nameof(ActividadController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task Index_DebeCargarCamposYLabores()
        {
            var campo = new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                Lotes = new List<Lote>
                {
                    new() { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdLicencia = 1, IdCampania = 1 }
                }
            };
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { campo }));
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>()));

            var result = await _controller.Index();

            Assert.IsType<ViewResult>(result);
            _actividadService.Verify(s => s.GetLaboresByAsync(1, null, It.IsAny<List<int>>()), Times.Once);
        }

        [Fact]
        public async Task GetRecent_DebeRetornarLasLaboresDeLaCampania()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>
                {
                    new() { Id = 1, TipoActividad = "Siembra" }
                }));

            var result = await _controller.GetRecent();

            Assert.IsType<OkObjectResult>(result);
        }

        [Fact]
        public async Task GetBy_DebeRetornarLaLaborSolicitada()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, TipoActividadEnum.Siembra))
                .ReturnsAsync(new { Id = 1, TipoActividad = "Siembra" });

            var result = await _controller.GetBy(1, (int)TipoActividadEnum.Siembra);

            Assert.IsType<OkObjectResult>(result);
        }

        [Fact]
        public async Task CrearLabor_CuandoSiembraEsValida_DebeGuardarLaActividad()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo
                {
                    Id = 10,
                    IdLote = 1,
                    IdCultivo = 1,
                    IdLicencia = 1,
                    IdCampania = 1
                }));
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.Failure("Sin campaña"));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var result = await _controller.CrearLabor(new ActividadRapidaVM
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                LotesIds = new List<int> { 1 },
                TipoIdActividad = (int)TipoActividadEnum.Siembra,
                DatosEspecificos = new DatosEspecificosVM
                {
                    IdCultivo = 1,
                    Costo = 100m
                }
            });

            Assert.IsType<OkObjectResult>(result);
            _actividadService.Verify(s => s.SaveActividadAsync(
                It.Is<List<ILabor>>(l => l.Count == 1 && l[0] is Siembra)),
                Times.Once);
        }
    }
}
