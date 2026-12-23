using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class ReporteControllerTests
    {
        private readonly Mock<ICierreCampaniaService> _cierreService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<IReportService> _reportService = new();
        private readonly ReporteController _controller;

        public ReporteControllerTests()
        {
            _controller = new ReporteController(
                Mock.Of<ILogger<ReporteController>>(),
                _cierreService.Object,
                _campoService.Object,
                _reportService.Object,
                Mock.Of<ICampaniaService>(),
                Mock.Of<ICultivoService>(),
                Mock.Of<ILoteService>(),
                Mock.Of<ICatalogoService>());
        }

        [Fact]
        public async Task GetReporteCampoIntegral_CuandoServicioConfirma_DebeRetornarOk()
        {
            _reportService.Setup(s => s.GetReporteCampoIntegralAsync(1, 1))
                .ReturnsAsync(OperationResult<ReporteCampoIntegralDto>.SuccessResult(new ReporteCampoIntegralDto()));

            var result = await _controller.GetReporteCampoIntegral(new ReporteCampoRequest
            {
                IdCampo = 1,
                IdCampania = 1
            });

            Assert.IsType<OkObjectResult>(result);
        }

        [Fact]
        public async Task GetReporteCampoIntegral_CuandoServicioFalla_DebeRetornarBadRequest()
        {
            _reportService.Setup(s => s.GetReporteCampoIntegralAsync(1, null))
                .ReturnsAsync(OperationResult<ReporteCampoIntegralDto>.Failure("No existe", "NOT_FOUND"));

            var result = await _controller.GetReporteCampoIntegral(new ReporteCampoRequest { IdCampo = 1 });

            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task CierreCampania_CuandoReporteYPdfExisten_DebeRetornarOk()
        {
            _cierreService.Setup(s => s.GetByIdCampania(1))
                .ReturnsAsync(OperationResult<ReporteCierreCampania>.SuccessResult(new ReporteCierreCampania
                {
                    Id = 1,
                    IdCampania = 1,
                    IdLicencia = 1
                }));
            _cierreService.Setup(s => s.GenerarPdfReporteAsync(It.IsAny<ReporteCierreCampania>()))
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1, 2, 3 }));

            var result = await _controller.CierreCampania(1);

            Assert.IsType<OkObjectResult>(result);
        }

        [Fact]
        public async Task CierreCampania_CuandoNoHayReporte_DebeRetornarBadRequest()
        {
            _cierreService.Setup(s => s.GetByIdCampania(1))
                .ReturnsAsync(OperationResult<ReporteCierreCampania>.Failure("No existe", "NOT_FOUND"));

            var result = await _controller.CierreCampania(1);

            Assert.IsType<BadRequestObjectResult>(result);
            _cierreService.Verify(s => s.GenerarPdfReporteAsync(It.IsAny<ReporteCierreCampania>()), Times.Never);
        }

        [Fact]
        public async Task CierreCampania_CuandoPlanGratuitoExcedeLimitePdf_DebeRetornarBadRequestConMensaje()
        {
            _cierreService.Setup(s => s.GetByIdCampania(1))
                .ReturnsAsync(OperationResult<ReporteCierreCampania>.SuccessResult(new ReporteCierreCampania
                {
                    Id = 1,
                    IdCampania = 1,
                    IdLicencia = 1
                }));
            _cierreService.Setup(s => s.GenerarPdfReporteAsync(It.IsAny<ReporteCierreCampania>()))
                .ReturnsAsync(OperationResult<byte[]>.Failure(
                    "El Plan Gratuito permite un PDF de cierre por campaña. Actualizá tu plan para generar más.",
                    "PLAN_LIMIT"));

            var result = await _controller.CierreCampania(1);

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<byte[]>>(badRequest.Value);
            Assert.False(response.Success);
            Assert.Contains("PDF de cierre", response.Message);
        }

        [Fact]
        public async Task CierreCampania_CuandoCampaniaEsDeOtraLicencia_DebeRetornarBadRequest()
        {
            _cierreService.Setup(s => s.GetByIdCampania(2))
                .ReturnsAsync(OperationResult<ReporteCierreCampania>.Failure(
                    "La campaña no existe o no pertenece a su licencia.", "NOT_FOUND"));

            var result = await _controller.CierreCampania(2);

            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<byte[]>>(badRequest.Value);
            Assert.False(response.Success);
            Assert.Contains("licencia", response.Message, StringComparison.OrdinalIgnoreCase);
            _cierreService.Verify(s => s.GenerarPdfReporteAsync(It.IsAny<ReporteCierreCampania>()), Times.Never);
        }
    }
}
