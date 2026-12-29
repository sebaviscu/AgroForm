using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Matriz rol/endpoint de las escrituras administrativas heredadas o
    /// específicas que no validaban autorización: un Operador no debe poder
    /// alcanzar el service y un Administrador (o SuperAdmin donde corresponde)
    /// conserva el acceso.
    /// </summary>
    public class WriteAuthorizationMatrixTests
    {
        private static readonly Dictionary<string, (Func<Controller> Crear, Func<Controller, Task<IActionResult>> Ejecutar)> Casos =
            new()
            {
                ["Gasto.Delete"] = (
                    () => new GastoController(
                        Mock.Of<ILogger<GastoController>>(),
                        new Mock<IGastoService>(MockBehavior.Strict).Object,
                        new Mock<IMonedaService>(MockBehavior.Strict).Object,
                        new Mock<IActividadService>(MockBehavior.Strict).Object,
                        new Mock<IOperacionIdempotenteService>(MockBehavior.Strict).Object,
                        new Mock<ICampaniaService>(MockBehavior.Strict).Object),
                    c => ((GastoController)c).Delete(1)),

                ["CicloCultivo.Create"] = (
                    () => CrearCicloCultivo(),
                    c => ((CicloCultivoController)c).Create(new CicloCultivoVM())),

                ["CicloCultivo.Update"] = (
                    () => CrearCicloCultivo(),
                    c => ((CicloCultivoController)c).Update(new CicloCultivoVM())),

                ["CicloCultivo.Delete"] = (
                    () => CrearCicloCultivo(),
                    c => ((CicloCultivoController)c).Delete(1)),

                ["RegistroClima.Create"] = (
                    () => new RegistroClimaController(
                        Mock.Of<ILogger<RegistroClimaController>>(),
                        new Mock<IRegistroClimaService>(MockBehavior.Strict).Object,
                        new Mock<ILoteService>(MockBehavior.Strict).Object,
                        new Mock<ICampoService>(MockBehavior.Strict).Object),
                    c => ((RegistroClimaController)c).Create(new RegistroClimaVM())),

                ["RegistroClima.Update"] = (
                    () => new RegistroClimaController(
                        Mock.Of<ILogger<RegistroClimaController>>(),
                        new Mock<IRegistroClimaService>(MockBehavior.Strict).Object,
                        new Mock<ILoteService>(MockBehavior.Strict).Object,
                        new Mock<ICampoService>(MockBehavior.Strict).Object),
                    c => ((RegistroClimaController)c).Update(new RegistroClimaVM())),

                ["RegistroClima.Delete"] = (
                    () => new RegistroClimaController(
                        Mock.Of<ILogger<RegistroClimaController>>(),
                        new Mock<IRegistroClimaService>(MockBehavior.Strict).Object,
                        new Mock<ILoteService>(MockBehavior.Strict).Object,
                        new Mock<ICampoService>(MockBehavior.Strict).Object),
                    c => ((RegistroClimaController)c).Delete(1)),

                ["Actividad.Delete"] = (
                    () => new ActividadController(
                        Mock.Of<ILogger<ActividadController>>(),
                        new Mock<IActividadService>(MockBehavior.Strict).Object,
                        new Mock<ICampoService>(MockBehavior.Strict).Object,
                        new Mock<IMonedaService>(MockBehavior.Strict).Object,
                        new Mock<ICampaniaService>(MockBehavior.Strict).Object,
                        new Mock<ICicloCultivoService>(MockBehavior.Strict).Object,
                        new Mock<IUnidadMedidaService>(MockBehavior.Strict).Object,
                        new Mock<IOperacionIdempotenteService>(MockBehavior.Strict).Object,
                        new Mock<ILoteService>(MockBehavior.Strict).Object),
                    c => ((ActividadController)c).Delete(1, (int)TipoActividadEnum.Siembra)),

                ["Configuracion.ToggleEstadoFenologico"] = (
                    () => new ConfiguracionController(
                        Mock.Of<ILogger<ConfiguracionController>>(),
                        new Mock<ICultivoService>(MockBehavior.Strict).Object,
                        new Mock<IEstadoFenologicoService>(MockBehavior.Strict).Object,
                        new Mock<ICatalogoService>(MockBehavior.Strict).Object),
                    c => ((ConfiguracionController)c).ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 1 })),

                ["Moneda.ActualizarCotizacion"] = (
                    () => new MonedaController(
                        Mock.Of<ILogger<MonedaController>>(),
                        new Mock<IMonedaService>(MockBehavior.Strict).Object,
                        new Mock<IDolarApiService>(MockBehavior.Strict).Object),
                    c => ((MonedaController)c).ActualizarCotizacion()),

                ["Satelite.ActualizarIndicesLote"] = (
                    () => CrearSatelite(new Mock<ILoteService>(MockBehavior.Strict).Object),
                    c => ((SateliteController)c).ActualizarIndicesLote(1)),

                ["Campo.Create"] = (
                    () => new CampoController(
                        Mock.Of<ILogger<CampoController>>(),
                        new Mock<ICampoService>(MockBehavior.Strict).Object,
                        new Mock<IActividadService>(MockBehavior.Strict).Object,
                        Mock.Of<IUserContext>()),
                    c => ((CampoController)c).Create(new CampoVM())),

                ["Campo.Update"] = (
                    () => new CampoController(
                        Mock.Of<ILogger<CampoController>>(),
                        new Mock<ICampoService>(MockBehavior.Strict).Object,
                        new Mock<IActividadService>(MockBehavior.Strict).Object,
                        Mock.Of<IUserContext>()),
                    c => ((CampoController)c).Update(new CampoVM())),

                ["Lote.Create"] = (
                    () => new LoteController(
                        Mock.Of<ILogger<LoteController>>(),
                        new Mock<ILoteService>(MockBehavior.Strict).Object),
                    c => ((LoteController)c).Create(new LoteVM())),

                ["Lote.Update"] = (
                    () => new LoteController(
                        Mock.Of<ILogger<LoteController>>(),
                        new Mock<ILoteService>(MockBehavior.Strict).Object),
                    c => ((LoteController)c).Update(new LoteVM()))
            };

        public static IEnumerable<object[]> EscriturasAdministrativas =>
            Casos.Keys.Select(endpoint => new object[] { endpoint });

        private static CicloCultivoController CrearCicloCultivo() => new(
            new Mock<ICicloCultivoService>(MockBehavior.Strict).Object,
            new Mock<ICultivoService>(MockBehavior.Strict).Object,
            new Mock<ILoteService>(MockBehavior.Strict).Object,
            Mock.Of<ILogger<CicloCultivoController>>());

        // Controller mínimo para probar la defensa del CRUD genérico: si un
        // controller nuevo no sobrescribe las escrituras, deben fallar cerradas.
        private sealed class BaseProbeController : BaseController<Campo, CampoVM, ICampoService>
        {
            public BaseProbeController(ICampoService service)
                : base(Mock.Of<ILogger>(), service)
            {
            }
        }

        private static SateliteController CrearSatelite(ILoteService loteService)
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            var planLicenciaService = new Mock<IPlanLicenciaService>();
            planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            return new SateliteController(
                new Mock<ISateliteService>(MockBehavior.Strict).Object,
                loteService,
                new Mock<ICampoService>(MockBehavior.Strict).Object,
                Mock.Of<ITenantScopeAccessor>(),
                Mock.Of<IConfiguration>(),
                new MemoryCache(new MemoryCacheOptions()),
                Mock.Of<ILogger<SateliteController>>(),
                userContext.Object,
                planLicenciaService.Object);
        }

        private static void Configurar(Controller controller, Roles rol) =>
            ConfigurarConRol(controller, ((int)rol).ToString());

        private static void ConfigurarConRol(Controller controller, string? rolClaim)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "tester"),
                new Claim("Licencia", "1")
            };

            if (rolClaim != null)
                claims.Add(new Claim(ClaimTypes.Role, rolClaim));

            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        [Theory]
        [MemberData(nameof(EscriturasAdministrativas))]
        public async Task Operador_EnEscrituraAdministrativa_EsRechazado(string endpoint)
        {
            var (crear, ejecutar) = Casos[endpoint];
            var controller = crear();
            Configurar(controller, Roles.Operador);

            // Los services son mocks estrictos: si la validación no corta antes,
            // la invocación falla con MockException en lugar de AccessViolationException.
            await Assert.ThrowsAsync<AccessViolationException>(() => ejecutar(controller));
        }

        [Theory]
        [InlineData(typeof(GastoController), nameof(GastoController.Delete))]
        [InlineData(typeof(CicloCultivoController), nameof(CicloCultivoController.Create))]
        [InlineData(typeof(CicloCultivoController), nameof(CicloCultivoController.Update))]
        [InlineData(typeof(CicloCultivoController), nameof(CicloCultivoController.Delete))]
        [InlineData(typeof(RegistroClimaController), nameof(RegistroClimaController.Update))]
        [InlineData(typeof(RegistroClimaController), nameof(RegistroClimaController.Delete))]
        [InlineData(typeof(CampoController), nameof(CampoController.Create))]
        [InlineData(typeof(CampoController), nameof(CampoController.Update))]
        [InlineData(typeof(LoteController), nameof(LoteController.Create))]
        [InlineData(typeof(LoteController), nameof(LoteController.Update))]
        public void OverridesHeredados_ConservanElVerboHttp(Type controller, string action)
        {
            var metodo = controller.GetMethod(action);

            Assert.NotNull(metodo);
            Assert.NotEmpty(metodo!.GetCustomAttributes(inherit: true).OfType<IActionHttpMethodProvider>());
        }

        [Fact]
        public async Task BaseController_Create_SinRolValido_EsRechazado()
        {
            var controller = new BaseProbeController(
                new Mock<ICampoService>(MockBehavior.Strict).Object);
            ConfigurarConRol(controller, null);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Create(new CampoVM()));
        }

        [Fact]
        public async Task BaseController_Create_ConAdministrador_LlegaAlServicio()
        {
            var service = new Mock<ICampoService>();
            service
                .Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(new Campo { Id = 1 }));

            var controller = new BaseProbeController(service.Object);
            Configurar(controller, Roles.Administrador);

            var result = await controller.Create(new CampoVM());

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(1, response.Object!.Id);
            service.Verify(s => s.CreateAsync(It.IsAny<Campo>()), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Gasto_Delete_ConAdministrador_LlegaAlServicio()
        {
            var service = new Mock<IGastoService>();
            service.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var controller = new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                service.Object,
                Mock.Of<IMonedaService>(),
                Mock.Of<IActividadService>(),
                Mock.Of<IOperacionIdempotenteService>(),
                Mock.Of<ICampaniaService>());
            Configurar(controller, Roles.Administrador);

            var result = await controller.Delete(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);
            service.Verify(s => s.DeleteAsync(1), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Configuracion_ToggleEstadoFenologico_ConAdministrador_LlegaAlServicio()
        {
            var service = new Mock<IEstadoFenologicoService>();
            service.Setup(s => s.ToggleActivoAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var controller = new ConfiguracionController(
                Mock.Of<ILogger<ConfiguracionController>>(),
                Mock.Of<ICultivoService>(),
                service.Object,
                Mock.Of<ICatalogoService>());
            Configurar(controller, Roles.Administrador);

            var result = await controller.ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 1 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Estado fenológico actualizado correctamente", response.Message);
            service.Verify(s => s.ToggleActivoAsync(1), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Satelite_ActualizarIndicesLote_ConAdministrador_LlegaAlServicio()
        {
            var loteService = new Mock<ILoteService>();
            loteService
                .Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Lote>.Failure("No se encontró el lote", "NOT_FOUND"));

            var controller = CrearSatelite(loteService.Object);
            Configurar(controller, Roles.Administrador);

            var result = await controller.ActualizarIndicesLote(1);

            Assert.IsType<NotFoundObjectResult>(result);
            loteService.Verify(s => s.GetByIdAsync(1), Times.Once);
        }

        [Fact]
        public async Task Moneda_ActualizarCotizacion_ConAdministrador_EsRechazado()
        {
            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                new Mock<IMonedaService>(MockBehavior.Strict).Object,
                new Mock<IDolarApiService>(MockBehavior.Strict).Object);
            Configurar(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.ActualizarCotizacion());
        }

        [Fact]
        public async Task Moneda_ActualizarCotizacion_ConSuperAdmin_LlegaAlServicio()
        {
            var dolarApi = new Mock<IDolarApiService>();
            dolarApi
                .Setup(s => s.ObtenerCotizacionesAsync())
                .ReturnsAsync(OperationResult<List<DolarInfo>>.Failure("API caída", "HTTP_CLIENT_FAILED"));

            var controller = new MonedaController(
                Mock.Of<ILogger<MonedaController>>(),
                Mock.Of<IMonedaService>(),
                dolarApi.Object);
            Configurar(controller, Roles.SuperAdmin);

            var result = await controller.ActualizarCotizacion();

            Assert.IsType<NotFoundObjectResult>(result);
            dolarApi.Verify(s => s.ObtenerCotizacionesAsync(), Times.Once);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("NoExiste")]
        public async Task Actividad_Delete_SinRolValido_EsRechazado(string? rolClaim)
        {
            var controller = new ActividadController(
                Mock.Of<ILogger<ActividadController>>(),
                new Mock<IActividadService>(MockBehavior.Strict).Object,
                new Mock<ICampoService>(MockBehavior.Strict).Object,
                new Mock<IMonedaService>(MockBehavior.Strict).Object,
                new Mock<ICampaniaService>(MockBehavior.Strict).Object,
                new Mock<ICicloCultivoService>(MockBehavior.Strict).Object,
                new Mock<IUnidadMedidaService>(MockBehavior.Strict).Object,
                new Mock<IOperacionIdempotenteService>(MockBehavior.Strict).Object,
                new Mock<ILoteService>(MockBehavior.Strict).Object);
            ConfigurarConRol(controller, rolClaim);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Delete(1, (int)TipoActividadEnum.Siembra));
        }

        [Fact]
        public async Task Actividad_Delete_ConAdministrador_LlegaAlServicio()
        {
            var service = new Mock<IActividadService>();
            service
                .Setup(s => s.EliminarActividadAsync(1, TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = new ActividadController(
                Mock.Of<ILogger<ActividadController>>(),
                service.Object,
                Mock.Of<ICampoService>(),
                Mock.Of<IMonedaService>(),
                Mock.Of<ICampaniaService>(),
                Mock.Of<ICicloCultivoService>(),
                Mock.Of<IUnidadMedidaService>(),
                Mock.Of<IOperacionIdempotenteService>(),
                Mock.Of<ILoteService>());
            Configurar(controller, Roles.Administrador);

            var result = await controller.Delete(1, (int)TipoActividadEnum.Siembra);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Labor eliminada correctamente", response.Message);
            Assert.Equal(0, response.Object);
            service.Verify(s => s.EliminarActividadAsync(1, TipoActividadEnum.Siembra), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("NoExiste")]
        public async Task Configuracion_ToggleEstadoFenologico_SinRolValido_EsRechazado(string? rolClaim)
        {
            var controller = new ConfiguracionController(
                Mock.Of<ILogger<ConfiguracionController>>(),
                new Mock<ICultivoService>(MockBehavior.Strict).Object,
                new Mock<IEstadoFenologicoService>(MockBehavior.Strict).Object,
                new Mock<ICatalogoService>(MockBehavior.Strict).Object);
            ConfigurarConRol(controller, rolClaim);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.ToggleEstadoFenologico(new ToggleEstadoRequest { Id = 1 }));
        }
    }
}
