using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class RegistroControllerEdgeCoverageTests
    {
        private readonly Mock<IRegistroService> _service = new();
        private readonly MemoryCache _cache = new(new MemoryCacheOptions());

        private RegistroController CrearController()
            => new(_service.Object, _cache, NullLogger<RegistroController>.Instance);

        [Fact]
        public async Task ReenviarActivacion_Post_ValidationError_MuestraErrorYNoActivaCooldown()
        {
            _service
                .Setup(s => s.ReenviarActivacionAsync("no-es-email"))
                .ReturnsAsync(OperationResult.Failure("Ingresá un email válido.", "VALIDATION_ERROR"));

            var primero = await CrearController().ReenviarActivacion("no-es-email");
            var segundo = await CrearController().ReenviarActivacion("no-es-email");

            var view1 = Assert.IsType<ViewResult>(primero);
            var view2 = Assert.IsType<ViewResult>(segundo);
            Assert.Equal("Ingresá un email válido.", view1.ViewData["Error"]);
            Assert.Null(view1.ViewData["Success"]);
            Assert.Equal("Ingresá un email válido.", view2.ViewData["Error"]);
            _service.Verify(s => s.ReenviarActivacionAsync("no-es-email"), Times.Exactly(2));
        }

        [Fact]
        public async Task ReenviarActivacion_Post_DatabaseError_MuestraErrorGenericoYNoActivaCooldown()
        {
            _service
                .Setup(s => s.ReenviarActivacionAsync("juan@example.com"))
                .ReturnsAsync(OperationResult.Failure("No se pudo completar la operación.", "DATABASE_ERROR"));

            var primero = await CrearController().ReenviarActivacion("juan@example.com");
            var segundo = await CrearController().ReenviarActivacion("juan@example.com");

            var view1 = Assert.IsType<ViewResult>(primero);
            var view2 = Assert.IsType<ViewResult>(segundo);
            Assert.Equal("No se pudo procesar la solicitud. Intentá nuevamente más tarde.", view1.ViewData["Error"]);
            Assert.Null(view1.ViewData["Success"]);
            Assert.Equal("No se pudo procesar la solicitud. Intentá nuevamente más tarde.", view2.ViewData["Error"]);
            _service.Verify(s => s.ReenviarActivacionAsync("juan@example.com"), Times.Exactly(2));
        }

        [Fact]
        public void Registro_GetConUsuarioSinIdentidad_DevuelveVista()
        {
            var controller = CrearController();
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal()
                }
            };

            var result = controller.Registro();

            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task ConfirmarActivacion_ExcepcionConTokenNulo_MuestraVistaActivarConTokenVacio()
        {
            _service
                .Setup(s => s.ActivarCuentaAsync(null))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await CrearController().ConfirmarActivacion(null);

            var view = Assert.IsType<ViewResult>(result);
            Assert.Equal("Activar", view.ViewName);
            Assert.Equal(string.Empty, view.ViewData["Token"]);
            Assert.Equal("No se pudo activar la cuenta. Intentá nuevamente más tarde.", view.ViewData["Error"]);
        }

        [Fact]
        public void ReenviarActivacion_GetSinRateLimit_PostConRateLimit()
        {
            var get = typeof(RegistroController).GetMethod(nameof(RegistroController.ReenviarActivacion), Type.EmptyTypes)!;
            var post = typeof(RegistroController).GetMethod(nameof(RegistroController.ReenviarActivacion),
                new[] { typeof(string) })!;

            Assert.Null(get.GetCustomAttributes(typeof(EnableRateLimitingAttribute), true).FirstOrDefault());
            Assert.NotNull(post.GetCustomAttributes(typeof(EnableRateLimitingAttribute), true).FirstOrDefault());
        }

        [Fact]
        public void RegistroVM_ModeloValido_PasaValidacionDeDataAnnotations()
        {
            var model = ModeloValido();
            var errores = Validar(model);
            Assert.Empty(errores);
        }

        [Fact]
        public void RegistroVM_ConfirmacionDistinta_FallaValidacion()
        {
            var model = ModeloValido();
            model.ConfirmPassword = "OtraPassword123!";
            Assert.Contains(Validar(model), e => e.ErrorMessage == "Las contraseñas no coinciden.");
        }

        [Fact]
        public void RegistroVM_SinAceptarTerminos_FallaValidacion()
        {
            var model = ModeloValido();
            model.AceptaTerminos = false;
            Assert.Contains(Validar(model), e => e.ErrorMessage == "Tenés que aceptar los términos y la política de privacidad.");
        }

        [Theory]
        [InlineData("no-es-email")]
        [InlineData("")]
        public void RegistroVM_EmailInvalido_FallaValidacion(string email)
        {
            var model = ModeloValido();
            model.Email = email;
            Assert.NotEmpty(Validar(model));
        }

        [Fact]
        public void RegistroVM_PasswordCorta_FallaValidacion()
        {
            var model = ModeloValido();
            model.Password = "corta";
            model.ConfirmPassword = "corta";
            Assert.Contains(Validar(model), e => e.ErrorMessage!.Contains("entre 8 y 128"));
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

        private static List<ValidationResult> Validar(RegistroVM model)
        {
            var context = new ValidationContext(model);
            var resultados = new List<ValidationResult>();
            Validator.TryValidateObject(model, context, resultados, validateAllProperties: true);
            return resultados;
        }
    }
}
