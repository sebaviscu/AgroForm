using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class RegistroControllerTests
    {
        private readonly Mock<IRegistroService> _mockService = new();
        private readonly MemoryCache _cache = new(new MemoryCacheOptions());
        private readonly RegistroController _controller;

        public RegistroControllerTests()
        {
            _controller = new RegistroController(
                _mockService.Object,
                _cache,
                NullLogger<RegistroController>.Instance);

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            };
        }

        private static RegistroVM ModeloValido() => new()
        {
            Nombre = "Juan Pérez",
            Email = "juan@example.com",
            Password = "Password123!",
            ConfirmPassword = "Password123!",
            RazonSocial = "Estancia La Esperanza",
            AceptaTerminos = true
        };

        [Fact]
        public async Task Registro_EmailDuplicado_MuestraMismaPantallaGenericaQueAltaNueva()
        {
            _mockService
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .ReturnsAsync(OperationResult.Failure("El email ya está registrado.", "EMAIL_ALREADY_EXISTS"));

            var result = await _controller.Registro(ModeloValido());

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("RegistroEnviado", viewResult.ViewName);
            Assert.Equal("juan@example.com", viewResult.ViewData["Email"]);
            Assert.NotNull(viewResult.ViewData["Mensaje"]);
        }

        [Fact]
        public async Task Registro_Exitoso_MuestraPantallaEnviado()
        {
            _mockService
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.Registro(ModeloValido());

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("RegistroEnviado", viewResult.ViewName);
        }

        [Fact]
        public async Task Registro_ValidationError_MuestraVistaConError()
        {
            _mockService
                .Setup(s => s.RegistrarAsync(It.IsAny<RegistroUsuarioRequest>()))
                .ReturnsAsync(OperationResult.Failure("La contraseña debe tener al menos 8 caracteres.", "VALIDATION_ERROR"));

            var result = await _controller.Registro(ModeloValido());

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Null(viewResult.ViewName);
            Assert.False(_controller.ModelState.IsValid);
            Assert.Contains(_controller.ModelState.Values.SelectMany(v => v.Errors),
                e => e.ErrorMessage.Contains("8 caracteres"));
        }

        [Fact]
        public async Task ConfirmarActivacion_Exitosa_RedirigeAlLoginConMensaje()
        {
            _mockService
                .Setup(s => s.ActivarCuentaAsync("token-valido"))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.ConfirmarActivacion("token-valido");

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            Assert.Equal("1", redirect.RouteValues!["activada"]);
        }

        [Fact]
        public async Task ConfirmarActivacion_Fallida_MuestraVistaActivarConError()
        {
            _mockService
                .Setup(s => s.ActivarCuentaAsync("token-vencido"))
                .ReturnsAsync(OperationResult.Failure("El enlace de activación expiró. Pedí un reenvío.", "EXPIRED_TOKEN"));

            var result = await _controller.ConfirmarActivacion("token-vencido");

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Activar", viewResult.ViewName);
            Assert.Contains("expiró", viewResult.ViewData["Error"]?.ToString());
            Assert.Equal("token-vencido", viewResult.ViewData["Token"]);
        }

        [Fact]
        public async Task ReenviarActivacion_EmailValido_MuestraMensajeGenericoYRespetaCooldown()
        {
            _mockService
                .Setup(s => s.ReenviarActivacionAsync(It.IsAny<string>()))
                .ReturnsAsync(OperationResult.SuccessResult());

            var primero = await _controller.ReenviarActivacion("juan@example.com");
            var segundo = await _controller.ReenviarActivacion("juan@example.com");

            var view1 = Assert.IsType<ViewResult>(primero);
            var view2 = Assert.IsType<ViewResult>(segundo);
            Assert.NotNull(view1.ViewData["Success"]);
            Assert.NotNull(view2.ViewData["Success"]);
            _mockService.Verify(s => s.ReenviarActivacionAsync("juan@example.com"), Times.Once);
        }

        [Fact]
        public async Task ReenviarActivacion_EmailVacio_MuestraErrorSinLlamarAlServicio()
        {
            var result = await _controller.ReenviarActivacion("  ");

            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Ingresá tu email.", viewResult.ViewData["Error"]);
            _mockService.Verify(s => s.ReenviarActivacionAsync(It.IsAny<string>()), Times.Never);
        }
    }
}
