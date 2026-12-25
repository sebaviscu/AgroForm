using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class RegistroControllerCoverageTests
    {
        private readonly Mock<IRegistroService> _service = new();
        private readonly MemoryCache _cache = new(new MemoryCacheOptions());
        private readonly RegistroController _controller;

        public RegistroControllerCoverageTests()
        {
            _controller = NuevoControlador();
        }

        private RegistroController NuevoControlador()
        {
            var controller = new RegistroController(
                _service.Object,
                _cache,
                NullLogger<RegistroController>.Instance);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            };
            return controller;
        }

        private static RegistroVM ModeloValido() => new()
        {
            Nombre = "Juan Pérez",
            Email = "juan@example.com",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            RazonSocial = "Estancia La Esperanza",
            Telefono = "+5493410000000",
            AceptaTerminos = true
        };

        [Fact]
        public void Registro_Get_Anonimo_DevuelveVistaConModeloRegistroVM()
        {
            var result = _controller.Registro();

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Null(viewResult.ViewName);
            Assert.IsType<RegistroVM>(viewResult.Model);
        }

        [Fact]
        public void Registro_Get_Autenticado_RedirigeAIndexDeHome()
        {
            _controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "testuser") }, "AgroFormAuth"));

            var result = _controller.Registro();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal("Home", redirect.ControllerName);
        }

        [Fact]
        public async Task Registro_Post_ModelStateInvalido_NoLlamaAlServicioYDevuelveVista()
        {
            var model = ModeloValido();
            _controller.ModelState.AddModelError(nameof(RegistroVM.Email), "Ingresá tu email.");

            var result = await _controller.Registro(model);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Null(viewResult.ViewName);
            Assert.Same(model, viewResult.Model);
            Assert.False(_controller.ModelState.IsValid);
            _service.Verify(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()), Times.Never);
        }

        [Fact]
        public async Task Registro_Post_Exitoso_MapeaRequestYDevuelveVistaRegistroEnviado()
        {
            RegistroUsuarioRequest? capturado = null;
            _service
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .Callback<RegistroUsuarioRequest>(r => capturado = r)
                .ReturnsAsync(OperationResult.SuccessResult());
            var model = ModeloValido();
            model.Email = "  juan@example.com  ";

            var result = await _controller.Registro(model);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("RegistroEnviado", viewResult.ViewName);
            Assert.Equal("juan@example.com", viewResult.ViewData["Email"]);
            Assert.Equal(
                "Te enviamos un correo para activar tu cuenta. Revisá tu bandeja de entrada y seguí el enlace.",
                viewResult.ViewData["Mensaje"]);
            Assert.Null(viewResult.ViewData["Error"]);
            Assert.NotNull(capturado);
            Assert.Equal(model.Nombre, capturado!.Nombre);
            Assert.Equal(model.Email, capturado.Email);
            Assert.Equal(model.Password, capturado.Password);
            Assert.Equal(model.RazonSocial, capturado.RazonSocial);
            Assert.Equal(model.Telefono, capturado.Telefono);
            Assert.Equal(model.AceptaTerminos, capturado.AceptaTerminos);
        }

        [Fact]
        public async Task Registro_Post_EmailDuplicado_DevuelveVistaGenericaSinErrorNiModelState()
        {
            _service
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .ReturnsAsync(OperationResult.Failure("El email ya está registrado.", "EMAIL_ALREADY_EXISTS"));
            var model = ModeloValido();
            model.Email = "  JUAN@Example.COM  ";

            var result = await _controller.Registro(model);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("RegistroEnviado", viewResult.ViewName);
            Assert.Equal("JUAN@Example.COM", viewResult.ViewData["Email"]);
            Assert.Equal(
                "Te enviamos un correo para activar tu cuenta. Revisá tu bandeja de entrada y seguí el enlace.",
                viewResult.ViewData["Mensaje"]);
            Assert.Null(viewResult.ViewData["Error"]);
            Assert.True(_controller.ModelState.IsValid);
        }

        [Fact]
        public async Task Registro_Post_ValidationError_AgregaErrorAlModelStateYDevuelveVista()
        {
            const string mensaje = "La contraseña debe tener al menos 8 caracteres.";
            _service
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .ReturnsAsync(OperationResult.Failure(mensaje, "VALIDATION_ERROR"));
            var model = ModeloValido();

            var result = await _controller.Registro(model);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Null(viewResult.ViewName);
            Assert.Same(model, viewResult.Model);
            Assert.False(_controller.ModelState.IsValid);
            Assert.Contains(
                _controller.ModelState.Values.SelectMany(v => v.Errors),
                e => e.ErrorMessage == mensaje);
            Assert.Null(viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task Registro_Post_DatabaseError_AgregaViewBagErrorYDevuelveVista()
        {
            const string mensaje = "No se pudo completar la operación. Intentá nuevamente más tarde.";
            _service
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .ReturnsAsync(OperationResult.Failure(mensaje, "DATABASE_ERROR"));
            var model = ModeloValido();

            var result = await _controller.Registro(model);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Null(viewResult.ViewName);
            Assert.Same(model, viewResult.Model);
            Assert.Equal(mensaje, viewResult.ViewData["Error"]);
            Assert.True(_controller.ModelState.IsValid);
        }

        [Fact]
        public async Task Registro_Post_ExcepcionDelServicio_DevuelveVistaConErrorSinPropagar()
        {
            _service
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var model = ModeloValido();

            var result = await _controller.Registro(model);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Null(viewResult.ViewName);
            Assert.Same(model, viewResult.Model);
            Assert.Equal(
                "No se pudo completar el registro. Intentá nuevamente más tarde.",
                viewResult.ViewData["Error"]);
            Assert.True(_controller.ModelState.IsValid);
        }

        [Fact]
        public void Activar_Get_TokenValido_DevuelveVistaConTokenYSinError()
        {
            var result = _controller.Activar("token-123");

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("token-123", viewResult.ViewData["Token"]);
            Assert.Null(viewResult.ViewData["Error"]);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Activar_Get_TokenNuloOVacio_DevuelveErrorConTokenVacio(string? token)
        {
            var result = _controller.Activar(token);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal(token ?? string.Empty, viewResult.ViewData["Token"]);
            Assert.Equal(
                "El enlace de activación no es válido o expiró.",
                viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task ConfirmarActivacion_Exitosa_RedirigeALoginConActivada1()
        {
            _service
                .Setup(s => s.ActivarCuentaAsync("token-valido"))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.ConfirmarActivacion("token-valido");

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            Assert.Equal("1", redirect.RouteValues!["activada"]);
            _service.Verify(s => s.ActivarCuentaAsync("token-valido"), Times.Once);
        }

        [Fact]
        public async Task ConfirmarActivacion_Fallida_DevuelveVistaActivarConErrorYToken()
        {
            const string mensaje = "El enlace de activación expiró. Pedí un reenvío.";
            _service
                .Setup(s => s.ActivarCuentaAsync("token-vencido"))
                .ReturnsAsync(OperationResult.Failure(mensaje, "EXPIRED_TOKEN"));

            var result = await _controller.ConfirmarActivacion("token-vencido");

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Activar", viewResult.ViewName);
            Assert.Equal("token-vencido", viewResult.ViewData["Token"]);
            Assert.Equal(mensaje, viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task ConfirmarActivacion_FallidaSinToken_UsaTokenVacioEnLaVista()
        {
            _service
                .Setup(s => s.ActivarCuentaAsync(null))
                .ReturnsAsync(OperationResult.Failure("El enlace no es válido.", "INVALID_TOKEN"));

            var result = await _controller.ConfirmarActivacion(null);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Activar", viewResult.ViewName);
            Assert.Equal(string.Empty, viewResult.ViewData["Token"]);
            Assert.Equal("El enlace no es válido.", viewResult.ViewData["Error"]);
        }

        [Fact]
        public async Task ConfirmarActivacion_Excepcion_DevuelveVistaActivarConErrorGenericoYToken()
        {
            _service
                .Setup(s => s.ActivarCuentaAsync("token-boom"))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.ConfirmarActivacion("token-boom");

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Activar", viewResult.ViewName);
            Assert.Equal("token-boom", viewResult.ViewData["Token"]);
            Assert.Equal(
                "No se pudo activar la cuenta. Intentá nuevamente más tarde.",
                viewResult.ViewData["Error"]);
        }

        [Fact]
        public void ReenviarActivacion_Get_DevuelveVista()
        {
            var result = _controller.ReenviarActivacion();

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Null(viewResult.ViewName);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ReenviarActivacion_Post_EmailNuloOVacio_DevuelveErrorSinLlamarAlServicio(string? email)
        {
            var result = await _controller.ReenviarActivacion(email);

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal(string.Empty, viewResult.ViewData["Email"]);
            Assert.Equal("Ingresá tu email.", viewResult.ViewData["Error"]);
            Assert.Null(viewResult.ViewData["Success"]);
            _service.Verify(s => s.ReenviarActivacionAsync(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task ReenviarActivacion_Post_Exito_DevuelveMensajeGenericoYRespetaCooldownConEmailNormalizado()
        {
            _service
                .Setup(s => s.ReenviarActivacionAsync(It.IsAny<string>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            var primero = await NuevoControlador().ReenviarActivacion("  Juan@Example.COM  ");
            var segundo = await NuevoControlador().ReenviarActivacion("juan@example.com");
            var otro = await NuevoControlador().ReenviarActivacion("  OTRO@Example.COM  ");

            var view1 = Assert.IsType<ViewResult>(primero);
            var view2 = Assert.IsType<ViewResult>(segundo);
            var view3 = Assert.IsType<ViewResult>(otro);
            const string mensajeGenerico =
                "Si el correo está registrado y pendiente de activación, te enviamos un nuevo enlace.";
            Assert.Equal(mensajeGenerico, view1.ViewData["Success"]);
            Assert.Equal("juan@example.com", view1.ViewData["Email"]);
            Assert.Null(view1.ViewData["Error"]);
            Assert.Equal(mensajeGenerico, view2.ViewData["Success"]);
            Assert.Equal(mensajeGenerico, view3.ViewData["Success"]);
            Assert.Equal("otro@example.com", view3.ViewData["Email"]);

            _service.Verify(s => s.ReenviarActivacionAsync("juan@example.com"), Times.Once);
            _service.Verify(s => s.ReenviarActivacionAsync("otro@example.com"), Times.Once);
            _service.Verify(s => s.ReenviarActivacionAsync(It.IsAny<string>()), Times.Exactly(2));
        }

        [Fact]
        public async Task ReenviarActivacion_Post_Excepcion_DevuelveErrorGenericoYEmailNormalizado()
        {
            _service
                .Setup(s => s.ReenviarActivacionAsync("juan@example.com"))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.ReenviarActivacion("  Juan@Example.COM  ");

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("juan@example.com", viewResult.ViewData["Email"]);
            Assert.Equal(
                "No se pudo procesar la solicitud. Intentá nuevamente más tarde.",
                viewResult.ViewData["Error"]);
            Assert.Null(viewResult.ViewData["Success"]);
            _service.Verify(s => s.ReenviarActivacionAsync("juan@example.com"), Times.Once);
        }
    }

    public class RegistroControllerCoverageTestsAccessLogin
    {
        private static AccessController CrearController(string queryString)
        {
            var controller = new AccessController(
                NullLogger<AccessController>.Instance,
                Mock.Of<IUsuarioService>(),
                Mock.Of<ICampaniaService>(),
                Mock.Of<ILicenciaService>(),
                Mock.Of<IUserContext>(),
                Mock.Of<IWebHostEnvironment>(),
                new MemoryCache(new MemoryCacheOptions()),
                new AgroForm.Model.Tenancy.TenantScopeAccessor());

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity())
            };
            httpContext.Request.QueryString = new QueryString(queryString);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            };
            return controller;
        }

        [Theory]
        [InlineData("", null)]
        [InlineData("?activada=1", "¡Cuenta activada! Ya podés iniciar sesión.")]
        [InlineData("?reenviado=1", "Si el correo está registrado y pendiente de activación, te enviamos un nuevo enlace.")]
        [InlineData("?activada=1&reenviado=1", "¡Cuenta activada! Ya podés iniciar sesión.")]
        public async Task Login_Get_QueryDeResultado_MuestraElMensajeCorrespondiente(string query, string? mensajeEsperado)
        {
            var controller = CrearController(query);

            var result = await controller.Login();

            var viewResult = Assert.IsType<ViewResult>(result);
            if (mensajeEsperado == null)
                Assert.Null(viewResult.ViewData["Success"]);
            else
                Assert.Equal(mensajeEsperado, viewResult.ViewData["Success"]);
        }
    }
}
