using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using AgroForm.Business;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Tests.TestSupport;
using AgroForm.Web.Components;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.IndexVM;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    internal static class CoberturaTestHelpers
    {
        public static ClaimsPrincipal CrearPrincipal(Roles? rol, bool autenticado = true, params Claim[] extraClaims)
        {
            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "tester"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }
            claims.AddRange(extraClaims);
            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);
            return new ClaimsPrincipal(identity);
        }

        public static void ConfigurarController(
            Controller controller,
            Roles? rol,
            bool autenticado = true,
            params Claim[] extraClaims)
        {
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = CrearPrincipal(rol, autenticado, extraClaims)
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        public static void ConfigurarViewComponent(ViewComponent component, params Claim[] claims)
        {
            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
            };
            component.ViewComponentContext = new ViewComponentContext
            {
                ViewContext = new ViewContext { HttpContext = httpContext }
            };
        }
    }

    public class CoberturaViewComponentsTests
    {
        [Fact]
        public async Task ViewComponents_Simples_SinDependencias_DevuelvenView()
        {
            var insumos = new InsumosViewComponent();
            CoberturaTestHelpers.ConfigurarViewComponent(insumos);
            Assert.IsType<ViewViewComponentResult>(await insumos.InvokeAsync());

            var lluvia = new LluviaViewComponent();
            CoberturaTestHelpers.ConfigurarViewComponent(lluvia);
            Assert.IsType<ViewViewComponentResult>(await lluvia.InvokeAsync());

            var menu = new MenuLateralViewComponent();
            CoberturaTestHelpers.ConfigurarViewComponent(menu);
            Assert.IsType<ViewViewComponentResult>(await menu.InvokeAsync());

            var reciente = new ActividadRecienteViewComponent();
            CoberturaTestHelpers.ConfigurarViewComponent(reciente);
            Assert.IsType<ViewViewComponentResult>(await reciente.InvokeAsync());

            var campos = new CamposActividadesViewComponent();
            CoberturaTestHelpers.ConfigurarViewComponent(campos);
            Assert.IsType<ViewViewComponentResult>(await campos.InvokeAsync());

            var gastos = new TablaGastosViewComponent();
            CoberturaTestHelpers.ConfigurarViewComponent(gastos);
            Assert.IsType<ViewViewComponentResult>(await gastos.InvokeAsync());
        }

        [Fact]
        public async Task CampaniasViewComponent_FiltraEnCursoYLeeCampaniaSeleccionada()
        {
            var service = new Mock<ICampaniaService>();
            service.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Campania>>.SuccessResult(new List<Campania>
                {
                    new() { Id = 1, Nombre = "Finalizada", EstadosCampania = EnumClass.EstadosCamapaña.Finalizada },
                    new() { Id = 2, Nombre = "Actual", EstadosCampania = EnumClass.EstadosCamapaña.EnCurso }
                }));
            var component = new CampaniasViewComponent(service.Object, Mock.Of<IHttpContextAccessor>());
            CoberturaTestHelpers.ConfigurarViewComponent(component, new Claim("Campania", "2"));

            var result = await component.InvokeAsync();

            var view = Assert.IsType<ViewViewComponentResult>(result);
            var vm = Assert.IsType<SelectorCampaniasVM>(view.ViewData.Model);
            Assert.Equal(2, vm.IdCampaniaSeleccionada);
            Assert.Single(vm.Campanias);
            Assert.Equal(2, vm.Campanias[0].Id);
        }

        [Fact]
        public async Task CampaniasViewComponent_ServicioFallidoOConExcepcion_DevuelveViewModelVacio()
        {
            var service = new Mock<ICampaniaService>();
            service.SetupSequence(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campania>>.Failure("error", "DB"))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var component = new CampaniasViewComponent(service.Object, Mock.Of<IHttpContextAccessor>());
            CoberturaTestHelpers.ConfigurarViewComponent(component, new Claim("Campania", "1"));

            var failed = Assert.IsType<ViewViewComponentResult>(await component.InvokeAsync());
            var vmFailed = Assert.IsType<SelectorCampaniasVM>(failed.ViewData.Model);
            Assert.Empty(vmFailed.Campanias);
            Assert.Null(vmFailed.IdCampaniaSeleccionada);

            var thrown = Assert.IsType<ViewViewComponentResult>(await component.InvokeAsync());
            var vmThrown = Assert.IsType<SelectorCampaniasVM>(thrown.ViewData.Model);
            Assert.Empty(vmThrown.Campanias);
            Assert.Null(vmThrown.IdCampaniaSeleccionada);
        }

        [Fact]
        public async Task ActividadRapidaViewComponent_InvokeAsync_MapeaTiposLotesYUnidades()
        {
            var tipoActividadService = new Mock<ITipoActividadService>();
            tipoActividadService.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<TipoActividad>>.SuccessResult(new List<TipoActividad>
                {
                    new() { Id = 10, Nombre = "Siembra", Icono = "bi-seed", ColorIcono = "#123456" }
                }));
            var loteService = new Mock<ILoteService>();
            loteService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>
                {
                    new() { Id = 1, Nombre = "Lote 1", SuperficieHectareas = 15m, IdCampo = 7, IdCampania = 1 }
                }));
            var cicloCultivoService = new Mock<ICicloCultivoService>();
            var unidadMedidaService = new Mock<IUnidadMedidaService>();
            unidadMedidaService.Setup(s => s.GetConfigUnidadesAsync(10))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Siembra",
                        NombrePropiedad = "Superficie",
                        Etiqueta = "Superficie",
                        Requerido = true,
                        IdUnidadPredeterminada = 1,
                        Unidades = new List<UnidadPermitidaDto>
                        {
                            new()
                            {
                                Id = 1,
                                Nombre = "Hectáreas",
                                Sigla = "ha",
                                Categoria = "Superficie",
                                FactorConversion = 10000m,
                                EsPredeterminado = true
                            }
                        }
                    }
                });
            var component = new ActividadRapidaViewComponent(
                tipoActividadService.Object,
                loteService.Object,
                cicloCultivoService.Object,
                unidadMedidaService.Object);
            CoberturaTestHelpers.ConfigurarViewComponent(component, new Claim("Campania", "1"));

            var result = await component.InvokeAsync();

            var view = Assert.IsType<ViewViewComponentResult>(result);
            var vm = Assert.IsType<ActividadRapidaVM>(view.ViewData.Model);
            Assert.True(Math.Abs((TimeHelper.GetArgentinaTime() - vm.Fecha).TotalMinutes) < 5);
            Assert.NotNull(vm.Lotes);
            Assert.Single(vm.Lotes);
            Assert.Equal("Lote 1", vm.Lotes[0].Nombre);
            Assert.Equal(7, vm.Lotes[0].IdCampo);
            Assert.NotNull(vm.TiposActividadCompletos);
            var tipo = Assert.Single(vm.TiposActividadCompletos);
            Assert.Equal(10, tipo.Id);
            Assert.Equal(10, tipo.IdTipoActividad);
            Assert.Equal("Siembra", tipo.TipoActividad);
            Assert.Equal("bi-seed", tipo.IconoTipoActividad);
            Assert.Equal("#123456", tipo.IconoColorTipoActividad);
            Assert.NotNull(vm.UnidadesConfigJson);
            Assert.Contains("\"nombreCampo\":\"Siembra\"", vm.UnidadesConfigJson);
            Assert.Contains("\"requerido\":true", vm.UnidadesConfigJson);
            Assert.Contains("\"sigla\":\"ha\"", vm.UnidadesConfigJson);
            unidadMedidaService.Verify(s => s.GetConfigUnidadesAsync(10), Times.Once);
        }

        [Fact]
        public async Task ActividadRapidaViewComponent_SinTipos_NoSerializaUnidades()
        {
            var tipoActividadService = new Mock<ITipoActividadService>();
            tipoActividadService.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<TipoActividad>>.SuccessResult(null!));
            var loteService = new Mock<ILoteService>();
            loteService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>()));
            var unidadMedidaService = new Mock<IUnidadMedidaService>(MockBehavior.Strict);
            var component = new ActividadRapidaViewComponent(
                tipoActividadService.Object,
                loteService.Object,
                Mock.Of<ICicloCultivoService>(),
                unidadMedidaService.Object);
            CoberturaTestHelpers.ConfigurarViewComponent(component, new Claim("Campania", "1"));

            var first = Assert.IsType<ViewViewComponentResult>(await component.InvokeAsync());
            var vmFirst = Assert.IsType<ActividadRapidaVM>(first.ViewData.Model);
            Assert.Empty(vmFirst.TiposActividadCompletos!);
            Assert.Null(vmFirst.UnidadesConfigJson);

            tipoActividadService.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<TipoActividad>>.SuccessResult(new List<TipoActividad>()));
            var second = Assert.IsType<ViewViewComponentResult>(await component.InvokeAsync());
            var vmSecond = Assert.IsType<ActividadRapidaVM>(second.ViewData.Model);
            Assert.Empty(vmSecond.TiposActividadCompletos!);
            Assert.Null(vmSecond.UnidadesConfigJson);
            unidadMedidaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ActividadRapidaViewComponent_LoteServiceFallaConDataNula_DevuelveListaVaciaSinNre()
        {
            var tipoActividadService = new Mock<ITipoActividadService>();
            tipoActividadService.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<TipoActividad>>.SuccessResult(new List<TipoActividad>()));
            var loteService = new Mock<ILoteService>();
            loteService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.Failure("error lotes", "DATABASE_ERROR"));
            var componente = new ActividadRapidaViewComponent(
                tipoActividadService.Object,
                loteService.Object,
                Mock.Of<ICicloCultivoService>(),
                Mock.Of<IUnidadMedidaService>());
            CoberturaTestHelpers.ConfigurarViewComponent(componente, new Claim("Campania", "1"));

            var result = await componente.InvokeAsync();

            var view = Assert.IsType<ViewViewComponentResult>(result);
            var vm = Assert.IsType<ActividadRapidaVM>(view.ViewData.Model);
            Assert.NotNull(vm.Lotes);
            Assert.Empty(vm.Lotes);
        }
    }

    public class CoberturaUtilitiesTests
    {
        [Fact]
        public void GenericResponse_ToString_SinDatosOpcionales()
        {
            var response = new GenericResponse<string> { Success = true };

            Assert.Equal("GenericResponse<String>: Success=True", response.ToString());
        }

        [Fact]
        public void GenericResponse_ToString_ConTodosLosDatos()
        {
            var response = new GenericResponse<string>
            {
                Success = false,
                Message = "fallo",
                Object = "valor",
                ListObject = new List<string> { "a", "b" }
            };

            Assert.Equal(
                "GenericResponse<String>: Success=False, Message=\"fallo\", Object=valor, ListObject.Count=2",
                response.ToString());
            Assert.False(response.Success);
            Assert.Equal("fallo", response.Message);
            Assert.Equal("valor", response.Object);
            Assert.Equal(2, response.ListObject!.Count);
        }

        [Fact]
        public void GenericResponse_ToString_ListaVaciaYMessageVacio()
        {
            var response = new GenericResponse<string>
            {
                Success = true,
                Message = "",
                Object = null,
                ListObject = new List<string>()
            };

            Assert.Equal("GenericResponse<String>: Success=True, ListObject.Count=0", response.ToString());
        }

        [Fact]
        public void MapsterConfig_DateTimeNowArgYAdaptTo_Funcionan()
        {
            var diferencia = TimeHelper.GetArgentinaTime() - MapsterConfig.DateTimeNowArg;
            Assert.True(Math.Abs(diferencia.TotalHours) < 24);

            var lote = new Lote
            {
                Id = 7,
                Nombre = "Lote Norte",
                SuperficieHectareas = 10m,
                IdCampo = 3,
                IdCampania = 1
            };

            var vm = lote.AdaptTo<LoteVM>();
            Assert.Equal(7, vm.Id);
            Assert.Equal("Lote Norte", vm.Nombre);

            var vmGenerico = lote.AdaptTo<Lote, LoteVM>();
            Assert.Equal(7, vmGenerico.Id);
            Assert.Equal("Lote Norte", vmGenerico.Nombre);
        }
    }

    public class CoberturaDolarApiTests
    {
        [Fact]
        public async Task ObtenerCotizacionesAsync_JsonNull_DevuelveFailureHttpClient()
        {
            var handler = new Mock<HttpMessageHandler>(MockBehavior.Strict);
            handler
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(new HttpResponseMessage
                {
                    StatusCode = HttpStatusCode.OK,
                    Content = new StringContent("null", Encoding.UTF8, "application/json")
                });
            var httpClient = new HttpClient(handler.Object)
            {
                BaseAddress = new Uri("https://dolarapi.com/")
            };
            var service = new DolarApiService(httpClient, Mock.Of<ILogger<DolarApiService>>());

            var result = await service.ObtenerCotizacionesAsync();

            Assert.False(result.Success);
            Assert.Equal("HTTP_CLIENT_FAILED", result.ErrorCode);
            Assert.Equal("Erro en la llamasa al api de DolarApi.", result.ErrorMessage);
        }
    }

    public class CoberturaStartupHelperTests
    {
        [Fact]
        public void ConfigurarServicios_RegistraServiceBaseYServiciosPorConvencion()
        {
            var services = new ServiceCollection();

            StartupHelper.ConfigurarServicios(services);

            var serviceBase = Assert.Single(services.Where(d => d.ServiceType == typeof(IServiceBase<>)));
            Assert.Equal(typeof(ServiceBase<>), serviceBase.ImplementationType);
            Assert.Equal(ServiceLifetime.Scoped, serviceBase.Lifetime);

            var campo = Assert.Single(services.Where(d => d.ServiceType == typeof(ICampoService)));
            Assert.Equal(typeof(CampoService), campo.ImplementationType);
            Assert.Equal(ServiceLifetime.Scoped, campo.Lifetime);

            var campania = Assert.Single(services.Where(d => d.ServiceType == typeof(ICampaniaService)));
            Assert.Equal(typeof(CampaniaService), campania.ImplementationType);

            Assert.DoesNotContain(services, d => d.ImplementationType == typeof(UtilidadService));
        }

        [Fact]
        public void ConfigurarBaseDeDatos_RegistraFactoryScopedYConfiguraCadena()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<ITenantScopeAccessor, TenantScopeAccessor>();
            var cadena = "Server=(localdb)\\MSSQLLocalDB;Database=AgroFormTestSoloFactory;Trusted_Connection=True;TrustServerCertificate=True;";

            StartupHelper.ConfigurarBaseDeDatos(services, cadena);

            var descriptor = Assert.Single(services.Where(d => d.ServiceType == typeof(IDbContextFactory<AppDbContext>)));
            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            using var context = factory.CreateDbContext();
            Assert.Contains("AgroFormTestSoloFactory", context.Database.GetConnectionString());
        }
    }

    public class CoberturaImportacionMapaExportContableTests
    {
        [Fact]
        public async Task ImportacionMapa_Index_AccessViolationSeRepropaga()
        {
            var campanias = new Mock<ICampaniaService>();
            campanias.Setup(s => s.GetAllAsync()).ThrowsAsync(new AccessViolationException("denegado"));
            var controller = new ImportacionMapaController(
                Mock.Of<ILogger<ImportacionMapaController>>(),
                new Mock<IImportacionMapaService>().Object,
                campanias.Object,
                new Mock<ILoteService>().Object);
            CoberturaTestHelpers.ConfigurarController(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public async Task ExportContable_Index_AccessViolationSeRepropaga()
        {
            var campanias = new Mock<ICampaniaService>();
            campanias.Setup(s => s.GetAllAsync()).ThrowsAsync(new AccessViolationException("denegado"));
            var controller = new ExportContableController(
                Mock.Of<ILogger<ExportContableController>>(),
                new Mock<IExportContableService>().Object,
                campanias.Object,
                new Mock<ICampoService>().Object,
                new Mock<ILoteService>().Object);
            CoberturaTestHelpers.ConfigurarController(controller, Roles.Administrador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Index());
        }
    }

    public class CoberturaPortalControllerTests
    {
        private static PortalController CrearPortal(Mock<IPortalPublicoService> service, Roles? rol = Roles.Productor)
        {
            var controller = new PortalController(service.Object, Mock.Of<ILogger<PortalController>>());
            CoberturaTestHelpers.ConfigurarController(controller, rol);
            return controller;
        }

        [Fact]
        public async Task MiPortal_ConCampaniaSeleccionada_DevuelveViewModelConPortal()
        {
            var service = new Mock<IPortalPublicoService>();
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(
                    new List<PortalProductorCampaniaDto>
                    {
                        new() { Id = 5, Nombre = "2026/27" },
                        new() { Id = 6, Nombre = "2027/28" }
                    }));
            var portal = new PortalPublicoDto { Token = "token", NombreCampania = "2026/27" };
            service.Setup(s => s.ObtenerMiPortalAsync(5, 3))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.SuccessResult(portal));
            var controller = CrearPortal(service);

            var result = await controller.MiPortal(5, 3);

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<PortalProductorVM>(view.Model);
            Assert.Equal(5, vm.IdCampaniaSeleccionada);
            Assert.Equal(3, vm.IdCampoSeleccionado);
            Assert.Same(portal, vm.Portal);
            Assert.Equal(2, vm.Campanias.Count);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());
        }

        [Fact]
        public async Task MiPortal_SinCampaniaSeleccionaLaPrimera()
        {
            var service = new Mock<IPortalPublicoService>();
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(
                    new List<PortalProductorCampaniaDto>
                    {
                        new() { Id = 5, Nombre = "2026/27" },
                        new() { Id = 6, Nombre = "2027/28" }
                    }));
            service.Setup(s => s.ObtenerMiPortalAsync(5, null))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.SuccessResult(new PortalPublicoDto()));
            var controller = CrearPortal(service);

            var result = await controller.MiPortal();

            var vm = Assert.IsType<PortalProductorVM>(Assert.IsType<ViewResult>(result).Model);
            Assert.Equal(5, vm.IdCampaniaSeleccionada);
            Assert.Null(vm.IdCampoSeleccionado);
            Assert.NotNull(vm.Portal);
        }

        [Fact]
        public async Task MiPortal_CampaniaInexistenteYPortalNotFound_DevuelvenNotFound()
        {
            var service = new Mock<IPortalPublicoService>();
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(
                    new List<PortalProductorCampaniaDto> { new() { Id = 5, Nombre = "2026/27" } }));
            var controller = CrearPortal(service);

            Assert.IsType<NotFoundResult>(await controller.MiPortal(99));
            service.Verify(s => s.ObtenerMiPortalAsync(It.IsAny<int>(), It.IsAny<int?>()), Times.Never);

            service.Setup(s => s.ObtenerMiPortalAsync(5, null))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.Failure("no existe", "NOT_FOUND"));
            Assert.IsType<NotFoundResult>(await controller.MiPortal(5));
        }

        [Fact]
        public async Task MiPortal_SinCampanias_DevuelveViewModelSinPortal()
        {
            var service = new Mock<IPortalPublicoService>();
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(
                    new List<PortalProductorCampaniaDto>()));
            var controller = CrearPortal(service);

            var result = await controller.MiPortal();

            var vm = Assert.IsType<PortalProductorVM>(Assert.IsType<ViewResult>(result).Model);
            Assert.Null(vm.IdCampaniaSeleccionada);
            Assert.Null(vm.Portal);
            Assert.Empty(vm.Campanias);
            service.Verify(s => s.ObtenerMiPortalAsync(It.IsAny<int>(), It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task MiPortal_ErroresDelServicio_Devuelven500()
        {
            var service = new Mock<IPortalPublicoService>();
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.Failure("err", "DATABASE_ERROR"));

            var listaFalla = await CrearPortal(service).MiPortal();
            var listaObj = Assert.IsType<ObjectResult>(listaFalla);
            Assert.Equal(500, listaObj.StatusCode);
            var listaBody = Assert.IsType<GenericResponse<PortalPublicoDto>>(listaObj.Value);
            Assert.False(listaBody.Success);
            Assert.Equal("No se pudieron cargar las campañas del portal.", listaBody.Message);

            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(
                    new List<PortalProductorCampaniaDto> { new() { Id = 5, Nombre = "2026/27" } }));
            service.Setup(s => s.ObtenerMiPortalAsync(5, null))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.Failure("err", "DATABASE_ERROR"));

            var portalFalla = await CrearPortal(service).MiPortal();
            var portalObj = Assert.IsType<ObjectResult>(portalFalla);
            Assert.Equal(500, portalObj.StatusCode);
            var portalBody = Assert.IsType<GenericResponse<PortalPublicoDto>>(portalObj.Value);
            Assert.Equal("No se pudo cargar el portal.", portalBody.Message);

            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ThrowsAsync(new InvalidOperationException("boom"));

            var excepcion = await CrearPortal(service).MiPortal();
            var exObj = Assert.IsType<ObjectResult>(excepcion);
            Assert.Equal(500, exObj.StatusCode);
            var exBody = Assert.IsType<GenericResponse<object>>(exObj.Value);
            Assert.Equal("No se pudo cargar el portal del productor.", exBody.Message);
        }

        [Fact]
        public async Task MiPortal_RolNoAutorizado_LanzaAccessViolation()
        {
            var service = new Mock<IPortalPublicoService>();
            var controller = CrearPortal(service, Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.MiPortal());
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task DescargarMiPortal_ExitoErroresYAccessViolation()
        {
            var service = new Mock<IPortalPublicoService>();
            service.Setup(s => s.ObtenerPdfMiPortalAsync(5))
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1, 2, 3 }));
            var controller = CrearPortal(service);

            var fileResult = await controller.DescargarMiPortal(5);
            var file = Assert.IsType<FileContentResult>(fileResult);
            Assert.Equal("application/pdf", file.ContentType);
            Assert.Equal("portal-campania-5.pdf", file.FileDownloadName);
            Assert.Equal(new byte[] { 1, 2, 3 }, file.FileContents);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());

            service.Setup(s => s.ObtenerPdfMiPortalAsync(6))
                .ReturnsAsync(OperationResult<byte[]>.Failure("no", "NOT_FOUND"));
            Assert.IsType<NotFoundResult>(await controller.DescargarMiPortal(6));

            service.Setup(s => s.ObtenerPdfMiPortalAsync(7))
                .ReturnsAsync(OperationResult<byte[]>.Failure("err", "DATABASE_ERROR"));
            var errorResult = await controller.DescargarMiPortal(7);
            var errorObj = Assert.IsType<ObjectResult>(errorResult);
            Assert.Equal(500, errorObj.StatusCode);
            var errorBody = Assert.IsType<GenericResponse<object>>(errorObj.Value);
            Assert.Equal("No se pudo descargar el PDF del portal.", errorBody.Message);

            service.Setup(s => s.ObtenerPdfMiPortalAsync(8))
                .ThrowsAsync(new AccessViolationException("denegado"));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.DescargarMiPortal(8));

            service.Setup(s => s.ObtenerPdfMiPortalAsync(9))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var exResult = await controller.DescargarMiPortal(9);
            var exObj = Assert.IsType<ObjectResult>(exResult);
            Assert.Equal(500, exObj.StatusCode);
            var exBody = Assert.IsType<GenericResponse<object>>(exObj.Value);
            Assert.Equal("No se pudo descargar el PDF del portal.", exBody.Message);
        }
    }

    public class CoberturaAlertasControllerTests
    {
        [Fact]
        public async Task GetHistorial_FalloDelServicio_MapeaEstadoYCuerpo()
        {
            var service = new Mock<IAlertasService>();
            service.Setup(s => s.ListarHistorialAsync(7, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<AlertaEnviadaDto>>.Failure("sin historial", "NOT_FOUND"));
            service.Setup(s => s.ListarHistorialAsync(8, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<AlertaEnviadaDto>>.Failure("error db", "DATABASE_ERROR"));
            service.Setup(s => s.ListarHistorialAsync(9, It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<AlertaEnviadaDto>>.Failure("validacion", "VALIDATION_ERROR"));
            var controller = new AlertasController(
                Mock.Of<ILogger<AlertasController>>(),
                service.Object,
                new ConfigurationBuilder().Build());
            CoberturaTestHelpers.ConfigurarController(controller, Roles.Administrador);

            var notFound = await controller.GetHistorial(7);
            var nf = Assert.IsType<NotFoundObjectResult>(notFound);
            var nfBody = Assert.IsType<GenericResponse<AlertaEnviadaDto>>(nf.Value);
            Assert.False(nfBody.Success);
            Assert.Equal("sin historial", nfBody.Message);

            var dbError = await controller.GetHistorial(8);
            var dbObj = Assert.IsType<ObjectResult>(dbError);
            Assert.Equal(500, dbObj.StatusCode);

            var bad = await controller.GetHistorial(9);
            Assert.IsType<BadRequestObjectResult>(bad);
        }
    }

    public class CoberturaSimulacionControllerTests
    {
        [Fact]
        public async Task DetenerSimulacion_SesionConDescifradoVacio_CaeAClaimYCierraSimulacion()
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
            var protector = new Mock<IDataProtector>();
            protector.Setup(p => p.Protect(It.IsAny<byte[]>()))
                .Returns<byte[]>(value => value);
            protector.Setup(p => p.Unprotect(It.IsAny<byte[]>()))
                .Returns(Array.Empty<byte>());
            var protectionProvider = new Mock<IDataProtectionProvider>();
            protectionProvider.Setup(p => p.CreateProtector(It.IsAny<string>()))
                .Returns(protector.Object);

            var session = new InMemorySession();
            session.SetString(
                "SimulacionOriginalLicenciaId",
                Convert.ToBase64String(Encoding.UTF8.GetBytes("original")));

            var authService = new Mock<IAuthenticationService>();
            authService
                .Setup(a => a.SignInAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string>(),
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<AuthenticationProperties>()))
                .Returns(Task.CompletedTask);
            var services = new ServiceCollection();
            services.AddSingleton(authService.Object);
            using var provider = services.BuildServiceProvider();

            var httpContext = new DefaultHttpContext
            {
                RequestServices = provider,
                Session = session
            };
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Super"),
                new Claim(ClaimTypes.Role, ((int)Roles.SuperAdmin).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1")
            }, "AgroFormAuth"));

            var controller = new SimulacionController(
                userContext.Object,
                new Mock<ICampaniaService>().Object,
                new Mock<ILicenciaService>().Object,
                protectionProvider.Object,
                new TenantScopeAccessor());
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            controller.Url = Mock.Of<IUrlHelper>();

            var result = await controller.DetenerSimulacion();

            var json = Assert.IsType<JsonResult>(result);
            var body = System.Text.Json.JsonSerializer.Serialize(json.Value);
            Assert.Contains("\"success\":true", body);
            Assert.DoesNotContain("SimulacionOriginalLicenciaId", session.Keys);
            userContext.Verify(u => u.ClearSimulation(), Times.Once);
            authService.Verify(
                a => a.SignInAsync(
                    It.IsAny<HttpContext>(),
                    It.IsAny<string>(),
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<AuthenticationProperties>()),
                Times.Once);
        }
    }
}
