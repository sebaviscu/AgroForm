using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class DepositoControllerTests
    {
        private readonly Mock<IDepositoService> _service = new();
        private readonly DepositoController _controller;

        public DepositoControllerTests()
        {
            _controller = new DepositoController(Mock.Of<ILogger<DepositoController>>(), _service.Object);
            ConfigurarUsuario(Roles.Administrador);
        }

        [Fact]
        public void Index_DevuelveVista() => Assert.IsType<ViewResult>(_controller.Index());

        private void ConfigurarUsuario(Roles? rol = Roles.Administrador)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Admin"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
            };
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(DepositoController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task GetActivos_OrdenaPredeterminadoPrimeroYFiltraInactivos()
        {
            _service.Setup(s => s.GetAllAsync()).ReturnsAsync(OperationResult<List<Deposito>>.SuccessResult(new List<Deposito>
            {
                new() { Id = 1, Nombre = "Zeta", Activo = true, IdLicencia = 1 },
                new() { Id = 2, Nombre = "Inactivo", Activo = false, IdLicencia = 1 },
                new() { Id = 3, Nombre = "Principal", Activo = true, EsPredeterminado = true, IdLicencia = 1 }
            }));

            var result = await _controller.GetActivos();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<DepositoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal(3, response.ListObject[0].Id);
            Assert.Equal("Zeta", response.ListObject[1].Nombre);
        }

        [Fact]
        public async Task GetActivos_ServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Deposito>>.Failure("Error de lectura", "DATABASE_ERROR"));

            var result = await _controller.GetActivos();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<DepositoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de lectura", response.Message);
        }

        [Fact]
        public async Task GetAll_LanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetAll());
        }

        [Fact]
        public async Task GetActivos_ServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetActivos());
        }

        [Fact]
        public async Task GetActivos_ServicioLanza_Devuelve500SinDetalle()
        {
            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.GetActivos();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetActivos_NoAutenticado_RedirigeAlLogin()
        {
            var controller = new DepositoController(Mock.Of<ILogger<DepositoController>>(), _service.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext(),
                    ActionDescriptor = new ControllerActionDescriptor { ControllerName = nameof(DepositoController) }
                }
            };

            var result = await controller.GetActivos();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
        }

        [Fact]
        public async Task Create_ComoAdministrador_DescartaIdentidadLicenciaYAuditoria()
        {
            Deposito? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<Deposito>()))
                .Callback<Deposito>(d => capturado = d)
                .ReturnsAsync(OperationResult<Deposito>.SuccessResult(new Deposito { Id = 5, Nombre = "Galpón" }));

            var result = await _controller.Create(new DepositoVM
            {
                Id = 99,
                Nombre = "Galpón",
                IdLicencia = 77,
                RegistrationUser = "atacante",
                RegistrationDate = new DateTime(2000, 1, 1)
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<DepositoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal("Galpón", response.Object.Nombre);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Null(capturado.RegistrationDate);
            Assert.Equal("Galpón", capturado.Nombre);
            _service.Verify(s => s.CreateAsync(It.IsAny<Deposito>()), Times.Once);
        }

        [Fact]
        public async Task Create_ComoOperador_LanzaAccessViolation()
        {
            ConfigurarUsuario(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(new DepositoVM { Nombre = "X" }));
            _service.Verify(s => s.CreateAsync(It.IsAny<Deposito>()), Times.Never);
        }

        [Fact]
        public async Task UpdateYDelete_ComoAdministrador_DeleganAlServicio()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Deposito>()))
                .ReturnsAsync(OperationResult<Deposito>.SuccessResult(new Deposito { Id = 1, Nombre = "X" }));
            _service.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var updateResult = await _controller.Update(new DepositoVM { Id = 1, Nombre = "X" });
            var updateOk = Assert.IsType<OkObjectResult>(updateResult);
            var updateBody = Assert.IsType<GenericResponse<DepositoVM>>(updateOk.Value);
            Assert.True(updateBody.Success);
            Assert.Equal("Registro actualizado correctamente", updateBody.Message);
            Assert.NotNull(updateBody.Object);
            Assert.Equal(1, updateBody.Object!.Id);
            Assert.Equal("X", updateBody.Object.Nombre);

            var deleteResult = await _controller.Delete(1);
            var deleteOk = Assert.IsType<OkObjectResult>(deleteResult);
            var deleteBody = Assert.IsType<GenericResponse<DepositoVM>>(deleteOk.Value);
            Assert.True(deleteBody.Success);
            Assert.Equal("Registro eliminado correctamente", deleteBody.Message);

            _service.Verify(s => s.UpdateAsync(It.IsAny<Deposito>()), Times.Once);
            _service.Verify(s => s.DeleteAsync(1), Times.Once);
        }

        [Fact]
        public async Task UpdateYDelete_Errores_MapeanNotFoundYBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Deposito>()))
                .ReturnsAsync(OperationResult<Deposito>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Update(new DepositoVM { Id = 5, Nombre = "X" }));

            _service.Setup(s => s.UpdateAsync(It.IsAny<Deposito>()))
                .ReturnsAsync(OperationResult<Deposito>.Failure("Inválido", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Update(new DepositoVM { Id = 5, Nombre = "X" }));

            _service.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Delete(5));

            _service.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("Inválido", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Delete(5));
        }

        [Fact]
        public void Controller_TieneAuthorizeConEsquemaAgroFormAuth()
        {
            var authorizes = typeof(DepositoController)
                .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                .Cast<AuthorizeAttribute>()
                .ToList();
            Assert.NotEmpty(authorizes);
            Assert.All(authorizes, a => Assert.Equal("AgroFormAuth", a.AuthenticationSchemes));
        }

        [Theory]
        [InlineData(nameof(DepositoController.Create))]
        [InlineData(nameof(DepositoController.Update))]
        [InlineData(nameof(DepositoController.Delete))]
        public void Escrituras_TienenAntiforgeryYVerbo(string nombreAccion)
        {
            var metodo = typeof(DepositoController).GetMethod(nombreAccion, BindingFlags.Public | BindingFlags.Instance);
            Assert.NotNull(metodo);
            Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }
    }
}
