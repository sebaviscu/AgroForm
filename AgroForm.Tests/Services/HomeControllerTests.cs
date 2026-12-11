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

            var controller = new HomeController(
                Mock.Of<ILogger<HomeController>>(),
                monedaService.Object,
                actividadService.Object,
                gastoService.Object);

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<HomeIndexVM>(view.Model);
            Assert.Equal("DÓLAR OFICIAL", vm.NombreCorizacion);
            Assert.False(string.IsNullOrWhiteSpace(vm.CotizacionDolar));
        }
    }
}
