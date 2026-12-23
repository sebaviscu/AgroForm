using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models.IndexVM;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class NotificacionSuscripcionTests : ServiceTestBase
    {
        private readonly NotificacionService _service;

        public NotificacionSuscripcionTests()
        {
            _service = new NotificacionService(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<ServiceBase<Notificacion>>>(),
                GetService<IUserContext>());
        }

        private Task SembrarAsync(int id, int idUsuario, int idLicencia, TipoNotificacion tipo, bool leida = false, string mensaje = "Aviso")
            => AddTestDataAsync(new Notificacion
            {
                Id = id,
                IdUsuario = idUsuario,
                IdLicencia = idLicencia,
                Tipo = tipo,
                FechaReferencia = new DateTime(2026, 12, 23),
                Mensaje = mensaje,
                Leida = leida
            });

        [Fact]
        public async Task GetAvisosSuscripcionAsync_DevuelveSoloPropiosNoLeidosDeSuscripcionOrdenados()
        {
            await SembrarAsync(1, 1, 1, TipoNotificacion.Suscripcion, mensaje: "Uno");
            await SembrarAsync(2, 1, 1, TipoNotificacion.Suscripcion, mensaje: "Dos");
            await SembrarAsync(3, 1, 1, TipoNotificacion.Suscripcion, leida: true);
            await SembrarAsync(4, 1, 1, TipoNotificacion.LluviaAutomatica);
            await SembrarAsync(5, 2, 1, TipoNotificacion.Suscripcion);

            var result = await _service.GetAvisosSuscripcionAsync();

            Assert.True(result.Success);
            Assert.Equal(new[] { 2, 1 }, result.Data!.Select(a => a.Id).ToArray());
            Assert.Equal("Dos", result.Data![0].Mensaje);
        }

        [Fact]
        public async Task MarcarLeidaSuscripcionAsync_MarcaPropiaYValidaExistenciaYError()
        {
            await SembrarAsync(1, 1, 1, TipoNotificacion.Suscripcion);
            await SembrarAsync(2, 1, 1, TipoNotificacion.LluviaAutomatica);

            Assert.Equal("NOT_FOUND", (await _service.MarcarLeidaSuscripcionAsync(999)).ErrorCode);
            Assert.Equal("NOT_FOUND", (await _service.MarcarLeidaSuscripcionAsync(2)).ErrorCode);

            var result = await _service.MarcarLeidaSuscripcionAsync(1);
            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.FindAsync(1);
            Assert.True(notificacion!.Leida);
            Assert.NotNull(notificacion.FechaLeida);

            // Ya leída: idempotente.
            Assert.True((await _service.MarcarLeidaSuscripcionAsync(1)).Success);

            DbContext.Dispose();
            Assert.Equal("DATABASE_ERROR", (await _service.GetAvisosSuscripcionAsync()).ErrorCode);
            Assert.Equal("DATABASE_ERROR", (await _service.MarcarLeidaSuscripcionAsync(1)).ErrorCode);
        }

        [Fact]
        public async Task HomeController_Index_CargaAvisosDeSuscripcion()
        {
            var moneda = new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS", TipoCambioReferencia = 1000m };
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
                .ReturnsAsync(OperationResult<OnboardingDto>.Failure("x", "DATABASE_ERROR"));
            var notificacionService = new Mock<INotificacionService>();
            notificacionService.Setup(s => s.GetAvisosSuscripcionAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<AvisoSuscripcionDto>>.SuccessResult(new List<AvisoSuscripcionDto>
                {
                    new() { Id = 7, Mensaje = "Aviso", FechaReferencia = new DateTime(2026, 12, 23) }
                }));

            var controller = new HomeController(
                Mock.Of<ILogger<HomeController>>(),
                monedaService.Object,
                actividadService.Object,
                gastoService.Object,
                onboardingService.Object,
                notificacionService.Object);

            var result = await controller.Index();

            var vm = Assert.IsType<HomeIndexVM>(Assert.IsType<ViewResult>(result).Model);
            Assert.Single(vm.AvisosSuscripcion);
            Assert.Equal("Aviso", vm.AvisosSuscripcion[0].Mensaje);
        }

        [Fact]
        public async Task HomeController_Index_SiAvisosFallan_MantieneListaVacia()
        {
            var moneda = new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS", TipoCambioReferencia = 1000m };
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
                .ReturnsAsync(OperationResult<OnboardingDto>.Failure("x", "DATABASE_ERROR"));
            var notificacionService = new Mock<INotificacionService>();
            notificacionService.Setup(s => s.GetAvisosSuscripcionAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<AvisoSuscripcionDto>>.Failure("x", "DATABASE_ERROR"));

            var controller = new HomeController(
                Mock.Of<ILogger<HomeController>>(),
                monedaService.Object,
                actividadService.Object,
                gastoService.Object,
                onboardingService.Object,
                notificacionService.Object);

            var vm = Assert.IsType<HomeIndexVM>(Assert.IsType<ViewResult>(await controller.Index()).Model);
            Assert.Empty(vm.AvisosSuscripcion);
        }

        [Fact]
        public async Task NotificacionController_MarcarLeidaSuscripcion_RequierePermisoYMarca()
        {
            var service = new Mock<INotificacionService>();
            service.Setup(s => s.MarcarLeidaSuscripcionAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            var controller = new NotificacionController(Mock.Of<ILogger<NotificacionController>>(), service.Object);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                        new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, ((int)Roles.Administrador).ToString()) },
                        "Test"))
                }
            };

            var result = await controller.MarcarLeidaSuscripcion(7);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal("Home", redirect.ControllerName);
            service.Verify(s => s.MarcarLeidaSuscripcionAsync(7, It.IsAny<CancellationToken>()), Times.Once);

            controller.ControllerContext.HttpContext.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
            var forbidden = await controller.MarcarLeidaSuscripcion(7);
            Assert.IsType<StatusCodeResult>(forbidden);
            Assert.Equal(403, ((StatusCodeResult)forbidden).StatusCode);
        }
    }
}
