using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class LicenciaControllerTests
    {
        private readonly Mock<ILicenciaService> _service = new();
        private readonly LicenciaController _controller;

        public LicenciaControllerTests()
        {
            _controller = new LicenciaController(
                Mock.Of<ILogger<LicenciaController>>(),
                _service.Object);

            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Super"),
                new Claim(ClaimTypes.Role, ((int)Roles.SuperAdmin).ToString()),
                new Claim("Licencia", "1")
            }, "AgroFormAuth"));

            _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        }

        [Fact]
        public async Task CreatePagoLicencia_ConDatosValidos_DebeLlamarAlServicio()
        {
            _service.Setup(s => s.CreatePagarLicencia(It.IsAny<PagoLicencia>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.CreatePagoLicencia(new PagoLicenciaVM
            {
                IdLicencia = 1,
                TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                Precio = 1500m,
                Fecha = TimeHelper.GetArgentinaTime()
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Pago agregado correctamente", response.Message);
            _service.Verify(s => s.CreatePagarLicencia(
                It.Is<PagoLicencia>(p => p.Precio == 1500m && p.IdLicencia == 1)),
                Times.Once);
        }

        [Fact]
        public async Task CreatePagoLicencia_CuandoServicioFalla_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.CreatePagarLicencia(It.IsAny<PagoLicencia>()))
                .ReturnsAsync(OperationResult.Failure("Error de pago", "DATABASE_ERROR"));

            var result = await _controller.CreatePagoLicencia(new PagoLicenciaVM
            {
                IdLicencia = 1,
                Precio = 1500m,
                Fecha = TimeHelper.GetArgentinaTime()
            });

            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task DeletePagoLicencia_CuandoExiste_DebeRetornarOk()
        {
            _service.Setup(s => s.DeletePagoLicencia(7))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.DeletePagoLicencia(7);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Pago eliminado correctamente", response.Message);
            _service.Verify(s => s.DeletePagoLicencia(7), Times.Once);
        }

        [Fact]
        public async Task DeletePagoLicencia_CuandoNoExiste_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.DeletePagoLicencia(7))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));

            var result = await _controller.DeletePagoLicencia(7);

            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task GetMyLicencia_ConClaimDeLicencia_DebeRetornarLaLicencia()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia
                {
                    Id = 1,
                    RazonSocial = "Empresa Test",
                    Activo = true
                }));

            var result = await _controller.GetMyLicencia();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LicenciaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Object);
            Assert.Equal("Empresa Test", response.Object!.RazonSocial);
        }
    }
}
