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
            _service
                .Setup(s => s.GetByIdAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña 2",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Planificada
                }));
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .ReturnsAsync((int id, Campania campania, IReadOnlyCollection<Lote>? lotes) =>
                    OperationResult<Campania>.SuccessResult(campania));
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

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Campaña iniciada correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(2, response.Object!.Id);
            Assert.Equal("Campaña 2", response.Object.Nombre);
            Assert.Equal(EstadosCamapaña.EnCurso, response.Object.EstadosCampania);
            _userContext.Verify(u => u.SetCampaniaActiva(2), Times.Once);
            _service.Verify(s => s.IniciarCampania(2), Times.Once);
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

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Campaña finalizada correctamente", response.Message);
            _userContext.Verify(u => u.SetCampaniaActiva(null), Times.Once);
            _service.Verify(s => s.FinalizarCampaña(2), Times.Once);
            _cierreService.Verify(s => s.GenerarReporteCierreAsync(2), Times.Once);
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

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<bool>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Cambio de campaña", response.Message);
            _userContext.Verify(u => u.SetCampaniaActiva(2), Times.Once);
            _service.Verify(s => s.GetByIdAsync(2), Times.Once);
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
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .ReturnsAsync(OperationResult<Campania>.Failure(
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
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
            _loteService.Verify(s => s.CreateRangeForCampaniaAsync(It.IsAny<List<Lote>>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task Update_CuandoLoteServiceRechazaLosLotes_DebeRetornarBadRequest()
        {
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .ReturnsAsync(OperationResult<Campania>.Failure(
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
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .ReturnsAsync(OperationResult<Campania>.Failure(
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
            _loteService.Verify(s => s.CreateRangeForCampaniaAsync(It.IsAny<List<Lote>>(), It.IsAny<int>()), Times.Never);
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
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Never);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
        }

        [Fact]
        public async Task Update_CuandoServiceFalla_DebeRetornarBadRequest()
        {
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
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
            IReadOnlyCollection<Lote>? lotesCapturados = null;
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((_, _, lotes) => lotesCapturados = lotes)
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

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(2, response.Object!.Id);
            Assert.Equal("Campaña 2", response.Object.Nombre);
            Assert.NotNull(lotesCapturados);
            Assert.Empty(lotesCapturados!);
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
            _planLicenciaService.Verify(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()), Times.Never);
            _loteService.Verify(s => s.CreateRangeForCampaniaAsync(It.IsAny<List<Lote>>(), It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task Update_CampaniaEnCurso_ConservaEstadoYFechaFinAunqueElPayloadLosCambie()
        {
            var fechaFinOriginal = new DateTime(2026, 1, 15, 10, 0, 0);
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña en curso",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaFin = fechaFinOriginal
                }));
            Campania? capturada = null;
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((id, c, lotes) => capturada = c)
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña en curso",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaFin = fechaFinOriginal
                }));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña en curso editada",
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaFin = new DateTime(2020, 1, 1),
                Lotes = null!
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(2, response.Object!.Id);
            Assert.Equal("Campaña en curso", response.Object.Nombre);
            Assert.Equal(EstadosCamapaña.EnCurso, response.Object.EstadosCampania);
            Assert.Equal(fechaFinOriginal, response.Object.FechaFin);
            Assert.NotNull(capturada);
            Assert.Equal(EstadosCamapaña.EnCurso, capturada!.EstadosCampania);
            Assert.Equal(fechaFinOriginal, capturada.FechaFin);
            Assert.Equal("Campaña en curso editada", capturada.Nombre);
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
        }

        [Fact]
        public async Task Update_CampaniaFinalizada_NoLaDesfinaliza()
        {
            var fechaFinOriginal = new DateTime(2026, 2, 20, 12, 0, 0);
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña finalizada",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Finalizada,
                    FechaFin = fechaFinOriginal
                }));
            Campania? capturada = null;
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((id, c, lotes) => capturada = c)
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña finalizada",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Finalizada,
                    FechaFin = fechaFinOriginal
                }));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña finalizada editada",
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaFin = null,
                Lotes = null!
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(2, response.Object!.Id);
            Assert.Equal(EstadosCamapaña.Finalizada, response.Object.EstadosCampania);
            Assert.Equal(fechaFinOriginal, response.Object.FechaFin);
            Assert.NotNull(capturada);
            Assert.Equal(EstadosCamapaña.Finalizada, capturada!.EstadosCampania);
            Assert.Equal(fechaFinOriginal, capturada.FechaFin);
            Assert.Equal("Campaña finalizada editada", capturada.Nombre);
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
        }

        [Fact]
        public async Task Update_ConEstadoDistintoEnPayload_EsIgnorado()
        {
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña en curso",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso,
                    FechaFin = null
                }));
            Campania? capturada = null;
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((id, c, lotes) => capturada = c)
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 2,
                    Nombre = "Campaña en curso editada",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso
                }));

            await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña en curso editada",
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaFin = new DateTime(2026, 12, 31),
                Lotes = null!
            });

            Assert.NotNull(capturada);
            Assert.Equal(EstadosCamapaña.EnCurso, capturada!.EstadosCampania);
            Assert.Null(capturada.FechaFin);
        }

        [Fact]
        public async Task Update_CuandoGetByIdFalla_DevuelveBadRequestSinActualizar()
        {
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.Failure("No se encontró la campaña", "NOT_FOUND"));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña inexistente"
            });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró la campaña", response.Message);
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Never);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
        }

        [Fact]
        public async Task Update_CuandoGetByIdDevuelveDataNula_DevuelveBadRequestSinActualizar()
        {
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(null!));

            var result = await _controller.Update(new CampaniaVM
            {
                Id = 2,
                Nombre = "Campaña inexistente"
            });

            Assert.IsType<BadRequestObjectResult>(result);
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Never);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
        }

        [Fact]
        public async Task Update_ConLotes_DelegaLotesAlServicioConLaCampaniaEditada()
        {
            List<Lote>? lotesCapturados = null;
            var campaniaDestino = 0;
            _service
                .Setup(s => s.ActualizarConLotesAsync(
                    It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()))
                .Callback<int, Campania, IReadOnlyCollection<Lote>?>((id, campania, lotes) =>
                {
                    campaniaDestino = id;
                    lotesCapturados = lotes?.ToList();
                })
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
                Lotes = new List<LoteVM>
                {
                    new() { Nombre = "Lote 1", IdCampo = 1 }
                }
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampaniaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(2, response.Object!.Id);
            Assert.Equal("Campaña 2", response.Object.Nombre);
            Assert.NotNull(lotesCapturados);
            Assert.Single(lotesCapturados!);
            Assert.Equal(2, campaniaDestino);
            Assert.Equal(1, lotesCapturados![0].IdCampo);
            Assert.Equal(2, lotesCapturados[0].IdCampania);
            Assert.Equal("Lote 1", lotesCapturados[0].Nombre);
            _service.Verify(s => s.ActualizarConLotesAsync(
                It.IsAny<int>(), It.IsAny<Campania>(), It.IsAny<IReadOnlyCollection<Lote>?>()), Times.Once);
            _service.Verify(s => s.UpdateAsync(It.IsAny<Campania>()), Times.Never);
            _loteService.Verify(s => s.CreateRangeForCampaniaAsync(It.IsAny<List<Lote>>(), It.IsAny<int>()), Times.Never);
        }
    }
}
