using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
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
    public class CampaniaControllerTests
    {
        private readonly Mock<ICampaniaService> _service = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<ICierreCampaniaService> _cierreService = new();
        private readonly Mock<IUserContext> _userContext = new();
        private readonly Mock<IPlanLicenciaService> _planLicenciaService = new();
        private readonly CampaniaController _controller;

        public CampaniaControllerTests()
        {
            _planLicenciaService
                .Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            _planLicenciaService
                .Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            _controller = new CampaniaController(
                Mock.Of<ILogger<CampaniaController>>(),
                _service.Object,
                _loteService.Object,
                _cierreService.Object,
                _userContext.Object,
                _planLicenciaService.Object);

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

        [Fact]
        public async Task Update_CuandoLotesExcedenPlanGratuito_DebeRetornarBadRequestSinActualizarCampania()
        {
            _planLicenciaService
                .Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.Failure(
                    "El Plan Gratuito permite hasta 10 lotes. Actualizá tu plan para agregar más.",
                    "PLAN_LIMIT"));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña 2",
                Lotes = new List<LoteVM>
                {
                    new() { Nombre = "Lote 1", IdCampo = 1 }
                }
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(badRequest.Value);
            Assert.False(response.Success);
            Assert.Contains("10 lotes", response.Message);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
            _loteService.Verify(s => s.CreateRangeAsync(It.IsAny<List<Lote>>()), Times.Never);
        }

        [Fact]
        public async Task Update_CuandoLoteServiceRechazaLosLotes_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Campania>()))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña 2",
                    IdLicencia = 1
                }));
            _loteService.Setup(s => s.CreateRangeAsync(It.IsAny<List<Lote>>()))
                .ReturnsAsync(OperationResult<List<Lote>>.Failure(
                    "El campo no existe o no pertenece a su licencia.",
                    "VALIDATION_ERROR"));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña 2",
                Lotes = new List<LoteVM>
                {
                    new() { Nombre = "Lote 1", IdCampo = 1 }
                }
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(badRequest.Value);
            Assert.False(response.Success);
            Assert.Contains("campo", response.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Update_CuandoLotesTienenCampoAjeno_DebeRetornarBadRequestSinActualizarCampania()
        {
            _planLicenciaService
                .Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.Failure(
                    "El campo del lote no existe o no pertenece a su licencia.", "VALIDATION_ERROR"));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña 2",
                Lotes = new List<LoteVM>
                {
                    new() { Nombre = "Lote 1", IdCampo = 999 }
                }
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(badRequest.Value);
            Assert.False(response.Success);
            Assert.Contains("campo", response.Message, StringComparison.OrdinalIgnoreCase);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
            _loteService.Verify(s => s.CreateRangeAsync(It.IsAny<List<Lote>>()), Times.Never);
        }

        [Fact]
        public async Task Update_ConLoteNulo_DebeRetornarBadRequest()
        {
            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña 2",
                Lotes = new List<LoteVM> { null! }
            });

            Assert.IsType<BadRequestObjectResult>(result);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
        }

        [Fact]
        public async Task Update_CuandoServiceFalla_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Campania>()))
                .ReturnsAsync(OperationResult<Campania>.Failure("No se encontró la campaña", "NOT_FOUND"));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña 2"
            });

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(badRequest.Value);
            Assert.False(response.Success);
            Assert.Contains("campaña", response.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Update_SinLotes_Null_ActualizaCampania()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Campania>()))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña 2",
                    IdLicencia = 1
                }));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña 2",
                Lotes = null!
            });

            Assert.IsType<OkObjectResult>(result);
            _planLicenciaService.Verify(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()), Times.Never);
            _loteService.Verify(s => s.CreateRangeAsync(It.IsAny<List<Lote>>()), Times.Never);
        }
    }
}
