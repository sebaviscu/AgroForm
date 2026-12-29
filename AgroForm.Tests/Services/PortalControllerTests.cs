using System.Reflection;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class PortalControllerTests
    {
        private readonly Mock<IPortalPublicoService> _service = new();

        private PortalController CrearController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var controller = new PortalController(_service.Object, Mock.Of<ILogger<PortalController>>());
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester")
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            var identity = autenticado ? new ClaimsIdentity(claims, "AgroFormAuth") : new ClaimsIdentity();
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(PortalController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static int StatusDe(IActionResult result) => result switch
        {
            NotFoundObjectResult n => n.StatusCode ?? 404,
            NotFoundResult => 404,
            BadRequestObjectResult b => b.StatusCode ?? 400,
            ObjectResult o => o.StatusCode ?? 0,
            _ => -1
        };

        private static CrearEnlacePortalDto CrearDto() => new()
        {
            Id = 5,
            Url = "https://app.test/Portal/Ver/token",
            Token = "token",
            FechaExpiracion = DateTime.Now.AddDays(30),
            DiasVigencia = 30
        };

        [Fact]
        public void Controller_TieneAtributosYVerbos()
        {
            var authorize = typeof(PortalController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>().ToList();
            Assert.NotEmpty(authorize);
            Assert.All(authorize, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
            var routes = typeof(PortalController).GetCustomAttributes(typeof(RouteAttribute), inherit: true)
                .Cast<RouteAttribute>().ToList();
            Assert.Contains(routes, r => r.Template == "[controller]/[action]");

            Assert.NotNull(typeof(PortalController).GetMethod(nameof(PortalController.Index))!.GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(typeof(PortalController).GetMethod(nameof(PortalController.Listar))!.GetCustomAttribute<HttpGetAttribute>());
            foreach (var accion in new[] { nameof(PortalController.Crear), nameof(PortalController.Revocar) })
            {
                var metodo = typeof(PortalController).GetMethod(accion)!;
                Assert.NotNull(metodo.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }

            foreach (var accion in new[] { nameof(PortalController.Ver), nameof(PortalController.Descargar) })
            {
                var metodo = typeof(PortalController).GetMethod(accion)!;
                var get = metodo.GetCustomAttribute<HttpGetAttribute>();
                Assert.NotNull(get);
                Assert.Contains($"/Portal/", get!.Template);
                Assert.Contains("{token}", get.Template);
                Assert.NotNull(metodo.GetCustomAttribute<AllowAnonymousAttribute>());
                Assert.Equal(RateLimitPolicies.Portal, metodo.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName);
            }
        }

        [Fact]
        public void Index_ExigeAdministradorYDevuelveVista()
        {
            Assert.IsType<ViewResult>(CrearController(Roles.Administrador).Index());
            Assert.IsType<ViewResult>(CrearController(Roles.SuperAdmin).Index());
            Assert.Throws<AccessViolationException>(() => CrearController(Roles.Operador).Index());
            Assert.Throws<AccessViolationException>(() => CrearController(null, autenticado: false).Index());
        }

        [Fact]
        public async Task Listar_ExitoErrorExcepcionYRol()
        {
            _service.Setup(s => s.ListarAsync(null))
                .ReturnsAsync(OperationResult<List<EnlacePortalItemDto>>.SuccessResult(new List<EnlacePortalItemDto>()));
            var controller = CrearController();
            var ok = await controller.Listar();
            Assert.IsType<OkObjectResult>(ok);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"]);

            _service.Setup(s => s.ListarAsync(null))
                .ReturnsAsync(OperationResult<List<EnlacePortalItemDto>>.SuccessResult(null!));
            var nullData = await CrearController().Listar();
            var nullBody = Assert.IsType<GenericResponse<EnlacePortalItemDto>>(
                Assert.IsType<OkObjectResult>(nullData).Value);
            Assert.Empty(nullBody.ListObject!);

            _service.Setup(s => s.ListarAsync(1))
                .ReturnsAsync(OperationResult<List<EnlacePortalItemDto>>.Failure(null!, "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.Listar(1));

            _service.Setup(s => s.ListarAsync(1))
                .ReturnsAsync(OperationResult<List<EnlacePortalItemDto>>.Failure("Error", "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.Listar(1));

            _service.Setup(s => s.ListarAsync(2)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await controller.Listar(2)));

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Listar());
        }

        [Fact]
        public async Task Crear_ExitoErroresExcepcionYRol()
        {
            _service.Setup(s => s.CrearAsync(1, 2, 7, null))
                .ReturnsAsync(OperationResult<CrearEnlacePortalDto>.SuccessResult(CrearDto()));
            var controller = CrearController();
            var ok = Assert.IsType<OkObjectResult>(
                await controller.Crear(new CrearEnlacePortalRequest { IdCampania = 1, IdCampo = 2, DiasVigencia = 7 }));
            var body = Assert.IsType<GenericResponse<CrearEnlacePortalDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Enlace del portal creado correctamente.", body.Message);
            Assert.Equal(5, body.Object!.Id);
            Assert.Equal("https://app.test/Portal/Ver/token", body.Object.Url);
            Assert.Equal("token", body.Object.Token);
            Assert.Equal(30, body.Object.DiasVigencia);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"]);
            _service.Verify(s => s.CrearAsync(1, 2, 7, null), Times.Once);

            var requestNulo = Assert.IsType<BadRequestObjectResult>(await controller.Crear(null));
            var requestNuloBody = Assert.IsType<GenericResponse<CrearEnlacePortalDto>>(requestNulo.Value);
            Assert.False(requestNuloBody.Success);
            Assert.Equal("Los datos del enlace son inválidos.", requestNuloBody.Message);

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("VALIDATION_ERROR", 400), ("CONFIGURATION_ERROR", 503), ("OTRO", 400)
            })
            {
                _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), null))
                    .ReturnsAsync(OperationResult<CrearEnlacePortalDto>.Failure("Error", code));
                var error = await controller.Crear(new CrearEnlacePortalRequest());
                Assert.Equal(expected, StatusDe(error));
                var errorBody = Assert.IsType<GenericResponse<CrearEnlacePortalDto>>(
                    Assert.IsAssignableFrom<ObjectResult>(error).Value);
                Assert.False(errorBody.Success);
                Assert.Equal("Error", errorBody.Message);
            }

            _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), null))
                .ReturnsAsync(OperationResult<CrearEnlacePortalDto>.Failure(null!, "OTRO"));
            var sinMensaje = await controller.Crear(new CrearEnlacePortalRequest());
            Assert.Equal(400, StatusDe(sinMensaje));
            var sinMensajeBody = Assert.IsType<GenericResponse<CrearEnlacePortalDto>>(
                Assert.IsAssignableFrom<ObjectResult>(sinMensaje).Value);
            Assert.False(sinMensajeBody.Success);
            Assert.Equal("Error en el enlace del portal.", sinMensajeBody.Message);
            _service.Setup(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), null))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var exception = await controller.Crear(new CrearEnlacePortalRequest());
            Assert.Equal(500, StatusDe(exception));
            var exceptionBody = Assert.IsType<GenericResponse<object>>(
                Assert.IsAssignableFrom<ObjectResult>(exception).Value);
            Assert.False(exceptionBody.Success);
            Assert.Equal("No se pudo crear el enlace del portal.", exceptionBody.Message);

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Crear(new CrearEnlacePortalRequest()));
            _service.Verify(s => s.CrearAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<int?>(), null), Times.Exactly(7));
        }

        [Fact]
        public async Task Revocar_ExitoErroresExcepcionYRol()
        {
            _service.Setup(s => s.RevocarAsync(1)).ReturnsAsync(OperationResult.SuccessResult());
            var controller = CrearController();
            var ok = Assert.IsType<OkObjectResult>(await controller.Revocar(new RevocarEnlacePortalRequest { Id = 1 }));
            var body = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(body.Success);
            Assert.Equal("Enlace del portal revocado correctamente.", body.Message);
            Assert.Null(body.Object);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"]);
            _service.Verify(s => s.RevocarAsync(1), Times.Once);

            var requestNulo = Assert.IsType<BadRequestObjectResult>(await controller.Revocar(null));
            var requestNuloBody = Assert.IsType<GenericResponse<object>>(requestNulo.Value);
            Assert.False(requestNuloBody.Success);
            Assert.Equal("Los datos del enlace son inválidos.", requestNuloBody.Message);

            foreach (var (code, expected) in new[]
            {
                ("NOT_FOUND", 404), ("VALIDATION_ERROR", 400), ("OTRO", 400)
            })
            {
                _service.Setup(s => s.RevocarAsync(It.IsAny<int>()))
                    .ReturnsAsync(OperationResult.Failure("Error", code));
                var error = await controller.Revocar(new RevocarEnlacePortalRequest { Id = 2 });
                Assert.Equal(expected, StatusDe(error));
                var errorBody = Assert.IsType<GenericResponse<object>>(
                    Assert.IsAssignableFrom<ObjectResult>(error).Value);
                Assert.False(errorBody.Success);
                Assert.Equal("Error", errorBody.Message);
            }

            _service.Setup(s => s.RevocarAsync(It.IsAny<int>())).ThrowsAsync(new InvalidOperationException("boom"));
            var exception = await controller.Revocar(new RevocarEnlacePortalRequest { Id = 3 });
            Assert.Equal(500, StatusDe(exception));
            var exceptionBody = Assert.IsType<GenericResponse<object>>(
                Assert.IsAssignableFrom<ObjectResult>(exception).Value);
            Assert.False(exceptionBody.Success);
            Assert.Equal("No se pudo revocar el enlace del portal.", exceptionBody.Message);

            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController(Roles.Operador).Revocar(new RevocarEnlacePortalRequest()));
            _service.Verify(s => s.RevocarAsync(It.IsAny<int>()), Times.Exactly(5));
        }

        [Fact]
        public async Task Ver_ExitoHeadersNotFoundErrorExcepcionYAccessViolation()
        {
            _service.Setup(s => s.ObtenerPublicoAsync("token"))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.SuccessResult(new PortalPublicoDto { Token = "token" }));
            var controller = CrearController();
            var view = await controller.Ver("token");
            Assert.IsType<ViewResult>(view);
            Assert.Equal("noindex, nofollow", controller.Response.Headers["X-Robots-Tag"]);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"]);
            Assert.Equal("no-referrer", controller.Response.Headers["Referrer-Policy"]);

            _service.Setup(s => s.ObtenerPublicoAsync("no"))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.Failure("No", "NOT_FOUND"));
            Assert.IsType<NotFoundResult>(await CrearController().Ver("no"));

            _service.Setup(s => s.ObtenerPublicoAsync("error"))
                .ReturnsAsync(OperationResult<PortalPublicoDto>.Failure("Error", "DATABASE_ERROR"));
            Assert.Equal(500, StatusDe(await CrearController().Ver("error")));

            _service.Setup(s => s.ObtenerPublicoAsync("boom")).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Ver("boom")));

            _service.Setup(s => s.ObtenerPublicoAsync("denegado")).ThrowsAsync(new AccessViolationException("denegado"));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().Ver("denegado"));

            _service.Setup(s => s.ObtenerPublicoAsync("no-auth")).ThrowsAsync(new UnauthorizedAccessException("no auth"));
            var redirect = await CrearController().Ver("no-auth");
            var redirectResult = Assert.IsType<RedirectToActionResult>(redirect);
            Assert.Equal("Login", redirectResult.ActionName);
            Assert.Equal("Access", redirectResult.ControllerName);
        }

        [Fact]
        public async Task Descargar_ExitoHeadersNotFoundErrorExcepcionYAccessViolation()
        {
            _service.Setup(s => s.ObtenerPdfAsync("token"))
                .ReturnsAsync(OperationResult<byte[]>.SuccessResult(new byte[] { 1, 2, 3 }));
            var controller = CrearController();
            var file = await controller.Descargar("token");
            var fileResult = Assert.IsType<FileContentResult>(file);
            Assert.Equal("application/pdf", fileResult.ContentType);
            Assert.Equal("portal-campania.pdf", fileResult.FileDownloadName);
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"]);
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"]);

            _service.Setup(s => s.ObtenerPdfAsync("no"))
                .ReturnsAsync(OperationResult<byte[]>.Failure("No", "NOT_FOUND"));
            Assert.IsType<NotFoundResult>(await CrearController().Descargar("no"));

            _service.Setup(s => s.ObtenerPdfAsync("error"))
                .ReturnsAsync(OperationResult<byte[]>.Failure("Error", "DATABASE_ERROR"));
            Assert.Equal(500, StatusDe(await CrearController().Descargar("error")));

            _service.Setup(s => s.ObtenerPdfAsync("boom")).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearController().Descargar("boom")));

            _service.Setup(s => s.ObtenerPdfAsync("denegado")).ThrowsAsync(new AccessViolationException("denegado"));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearController().Descargar("denegado"));
        }
    }
}
