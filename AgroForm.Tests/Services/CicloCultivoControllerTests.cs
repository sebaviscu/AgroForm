using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.CicloCultivo;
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
    public class CicloCultivoControllerTests
    {
        private readonly Mock<ICicloCultivoService> _service = new();
        private readonly CicloCultivoController _controller;

        public CicloCultivoControllerTests()
        {
            _controller = new CicloCultivoController(
                _service.Object,
                Mock.Of<ICultivoService>(),
                Mock.Of<ILoteService>(),
                Mock.Of<ILogger<CicloCultivoController>>());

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
                    ControllerName = nameof(CicloCultivoController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task GetAll_DebeRetornarLosCiclosDeLaCampania()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.SuccessResult(new List<CicloCultivo>
                {
                    new() { Id = 1, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1 }
                }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<AgroForm.Web.Utilities.GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            var ciclo = Assert.Single(response.ListObject!);
            Assert.Equal(1, ciclo.Id);
            Assert.Equal(1, ciclo.IdLote);
        }

        [Fact]
        public async Task GetByLote_ConIdInvalido_DevuelveBadRequest()
        {
            var result = await _controller.GetByLote(0);

            Assert.IsType<BadRequestObjectResult>(result);
            _service.Verify(s => s.ObtenerCiclosPorLoteAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetByLote_ConIdValido_DevuelveLosCiclos()
        {
            _service.Setup(s => s.ObtenerCiclosPorLoteAsync(1))
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.SuccessResult(new List<CicloCultivo>
                {
                    new() { Id = 1, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1 }
                }));

            var result = await _controller.GetByLote(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<AgroForm.Web.Utilities.GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            var ciclo = Assert.Single(response.ListObject!);
            Assert.Equal(1, ciclo.IdLote);
            _service.Verify(s => s.ObtenerCiclosPorLoteAsync(1), Times.Once);
        }

        [Fact]
        public async Task Crear_CuandoServicioConfirma_DebeRetornarOk()
        {
            _service.Setup(s => s.CrearCicloAsync(1, 1, EpocaSiembra.primera))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo
                {
                    Id = 5,
                    IdLote = 1,
                    IdCultivo = 1,
                    IdLicencia = 1,
                    IdCampania = 1
                }));

            var result = await _controller.Crear(new CrearCicloVM
            {
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<AgroForm.Web.Utilities.GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal(1, response.Object.IdLote);
            _service.Verify(s => s.CrearCicloAsync(1, 1, EpocaSiembra.primera), Times.Once);
        }

        [Fact]
        public async Task Crear_CuandoServicioFalla_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.CrearCicloAsync(1, 1, EpocaSiembra.primera))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("Ya existe un ciclo activo", "VALIDATION_ERROR"));

            var result = await _controller.Crear(new CrearCicloVM
            {
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera
            });

            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task Cerrar_CuandoServicioConfirma_DebeRetornarOk()
        {
            _service.Setup(s => s.CerrarCicloAsync(5))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo { Id = 5 }));

            var result = await _controller.Cerrar(new CerrarCicloVM { IdCicloCultivo = 5 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<AgroForm.Web.Utilities.GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Ciclo cerrado correctamente", response.Message);
        }
    }
}
