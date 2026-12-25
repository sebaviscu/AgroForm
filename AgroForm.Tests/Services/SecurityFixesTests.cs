using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using AgroForm.Business.Services;
using AgroForm.Web.Models;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SecurityFixesTests
    {
        // ============================================================
        // D: BaseController.OnActionExecuting devuelve 401 en AJAX
        // ============================================================
        [Fact]
        public void OnActionExecuting_AjaxRequestSinAutenticar_RetornaUnauthorized()
        {
            var controller = new TestController(Mock.Of<ILogger<TestController>>(), Mock.Of<IServiceBase<EntityBase>>());
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
            var actionContext = new ActionContext(httpContext, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
            var context = new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?>(), controller);
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

            controller.OnActionExecuting(context);

            Assert.IsType<UnauthorizedResult>(context.Result);
        }

        [Fact]
        public void OnActionExecuting_AjaxRequestAutenticado_NoEstableceResult()
        {
            var controller = new TestController(Mock.Of<ILogger<TestController>>(), Mock.Of<IServiceBase<EntityBase>>());
            var httpContext = new DefaultHttpContext();
            var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "test") }, "test");
            httpContext.User = new ClaimsPrincipal(identity);
            httpContext.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
            var actionContext = new ActionContext(httpContext, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
            var context = new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?>(), controller);
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

            controller.OnActionExecuting(context);

            Assert.Null(context.Result);
        }

        [Fact]
        public void OnActionExecuting_RequestNormalSinAutenticar_RedirigeALogin()
        {
            var controller = new TestController(Mock.Of<ILogger<TestController>>(), Mock.Of<IServiceBase<EntityBase>>());
            var httpContext = new DefaultHttpContext();
            var actionContext = new ActionContext(httpContext, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
            var context = new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?>(), controller);
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

            controller.OnActionExecuting(context);

            var redirectResult = Assert.IsType<RedirectToActionResult>(context.Result);
            Assert.Equal("Login", redirectResult.ActionName);
            Assert.Equal("Access", redirectResult.ControllerName);
        }

        // ============================================================
        // F: AccessController.GetUserProfile verifica ownership
        // ============================================================
        private (AccessController controller, ServiceCollection services) CreateAccessControllerForTest(
            Mock<ILogger<AccessController>>? mockLogger = null,
            Mock<IUsuarioService>? mockUserService = null,
            Mock<ILicenciaService>? mockLicenciaService = null,
            int userId = 1, Roles role = Roles.Operador)
        {
            mockLogger ??= new Mock<ILogger<AccessController>>();
            mockUserService ??= new Mock<IUsuarioService>();
            mockLicenciaService ??= new Mock<ILicenciaService>();
            var mockCampaniaService = new Mock<ICampaniaService>();
            var mockUserContext = new Mock<IUserContext>();
            var mockWebHostEnv = new Mock<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>();

            var controller = new AccessController(
                mockLogger.Object,
                mockUserService.Object,
                mockCampaniaService.Object,
                mockLicenciaService.Object,
                mockUserContext.Object,
                mockWebHostEnv.Object,
                new MemoryCache(new MemoryCacheOptions()),
                new AgroForm.Model.Tenancy.TenantScopeAccessor()
            );

            var httpContext = new DefaultHttpContext();
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Name, "testuser"),
                new Claim(ClaimTypes.Role, role.ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1"),
            }, "AgroFormAuth");
            httpContext.User = new ClaimsPrincipal(identity);

            var services = new ServiceCollection();
            services.AddSingleton(Mock.Of<Microsoft.AspNetCore.Authentication.IAuthenticationService>());
            services.AddLogging();
            services.AddMvc();
            services.AddSingleton<ITempDataDictionaryFactory, TempDataDictionaryFactory>();
            services.AddSingleton<Microsoft.AspNetCore.Mvc.Infrastructure.IActionContextAccessor>(
                new Microsoft.AspNetCore.Mvc.Infrastructure.ActionContextAccessor
                {
                    ActionContext = new ActionContext(httpContext, new Microsoft.AspNetCore.Routing.RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor())
                });
            httpContext.RequestServices = services.BuildServiceProvider();
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            controller.Url = Mock.Of<Microsoft.AspNetCore.Mvc.IUrlHelper>();

            return (controller, services);
        }

        [Fact]
        public async Task GetUserProfile_IdDiferente_RetornaError()
        {
            var mockLicenciaService = new Mock<ILicenciaService>();
            mockLicenciaService.Setup(x => x.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));

            var (controller, _) = CreateAccessControllerForTest(mockLicenciaService: mockLicenciaService, userId: 1);

            var result = await controller.GetUserProfile(id: 2);

            var jsonResult = Assert.IsType<JsonResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(jsonResult.Value);
            Assert.Contains("\"success\":false", json);
            Assert.Contains("No tienes permiso para ver este perfil", json);
        }

        [Fact]
        public async Task GetUserProfile_IdCoincide_RetornaPerfil()
        {
            var mockUserService = new Mock<IUsuarioService>();
            var usuario = new Usuario { Id = 1, Nombre = "Test", Email = "test@test.com", PhoneNumber = "123" };
            mockUserService.Setup(x => x.GetByIdAsync(1)).ReturnsAsync(OperationResult<Usuario>.SuccessResult(usuario));

            var mockLicenciaService = new Mock<ILicenciaService>();
            mockLicenciaService.Setup(x => x.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));

            var (controller, _) = CreateAccessControllerForTest(
                mockUserService: mockUserService,
                mockLicenciaService: mockLicenciaService,
                userId: 1);

            var result = await controller.GetUserProfile(id: 1);

            var jsonResult = Assert.IsType<JsonResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(jsonResult.Value);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("test@test.com", json);
        }

        // ============================================================
        // F2: UpdateUserProfile toma el id de claims, no del payload
        // ============================================================
        [Fact]
        public async Task UpdateUserProfile_IgnoraElIdDelPayload_UsaElDeClaims()
        {
            var mockUserService = new Mock<IUsuarioService>();
            mockUserService
                .Setup(x => x.UpdateUserProfileAsync(1, "Nuevo", "nuevo@test.com", "555"))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(
                    new Usuario { Id = 1, Nombre = "Nuevo", Email = "nuevo@test.com" }));

            var mockLicenciaService = new Mock<ILicenciaService>();
            mockLicenciaService.Setup(x => x.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = true }));

            var (controller, _) = CreateAccessControllerForTest(
                mockUserService: mockUserService,
                mockLicenciaService: mockLicenciaService,
                userId: 1);

            var payload = new UserProfileVM
            {
                Id = 999, // intento de IDOR: debe ignorarse
                Nombre = "Nuevo",
                Email = "nuevo@test.com",
                PhoneNumber = "555"
            };

            var result = await controller.UpdateUserProfile(payload);

            var jsonResult = Assert.IsType<JsonResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(jsonResult.Value);
            Assert.Contains("\"success\":true", json);
            mockUserService.Verify(
                x => x.UpdateUserProfileAsync(1, "Nuevo", "nuevo@test.com", "555"),
                Times.Once);
        }

        // ============================================================
        // H: ReporteController catch blocks registran ex en ILogger
        // ============================================================
        [Fact]
        public async Task ReporteController_CatchEnAplicaciones_LogeaError()
        {
            var mockLogger = new Mock<ILogger<ReporteController>>();
            var mockCampoService = new Mock<ICampoService>();
            mockCampoService.Setup(x => x.GetAllAsync()).ThrowsAsync(new InvalidOperationException("test error"));

            var controller = new ReporteController(
                mockLogger.Object,
                Mock.Of<ICierreCampaniaService>(),
                mockCampoService.Object,
                Mock.Of<IReportService>(),
                Mock.Of<ICampaniaService>(),
                Mock.Of<ICultivoService>(),
                Mock.Of<ILoteService>(),
                Mock.Of<ICatalogoService>(),
                Mock.Of<IPlanLicenciaService>()
            );

            var result = await controller.Aplicaciones();

            Assert.IsType<ViewResult>(result);
            mockLogger.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => true),
                    It.Is<InvalidOperationException>(ex => ex.Message == "test error"),
                    It.Is<Func<It.IsAnyType, Exception?, string>>((v, t) => true)),
                Times.Once);
        }

        // ============================================================
        // E: [ValidateAntiForgeryToken] presente en Create/Update/Delete
        // ============================================================
        [Fact]
        public void BaseController_Create_TieneValidateAntiForgeryToken()
        {
            var method = GetMethodFromGenericDefinition("Create");
            var attr = method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>();
            Assert.NotNull(attr);
        }

        [Fact]
        public void BaseController_Update_TieneValidateAntiForgeryToken()
        {
            var method = GetMethodFromGenericDefinition("Update");
            var attr = method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>();
            Assert.NotNull(attr);
        }

        [Fact]
        public void BaseController_Delete_TieneValidateAntiForgeryToken()
        {
            var method = GetMethodFromGenericDefinition("Delete");
            var attr = method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>();
            Assert.NotNull(attr);
        }

        private static MethodInfo GetMethodFromGenericDefinition(string methodName)
        {
            var methods = typeof(BaseController<,,>).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            var method = methods.FirstOrDefault(m => m.Name == methodName);
            Assert.NotNull(method);
            return method!;
        }
    }

    // Test controller que hereda de BaseController para probar OnActionExecuting
    public class TestController : BaseController<EntityBase, EntityBase, IServiceBase<EntityBase>>
    {
        public TestController(ILogger<TestController> logger, IServiceBase<EntityBase> service)
            : base(logger, service) { }
    }
}
