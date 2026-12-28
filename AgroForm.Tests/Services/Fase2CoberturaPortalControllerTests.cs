using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Filters;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E de las ramas de error/validacion del portal autenticado
    /// del productor y del filtro global SoloLecturaAcotadaFilter.
    /// </summary>
    public class Fase2CoberturaPortalControllerTests
    {
        private sealed class DummyController : Controller
        {
        }

        [PermiteLecturaAcotada]
        private sealed class DummyPermitidoController : Controller
        {
        }

        private sealed class DummyAccionPermitidaController : Controller
        {
            [PermiteLecturaAcotada]
            public IActionResult AccionPermitida() => Ok();

            public IActionResult AccionNormal() => Ok();
        }

        private static void ConfigurarController(
            Controller controller,
            Roles? rol,
            bool autenticado = true,
            int? idCliente = 10,
            string? rolClaim = null)
        {
            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "5"));
                claims.Add(new Claim(ClaimTypes.Name, "usuario"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                var rolValor = rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : null);
                if (rolValor != null)
                    claims.Add(new Claim(ClaimTypes.Role, rolValor));
            }
            if (idCliente.HasValue)
                claims.Add(new Claim("ClienteAsesor", idCliente.Value.ToString()));

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "MiPortal"
                }
            };
        }

        private static PortalController CrearPortalController(out Mock<IPortalPublicoService> service)
        {
            service = new Mock<IPortalPublicoService>();
            return new PortalController(service.Object, Mock.Of<ILogger<PortalController>>());
        }

        [Fact]
        public async Task MiPortal_SinAutenticacionOSinRolValido_RedirigeALoginSinConsultarServicio()
        {
            var sinAuth = CrearPortalController(out var servicioSinAuth);
            ConfigurarController(sinAuth, Roles.Productor, autenticado: false);
            var redirectSinAuth = await sinAuth.MiPortal();
            var r1 = Assert.IsType<RedirectToActionResult>(redirectSinAuth);
            Assert.Equal("Login", r1.ActionName);
            Assert.Equal("Access", r1.ControllerName);
            Assert.Equal("no-store", sinAuth.Response.Headers["Cache-Control"].ToString());
            servicioSinAuth.VerifyNoOtherCalls();

            var sinRol = CrearPortalController(out var servicioSinRol);
            ConfigurarController(sinRol, null, rolClaim: null);
            var redirectSinRol = await sinRol.MiPortal();
            Assert.IsType<RedirectToActionResult>(redirectSinRol);
            servicioSinRol.VerifyNoOtherCalls();

            var rolInvalido = CrearPortalController(out var servicioRolInvalido);
            ConfigurarController(rolInvalido, null, rolClaim: "99");
            var redirectRolInvalido = await rolInvalido.DescargarMiPortal(1);
            Assert.IsType<RedirectToActionResult>(redirectRolInvalido);
            servicioRolInvalido.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task MiPortal_SinCampanias_DevuelveVistaConPortalNulo()
        {
            var controller = CrearPortalController(out var service);
            ConfigurarController(controller, Roles.Productor);
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(
                    new List<PortalProductorCampaniaDto>()));

            var result = await controller.MiPortal();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<PortalProductorVM>(view.Model);
            Assert.Empty(vm.Campanias);
            Assert.Null(vm.IdCampaniaSeleccionada);
            Assert.Null(vm.Portal);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
            Assert.Contains("noindex", controller.Response.Headers["X-Robots-Tag"].ToString());
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());
            service.Verify(s => s.ObtenerMiPortalAsync(It.IsAny<int>(), It.IsAny<int?>()), Times.Never);
        }

        [Fact]
        public async Task MiPortal_FallaAlListarOAlObtener_Devuelve500SinDetalle()
        {
            var controller = CrearPortalController(out var service);
            ConfigurarController(controller, Roles.Lectura);
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.Failure(
                    "detalle interno", "DATABASE_ERROR"));

            var result = await controller.MiPortal();

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var body = Assert.IsType<GenericResponse<PortalPublicoDto>>(obj.Value);
            Assert.False(body.Success);
            Assert.Equal("No se pudieron cargar las campañas del portal.", body.Message);
            Assert.DoesNotContain("detalle interno", body.Message);

            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(
                    new List<PortalProductorCampaniaDto> { new() { Id = 1, Nombre = "Campaña A" } }));
            service.Setup(s => s.ObtenerMiPortalAsync(1, null))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.Failure("detalle interno", "DATABASE_ERROR"));

            var resultPortal = await controller.MiPortal();

            var objPortal = Assert.IsType<ObjectResult>(resultPortal);
            Assert.Equal(StatusCodes.Status500InternalServerError, objPortal.StatusCode);
            var bodyPortal = Assert.IsType<GenericResponse<PortalPublicoDto>>(objPortal.Value);
            Assert.Equal("No se pudo cargar el portal.", bodyPortal.Message);
            Assert.DoesNotContain("detalle interno", bodyPortal.Message);
        }

        [Fact]
        public async Task MiPortal_ExcepcionInesperada_Devuelve500YNoPropagaDetalle()
        {
            var controller = CrearPortalController(out var service);
            ConfigurarController(controller, Roles.Productor);
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await controller.MiPortal();

            var obj = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var body = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.False(body.Success);
            Assert.Equal("No se pudo cargar el portal del productor.", body.Message);
            Assert.DoesNotContain("detalle interno", body.Message);
        }

        [Fact]
        public async Task DescargarMiPortal_FallaONotFoundOExcepcion_MapeaStatusYHeaders()
        {
            var controller = CrearPortalController(out var service);
            ConfigurarController(controller, Roles.Productor);
            service.Setup(s => s.ObtenerPdfMiPortalAsync(1))
                .ReturnsAsync(OperationResult<byte[]>.Failure("no disponible", "NOT_FOUND"));
            Assert.IsType<NotFoundResult>(await controller.DescargarMiPortal(1));

            service.Setup(s => s.ObtenerPdfMiPortalAsync(2))
                .ReturnsAsync(OperationResult<byte[]>.Failure("detalle interno", "DATABASE_ERROR"));
            var error = await controller.DescargarMiPortal(2);
            var obj = Assert.IsType<ObjectResult>(error);
            Assert.Equal(StatusCodes.Status500InternalServerError, obj.StatusCode);
            var body = Assert.IsType<GenericResponse<object>>(obj.Value);
            Assert.Equal("No se pudo descargar el PDF del portal.", body.Message);
            Assert.DoesNotContain("detalle interno", body.Message);

            service.Setup(s => s.ObtenerPdfMiPortalAsync(3))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var ex = await controller.DescargarMiPortal(3);
            var objEx = Assert.IsType<ObjectResult>(ex);
            Assert.Equal(StatusCodes.Status500InternalServerError, objEx.StatusCode);
            Assert.Equal("No se pudo descargar el PDF del portal.",
                Assert.IsType<GenericResponse<object>>(objEx.Value).Message);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
            Assert.Contains("noindex", controller.Response.Headers["X-Robots-Tag"].ToString());
        }

        [Fact]
        public void PortalController_MarcaMetodosConPermiteLecturaAcotada()
        {
            var tipo = typeof(PortalController);
            Assert.NotNull(tipo.GetMethod(nameof(PortalController.MiPortal))!
                .GetCustomAttribute<PermiteLecturaAcotadaAttribute>());
            Assert.NotNull(tipo.GetMethod(nameof(PortalController.DescargarMiPortal))!
                .GetCustomAttribute<PermiteLecturaAcotadaAttribute>());
        }

        // ============================================================
        // SoloLecturaAcotadaFilter ramas restantes
        // ============================================================

        private static ActionExecutingContext CrearContexto(
            Type tipoController,
            Roles? rol,
            bool autenticado = true,
            string? rolClaim = null,
            IList<object>? endpointMetadata = null,
            string? actionName = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "5"),
                new(ClaimTypes.Name, "usuario"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new(ClaimTypes.Role, rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : string.Empty))
            };
            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);
            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            };
            var descriptor = new ControllerActionDescriptor
            {
                ControllerName = tipoController.Name,
                ActionName = actionName ?? "Test",
                ControllerTypeInfo = tipoController.GetTypeInfo(),
                EndpointMetadata = endpointMetadata ?? new List<object>()
            };
            var actionContext = new ActionContext(
                httpContext,
                new Microsoft.AspNetCore.Routing.RouteData(),
                descriptor,
                new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary());
            return new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?>(),
                new DummyController());
        }

        private static async Task<bool> EjecutarFilterAsync(ActionExecutingContext context)
        {
            var filter = new SoloLecturaAcotadaFilter();
            var nextCalled = false;
            var executed = new ActionExecutedContext(context, new List<IFilterMetadata>(), context.Controller);
            await filter.OnActionExecutionAsync(context, () =>
            {
                nextCalled = true;
                return Task.FromResult(executed);
            });
            return nextCalled;
        }

        [Fact]
        public async Task Filter_NoAutenticadoPasaSinBloquear()
        {
            var context = CrearContexto(typeof(DummyController), Roles.Productor, autenticado: false);

            Assert.True(await EjecutarFilterAsync(context));
            Assert.Null(context.Result);
        }

        [Fact]
        public async Task Filter_SinRolOConRolInvalido_NoEsSoloLecturaPasaAlValidarDelController()
        {
            // El filtro solo restringe Productor/Lectura; un claim ausente o
            // invalido no se considera solo lectura y la validacion fail-closed
            // queda en BaseController/ValidarAutorizacion.
            var sinRol = CrearContexto(typeof(DummyController), null, rolClaim: null);
            Assert.True(await EjecutarFilterAsync(sinRol));
            Assert.Null(sinRol.Result);

            var rolInvalido = CrearContexto(typeof(DummyController), null, rolClaim: "99");
            Assert.True(await EjecutarFilterAsync(rolInvalido));
            Assert.Null(rolInvalido.Result);

            var rolInvalidoReal = CrearContexto(typeof(DummyController), null, rolClaim: "NoExiste");
            Assert.True(await EjecutarFilterAsync(rolInvalidoReal));
            Assert.Null(rolInvalidoReal.Result);
        }

        [Fact]
        public async Task Filter_PermiteLecturaAcotadaEnMetadataDeAccion_PermiteContinuar()
        {
            var context = CrearContexto(
                typeof(DummyAccionPermitidaController),
                Roles.Productor,
                endpointMetadata: new List<object> { new PermiteLecturaAcotadaAttribute() });

            Assert.True(await EjecutarFilterAsync(context));
            Assert.Null(context.Result);
        }

        [Fact]
        public async Task Filter_ControllerSinMarcaPeroAccionMarcada_UsaMetadataDeAccion()
        {
            var permitida = CrearContexto(typeof(DummyAccionPermitidaController), Roles.Lectura);
            permitida.ActionDescriptor.EndpointMetadata = new List<object> { new PermiteLecturaAcotadaAttribute() };
            Assert.True(await EjecutarFilterAsync(permitida));

            var normal = CrearContexto(typeof(DummyAccionPermitidaController), Roles.Lectura);
            Assert.False(await EjecutarFilterAsync(normal));
            Assert.IsType<StatusCodeResult>(normal.Result);
        }

        [Fact]
        public async Task Filter_AllowAnonymousConRolAcotado_PermiteContinuar()
        {
            var context = CrearContexto(
                typeof(DummyController),
                Roles.Lectura,
                endpointMetadata: new List<object> { new Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute() });

            Assert.True(await EjecutarFilterAsync(context));
            Assert.Null(context.Result);
        }

        [Fact]
        public async Task Filter_DummyPermitidoController_SiguePermitiendoRolAcotado()
        {
            var context = CrearContexto(typeof(DummyPermitidoController), Roles.Productor);
            Assert.True(await EjecutarFilterAsync(context));
            Assert.Null(context.Result);
        }

        [Fact]
        public async Task Filter_IdentityNulaOAusente_NoSeBloquea()
        {
            var context = CrearContexto(typeof(DummyController), Roles.Productor, autenticado: false);
            context.HttpContext.User = new ClaimsPrincipal();

            Assert.True(await EjecutarFilterAsync(context));
            Assert.Null(context.Result);
        }

        [Fact]
        public async Task Filter_ActionDescriptorNoEsControllerAction_ConRolAcotadoSinMarca_Devuelve403()
        {
            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.Role, ((int)Roles.Productor).ToString())
                }, "AgroFormAuth"))
            };
            var actionContext = new ActionContext(
                httpContext,
                new Microsoft.AspNetCore.Routing.RouteData(),
                new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor(),
                new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary());
            var context = new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?>(),
                new DummyController());

            Assert.False(await EjecutarFilterAsync(context));
            Assert.Equal(StatusCodes.Status403Forbidden,
                Assert.IsType<StatusCodeResult>(context.Result).StatusCode);
        }
    }
}
