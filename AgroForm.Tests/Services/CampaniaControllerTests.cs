using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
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
    public class CampaniaControllerTests
    {
        private readonly Mock<ICampaniaService> _service = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<ICierreCampaniaService> _cierreService = new();
        private readonly Mock<IUserContext> _userContext = new();
        private readonly CampaniaController _controller;

        public CampaniaControllerTests()
        {
            _controller = new CampaniaController(
                Mock.Of<ILogger<CampaniaController>>(),
                _service.Object,
                _loteService.Object,
                _cierreService.Object,
                _userContext.Object);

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
                    ControllerName = nameof(CampaniaController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task Iniciar_CuandoServicioConfirma_DebeActivarLaCampania()
        {
            _service.Setup(s => s.IniciarCampania(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña 2",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso
                }));

            var result = await _controller.Iniciar(2);

            Assert.IsType<OkObjectResult>(result);
            _userContext.Verify(u => u.SetCampaniaActiva(2), Times.Once);
        }

        [Fact]
        public async Task Iniciar_CuandoServicioFalla_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.IniciarCampania(2))
                .ReturnsAsync(OperationResult<Campania>.Failure("No se puede iniciar", "VALIDATION_ERROR"));

            var result = await _controller.Iniciar(2);

            Assert.IsType<BadRequestObjectResult>(result);
            _userContext.Verify(u => u.SetCampaniaActiva(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task Finalizar_CuandoTodoSaleBien_DebeLimpiarLaCampaniaActiva()
        {
            _service.Setup(s => s.FinalizarCampaña(2))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            _cierreService.Setup(s => s.GenerarReporteCierreAsync(2))
                .ReturnsAsync(OperationResult<ReporteCierreCampania>.SuccessResult(new ReporteCierreCampania
                {
                    Id = 1,
                    IdCampania = 2,
                    IdLicencia = 1
                }));

            var result = await _controller.Finalizar(2);

            Assert.IsType<OkObjectResult>(result);
            _userContext.Verify(u => u.SetCampaniaActiva(null), Times.Once);
        }

        [Fact]
        public async Task Finalizar_CuandoFallaLaFinalizacion_NoGeneraReporte()
        {
            _service.Setup(s => s.FinalizarCampaña(2))
                .ReturnsAsync(OperationResult<bool>.Failure("No se puede finalizar", "VALIDATION_ERROR"));

            var result = await _controller.Finalizar(2);

            Assert.IsType<BadRequestObjectResult>(result);
            _cierreService.Verify(s => s.GenerarReporteCierreAsync(It.IsAny<int>()), Times.Never);
            _userContext.Verify(u => u.SetCampaniaActiva(It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task SetCurrent_CuandoLaCampaniaExiste_DebeCambiarla()
        {
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña 2",
                    IdLicencia = 1
                }));

            var result = await _controller.SetCurrent(2);

            Assert.IsType<OkObjectResult>(result);
            _userContext.Verify(u => u.SetCampaniaActiva(2), Times.Once);
        }

        [Fact]
        public async Task SetCurrent_CuandoLaCampaniaNoExiste_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.Failure("No existe", "NOT_FOUND"));

            var result = await _controller.SetCurrent(2);

            Assert.IsType<BadRequestObjectResult>(result);
            _userContext.Verify(u => u.SetCampaniaActiva(It.IsAny<int?>()), Times.Never);
        }
    }
}
