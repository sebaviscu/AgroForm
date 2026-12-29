using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ProductoControllerTests
    {
        private readonly Mock<IProductoService> _service = new();
        private readonly ProductoController _controller;

        public ProductoControllerTests()
        {
            _controller = new ProductoController(Mock.Of<ILogger<ProductoController>>(), _service.Object);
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

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ProductoController),
                    ActionName = "Test"
                }
            };
        }

        private static Producto CrearProducto(int id = 1, bool activo = true) => new()
        {
            Id = id,
            Nombre = "Urea",
            Tipo = TipoProductoStockEnum.Fertilizante,
            Activo = activo,
            IdLicencia = 1,
            UnidadMedida = new UnidadMedida { Id = 1, Nombre = "Kg" },
            Catalogo = new Catalogo { Id = 1, Nombre = "Nutriente" }
        };

        [Fact]
        public async Task GetAll_MapeaNombresYFiltraPorServicio()
        {
            _service.Setup(s => s.GetAllAsync()).ReturnsAsync(OperationResult<List<Producto>>.SuccessResult(
                new List<Producto> { CrearProducto(1), CrearProducto(2, activo: false) }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ProductoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Equal("Kg", response.ListObject[0].UnidadMedidaNombre);
            Assert.Equal("Nutriente", response.ListObject[0].CatalogoNombre);
        }

        [Fact]
        public async Task GetAll_YGetById_ConNavegacionesNulasYManejoDeAccessViolation()
        {
            _service.Setup(s => s.GetAllAsync()).ReturnsAsync(OperationResult<List<Producto>>.SuccessResult(
                new List<Producto> { new() { Id = 1, Nombre = "Sin nav", IdLicencia = 1 } }));
            var okGetAll = Assert.IsType<OkObjectResult>(await _controller.GetAll());
            var lista = Assert.IsType<GenericResponse<ProductoVM>>(okGetAll.Value).ListObject!;
            Assert.Null(lista[0].UnidadMedidaNombre);
            Assert.Null(lista[0].CatalogoNombre);

            _service.Setup(s => s.GetByIdAsync(1)).ReturnsAsync(OperationResult<Producto>.SuccessResult(
                new Producto { Id = 1, Nombre = "Sin nav", IdLicencia = 1 }));
            var okGetById = Assert.IsType<OkObjectResult>(await _controller.GetById(1));
            var objeto = Assert.IsType<GenericResponse<ProductoVM>>(okGetById.Value).Object!;
            Assert.Null(objeto.UnidadMedidaNombre);
            Assert.Null(objeto.CatalogoNombre);

            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetAll());

            _service.Setup(s => s.GetByIdAsync(1)).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetById(1));
        }

        [Fact]
        public async Task GetAll_FallaYExcepcion_DevuelvenBadRequestY500()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Producto>>.Failure("Error", "DATABASE_ERROR"));
            var bad = Assert.IsType<BadRequestObjectResult>(await _controller.GetAll());
            Assert.False(((GenericResponse<ProductoVM>)bad.Value!).Success);

            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            var error = Assert.IsType<ObjectResult>(await _controller.GetAll());
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.DoesNotContain("boom", ((GenericResponse<object>)error.Value!).Message);
        }

        [Fact]
        public async Task GetById_PropioDevuelveViewModelEInvalidoDevuelveNotFound()
        {
            _service.Setup(s => s.GetByIdAsync(1)).ReturnsAsync(OperationResult<Producto>.SuccessResult(CrearProducto()));
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Producto>.Failure("No se encontró el registro", "NOT_FOUND"));

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetById(1));
            var response = Assert.IsType<GenericResponse<ProductoVM>>(ok.Value);
            Assert.Equal("Urea", response.Object!.Nombre);
            Assert.Equal("Kg", response.Object.UnidadMedidaNombre);

            var notFound = Assert.IsType<NotFoundObjectResult>(await _controller.GetById(2));
            Assert.False(((GenericResponse<ProductoVM>)notFound.Value!).Success);
        }

        [Fact]
        public async Task GetById_Excepcion_Devuelve500()
        {
            _service.Setup(s => s.GetByIdAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.GetById(1);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        }

        [Fact]
        public async Task GetActivos_FiltraInactivos()
        {
            _service.Setup(s => s.GetAllAsync()).ReturnsAsync(OperationResult<List<Producto>>.SuccessResult(
                new List<Producto> { CrearProducto(1), CrearProducto(2, activo: false) }));

            var result = await _controller.GetActivos();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ProductoVM>>(ok.Value);
            Assert.Single(response.ListObject!);
            Assert.Equal(1, response.ListObject![0].Id);
        }

        [Fact]
        public async Task GetActivos_FallaOExcepcion_DevuelvenBadRequestO500()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Producto>>.Failure("Error", "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.GetActivos());

            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.IsType<ObjectResult>(await _controller.GetActivos());
        }

        [Fact]
        public async Task GetActivos_ExcepcionYAccessViolation_SeManejanOPropagan()
        {
            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetActivos());

            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.IsType<ObjectResult>(await _controller.GetActivos());
        }

        [Fact]
        public async Task GetActivos_NoAutenticado_RedirigeAlLogin()
        {
            var controller = new ProductoController(Mock.Of<ILogger<ProductoController>>(), _service.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext(),
                    ActionDescriptor = new ControllerActionDescriptor { ControllerName = nameof(ProductoController) }
                }
            };

            var result = await controller.GetActivos();

            Assert.IsType<RedirectToActionResult>(result);
        }

        [Fact]
        public async Task Create_DescartaIdentidadYAuditoria()
        {
            Producto? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<Producto>()))
                .Callback<Producto>(p => capturado = p)
                .ReturnsAsync(OperationResult<Producto>.SuccessResult(new Producto { Id = 3, Nombre = "Urea" }));

            var result = await _controller.Create(new ProductoVM
            {
                Id = 99,
                Nombre = "Urea",
                Tipo = TipoProductoStockEnum.Fertilizante,
                IdLicencia = 5,
                RegistrationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ProductoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(3, response.Object!.Id);
            Assert.Equal("Urea", response.Object.Nombre);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            _service.Verify(s => s.CreateAsync(It.IsAny<Producto>()), Times.Once);
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Create_Update_Delete_SinAdministrador_LanzanAccessViolation(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(new ProductoVM { Nombre = "X" }));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Update(new ProductoVM { Id = 1, Nombre = "X" }));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Delete(1));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task UpdateYDelete_Administrador_Delegan()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Producto>()))
                .ReturnsAsync(OperationResult<Producto>.SuccessResult(CrearProducto()));
            _service.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var updateResult = await _controller.Update(new ProductoVM { Id = 1, Nombre = "Urea" });
            var updateOk = Assert.IsType<OkObjectResult>(updateResult);
            var updateBody = Assert.IsType<GenericResponse<ProductoVM>>(updateOk.Value);
            Assert.True(updateBody.Success);
            Assert.Equal("Registro actualizado correctamente", updateBody.Message);
            Assert.NotNull(updateBody.Object);
            Assert.Equal(1, updateBody.Object!.Id);
            Assert.Equal("Urea", updateBody.Object.Nombre);
            Assert.Equal("Kg", updateBody.Object.UnidadMedidaNombre);
            Assert.Equal("Nutriente", updateBody.Object.CatalogoNombre);

            var deleteResult = await _controller.Delete(1);
            var deleteOk = Assert.IsType<OkObjectResult>(deleteResult);
            var deleteBody = Assert.IsType<GenericResponse<ProductoVM>>(deleteOk.Value);
            Assert.True(deleteBody.Success);
            Assert.Equal("Registro eliminado correctamente", deleteBody.Message);

            _service.Verify(s => s.UpdateAsync(It.IsAny<Producto>()), Times.Once);
            _service.Verify(s => s.DeleteAsync(1), Times.Once);
        }

        [Fact]
        public async Task UpdateYDelete_Errores_MapeanNotFoundYBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Producto>()))
                .ReturnsAsync(OperationResult<Producto>.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Update(new ProductoVM { Id = 5, Nombre = "X" }));

            _service.Setup(s => s.UpdateAsync(It.IsAny<Producto>()))
                .ReturnsAsync(OperationResult<Producto>.Failure("Inválido", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Update(new ProductoVM { Id = 5, Nombre = "X" }));

            _service.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("No existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await _controller.Delete(5));

            _service.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("Inválido", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.Delete(5));
        }

        [Fact]
        public void Controller_TieneAuthorizeYAntiforgery()
        {
            Assert.Contains(typeof(ProductoController).GetCustomAttributes(typeof(AuthorizeAttribute), true)
                .Cast<AuthorizeAttribute>(), a => a.AuthenticationSchemes == "AgroFormAuth");
            foreach (var accion in new[] { "Create", "Update", "Delete" })
            {
                var metodo = typeof(ProductoController).GetMethod(accion, BindingFlags.Public | BindingFlags.Instance);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
        }
    }
}
