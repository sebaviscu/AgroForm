using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models.IndexVM;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class HomeControllerTests
    {
        [Fact]
        public async Task Index_DebeCargarElDashboardConDatosVacios()
        {
            var moneda = new Moneda
            {
                Id = 2,
                Nombre = "Dólar Oficial",
                Codigo = "USD",
                TipoCambioReferencia = 1000m,
                ModificationDate = TimeHelper.GetArgentinaTime()
            };

            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(s => s.ObtenerTipoCambioActualAsync()).ReturnsAsync(moneda);
            monedaService.Setup(s => s.ObtenerMonedaConfiguradaUsuarioAsync()).ReturnsAsync(moneda);

            var actividadService = new Mock<IActividadService>();
            actividadService.Setup(s => s.GetSiembrasAsync())
                .ReturnsAsync(OperationResult<List<AgroForm.Model.Actividades.Siembra>>.SuccessResult(new()));
            actividadService.Setup(s => s.GetAcopiosAsync())
                .ReturnsAsync(OperationResult<List<AgroForm.Model.Actividades.Acopio>>.SuccessResult(new()));

            var gastoService = new Mock<IGastoService>();
            gastoService.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<Gasto>>.SuccessResult(new()));

            var onboardingService = new Mock<IOnboardingService>();
            onboardingService.Setup(s => s.ObtenerOnboardingAsync())
                .ReturnsAsync(OperationResult<OnboardingDto>.SuccessResult(new OnboardingDto
                {
                    EsPlanGratuito = true,
                    TieneCampo = true,
                    PasosCompletados = 1,
                    TotalPasos = 5,
                    Porcentaje = 20,
                    MaxCampos = 1,
                    MaxPdfPorCampania = 1,
                    CamposActuales = 1
                }));

            var controller = new HomeController(
                Mock.Of<ILogger<HomeController>>(),
                monedaService.Object,
                actividadService.Object,
                gastoService.Object,
                onboardingService.Object);

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<HomeIndexVM>(view.Model);
            Assert.Equal("DÓLAR OFICIAL", vm.NombreCorizacion);
            Assert.False(string.IsNullOrWhiteSpace(vm.CotizacionDolar));
            Assert.NotNull(vm.Onboarding);
            Assert.True(vm.Onboarding!.EsPlanGratuito);
            Assert.True(vm.Onboarding.TieneCampo);
            Assert.Equal(1, vm.Onboarding.PasosCompletados);
            Assert.Equal(20, vm.Onboarding.Porcentaje);
            Assert.Equal(1, vm.Onboarding.MaxCampos);
            Assert.Equal(1, vm.Onboarding.MaxPdfPorCampania);
        }

        [Fact]
        public async Task Index_CuandoOnboardingFalla_MantieneValoresPorDefecto()
        {
            var moneda = new Moneda
            {
                Id = 2,
                Nombre = "Dólar Oficial",
                Codigo = "USD",
                TipoCambioReferencia = 1000m,
                ModificationDate = TimeHelper.GetArgentinaTime()
            };

            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(s => s.ObtenerTipoCambioActualAsync()).ReturnsAsync(moneda);
            monedaService.Setup(s => s.ObtenerMonedaConfiguradaUsuarioAsync()).ReturnsAsync(moneda);

            var actividadService = new Mock<IActividadService>();
            actividadService.Setup(s => s.GetSiembrasAsync())
                .ReturnsAsync(OperationResult<List<AgroForm.Model.Actividades.Siembra>>.SuccessResult(new()));
            actividadService.Setup(s => s.GetAcopiosAsync())
                .ReturnsAsync(OperationResult<List<AgroForm.Model.Actividades.Acopio>>.SuccessResult(new()));

            var gastoService = new Mock<IGastoService>();
            gastoService.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<Gasto>>.SuccessResult(new()));

            var onboardingService = new Mock<IOnboardingService>();
            onboardingService.Setup(s => s.ObtenerOnboardingAsync())
                .ReturnsAsync(OperationResult<OnboardingDto>.Failure("Error", "DATABASE_ERROR"));

            var controller = new HomeController(
                Mock.Of<ILogger<HomeController>>(),
                monedaService.Object,
                actividadService.Object,
                gastoService.Object,
                onboardingService.Object);

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<HomeIndexVM>(view.Model);
            Assert.Null(vm.Onboarding);
        }

        [Fact]
        public async Task Index_CuandoOnboardingExitosoPeroSinDatos_MantieneValoresPorDefecto()
        {
            var moneda = new Moneda
            {
                Id = 2,
                Nombre = "Dólar Oficial",
                Codigo = "USD",
                TipoCambioReferencia = 1000m,
                ModificationDate = TimeHelper.GetArgentinaTime()
            };

            var monedaService = new Mock<IMonedaService>();
            monedaService.Setup(s => s.ObtenerTipoCambioActualAsync()).ReturnsAsync(moneda);
            monedaService.Setup(s => s.ObtenerMonedaConfiguradaUsuarioAsync()).ReturnsAsync(moneda);

            var actividadService = new Mock<IActividadService>();
            actividadService.Setup(s => s.GetSiembrasAsync())
                .ReturnsAsync(OperationResult<List<AgroForm.Model.Actividades.Siembra>>.SuccessResult(new()));
            actividadService.Setup(s => s.GetAcopiosAsync())
                .ReturnsAsync(OperationResult<List<AgroForm.Model.Actividades.Acopio>>.SuccessResult(new()));

            var gastoService = new Mock<IGastoService>();
            gastoService.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<Gasto>>.SuccessResult(new()));

            var onboardingService = new Mock<IOnboardingService>();
            onboardingService.Setup(s => s.ObtenerOnboardingAsync())
                .ReturnsAsync(new OperationResult<OnboardingDto> { Success = true, Data = null! });

            var controller = new HomeController(
                Mock.Of<ILogger<HomeController>>(),
                monedaService.Object,
                actividadService.Object,
                gastoService.Object,
                onboardingService.Object);

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<HomeIndexVM>(view.Model);
            Assert.Null(vm.Onboarding);
        }
    }
}
