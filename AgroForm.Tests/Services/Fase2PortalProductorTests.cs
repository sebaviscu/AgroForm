using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Filters;
using AgroForm.Web.Models;
using Microsoft.AspNetCore.Authorization;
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
    public class Fase2PortalProductorTests
    {
        private sealed class DummyController : Controller
        {
        }

        [PermiteLecturaAcotada]
        private sealed class DummyPermitidoController : Controller
        {
        }

        private static ActionExecutingContext CrearContexto(
            Type tipoController,
            Roles rol,
            IList<object>? endpointMetadata = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "5"),
                new(ClaimTypes.Name, "productor"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("ClienteAsesor", "10"),
                new(ClaimTypes.Role, ((int)rol).ToString())
            };
            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
            };
            var descriptor = new ControllerActionDescriptor
            {
                ControllerName = tipoController.Name,
                ActionName = "Test",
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
        public async Task Filter_ProductorSinMarca_Devuelve403()
        {
            var context = CrearContexto(typeof(DummyController), Roles.Productor);

            var next = await EjecutarFilterAsync(context);

            Assert.False(next);
            var status = Assert.IsType<StatusCodeResult>(context.Result);
            Assert.Equal(StatusCodes.Status403Forbidden, status.StatusCode);
        }

        [Fact]
        public async Task Filter_ProductorConMarcaOAllowAnonymous_PermiteContinuar()
        {
            var permitido = CrearContexto(
                typeof(DummyPermitidoController),
                Roles.Lectura);
            Assert.True(await EjecutarFilterAsync(permitido));
            Assert.Null(permitido.Result);

            var anonimo = CrearContexto(
                typeof(DummyController),
                Roles.Productor,
                new List<object> { new AllowAnonymousAttribute() });
            Assert.True(await EjecutarFilterAsync(anonimo));
            Assert.Null(anonimo.Result);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.Contador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Filter_RolesNoAcotados_NoSeBloquean(Roles rol)
        {
            var context = CrearContexto(typeof(DummyController), rol);

            Assert.True(await EjecutarFilterAsync(context));
            Assert.Null(context.Result);
        }

        private static void ConfigurarController(Controller controller, Roles rol, int? idCliente = 10)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "5"),
                new(ClaimTypes.Name, "usuario"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString()),
                new(ClaimTypes.Role, ((int)rol).ToString())
            };
            if (idCliente.HasValue)
                claims.Add(new Claim("ClienteAsesor", idCliente.Value.ToString()));

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
            };
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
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
        public async Task MiPortal_ProductorA_CargaSoloSuPortalYAplicaHeaders()
        {
            var controller = CrearPortalController(out var service);
            ConfigurarController(controller, Roles.Productor);
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(new List<PortalProductorCampaniaDto>
                {
                    new() { Id = 1, Nombre = "Campaña A", Estado = "En Curso", CantidadLotes = 1 }
                }));
            service.Setup(s => s.ObtenerMiPortalAsync(1, null))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.SuccessResult(new PortalPublicoDto
                {
                    NombreCampania = "Campaña A",
                    EstadoCampania = "En Curso",
                    EsPortalAutenticado = true
                }));

            var result = await controller.MiPortal();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<PortalProductorVM>(view.Model);
            Assert.Equal(1, vm.IdCampaniaSeleccionada);
            Assert.NotNull(vm.Portal);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
            Assert.Contains("noindex", controller.Response.Headers["X-Robots-Tag"].ToString());
        }

        [Fact]
        public async Task MiPortal_Administrador_EsRechazadoYMiPortalCampaniaAjenaDevuelve404()
        {
            var adminController = CrearPortalController(out _);
            ConfigurarController(adminController, Roles.Administrador);
            await Assert.ThrowsAsync<AccessViolationException>(() => adminController.MiPortal());

            var controller = CrearPortalController(out var service);
            ConfigurarController(controller, Roles.Productor);
            service.Setup(s => s.ListarCampaniasProductorAsync())
                .ReturnsAsync(OperationResult<List<PortalProductorCampaniaDto>>.SuccessResult(new List<PortalProductorCampaniaDto>
                {
                    new() { Id = 1, Nombre = "Campaña A", Estado = "En Curso" }
                }));

            var result = await controller.MiPortal(idCampania: 99);

            Assert.IsType<NotFoundResult>(result);
        }

        [Fact]
        public async Task DescargarMiPortal_Productor_DevuelvePdfYApplicaHeaders()
        {
            var controller = CrearPortalController(out var service);
            ConfigurarController(controller, Roles.Lectura);
            service.Setup(s => s.ObtenerPdfMiPortalAsync(1))
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 0x25, 0x50, 0x44, 0x46 }));

            var result = await controller.DescargarMiPortal(1);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("application/pdf", file.ContentType);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
            Assert.Contains("noindex", controller.Response.Headers["X-Robots-Tag"].ToString());
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());
        }
    }
}
