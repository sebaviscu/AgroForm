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
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CompraProductoControllerTests
    {
        private readonly Mock<ICompraProductoService> _service = new();
        private readonly CompraProductoController _controller;

        public CompraProductoControllerTests()
        {
            _controller = new CompraProductoController(Mock.Of<ILogger<CompraProductoController>>(), _service.Object);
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
                    ControllerName = nameof(CompraProductoController),
                    ActionName = "Test"
                }
            };
        }

        private static CompraProducto CrearCompra(int id = 1) => new()
        {
            Id = id,
            IdLicencia = 1,
            IdCampania = 1,
            IdDeposito = 1,
            IdMoneda = (int)Monedas.Peso,
            Fecha = new DateOnly(2026, 12, 21),
            Total = 200,
            TotalARS = 200,
            TotalUSD = 0.2m,
            IdGasto = 9,
            Deposito = new Deposito { Id = 1, Nombre = "Principal" },
            Campania = new Campania { Id = 1, Nombre = "2026/27" },
            Detalles = new List<CompraProductoDetalle>
            {
                new()
                {
                    Id = 10,
                    IdLicencia = 1,
                    IdCompraProducto = id,
                    IdProducto = 1,
                    Cantidad = 2,
                    PrecioUnitario = 100,
                    Subtotal = 200,
                    Producto = new Producto { Id = 1, Nombre = "Glifosato" }
                }
            }
        };

        private static CompraProductoVM CrearVm() => new()
        {
            Fecha = new DateOnly(2026, 12, 21),
            Proveedor = "Agro",
            IdDeposito = 1,
            EsDolar = true,
            Detalles = new List<CompraProductoDetalleVM>
            {
                new() { IdProducto = 1, Cantidad = 2, PrecioUnitario = 100 }
            }
        };

        [Fact]
        public async Task GetAll_MapeaNombresYDetalles()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<CompraProducto>>.SuccessResult(new List<CompraProducto> { CrearCompra() }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CompraProductoVM>>(ok.Value);
            Assert.True(response.Success);
            var vm = Assert.Single(response.ListObject!);
            Assert.Equal("Principal", vm.DepositoNombre);
            Assert.Equal("2026/27", vm.CampaniaNombre);
            Assert.Equal("ARS", vm.MonedaCodigo);
            Assert.Equal("Glifosato", vm.Detalles[0].ProductoNombre);
            Assert.Equal(9, vm.IdGasto);
        }

        [Fact]
        public async Task GetAll_MapeaNombresNulosCuandoNoHayNavegaciones()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<CompraProducto>>.SuccessResult(new List<CompraProducto>
                {
                    new()
                    {
                        Id = 1,
                        IdLicencia = 1,
                        Detalles = new List<CompraProductoDetalle>()
                    }
                }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CompraProductoVM>>(ok.Value);
            Assert.Null(response.ListObject![0].DepositoNombre);
            Assert.Null(response.ListObject![0].CampaniaNombre);
            Assert.Empty(response.ListObject![0].Detalles);
        }

        [Fact]
        public async Task GetAll_ServicioLanzaAccessViolation_SePropagaYExcepcionDevuelve500()
        {
            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetAll());

            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            var error = Assert.IsType<ObjectResult>(await _controller.GetAll());
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        }

        [Fact]
        public async Task GetAll_FallaOExcepcion_DevuelvenError()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<CompraProducto>>.Failure("Error", "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await _controller.GetAll());

            _service.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            var error = Assert.IsType<ObjectResult>(await _controller.GetAll());
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        }

        [Fact]
        public async Task GetById_PropioDevuelveYNoEncontradoDevuelveNotFound()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<CompraProducto>.SuccessResult(CrearCompra()));
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<CompraProducto>.Failure("No existe", "NOT_FOUND"));

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetById(1));
            var response = Assert.IsType<GenericResponse<CompraProductoVM>>(ok.Value);
            Assert.Equal("Principal", response.Object!.DepositoNombre);

            var notFound = Assert.IsType<NotFoundObjectResult>(await _controller.GetById(2));
            Assert.False(((GenericResponse<CompraProductoVM>)notFound.Value!).Success);
        }

        [Fact]
        public async Task GetById_AccessViolationYExcepcion_SePropagaOManeja()
        {
            _service.Setup(s => s.GetByIdAsync(1)).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetById(1));

            _service.Setup(s => s.GetByIdAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));
            var result = await _controller.GetById(1);

            Assert.IsType<ObjectResult>(result);
        }

        [Fact]
        public async Task GetById_Excepcion_Devuelve500()
        {
            _service.Setup(s => s.GetByIdAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.GetById(1);

            Assert.IsType<ObjectResult>(result);
        }

        [Fact]
        public async Task Create_EnDolares_AsignaMonedaDescartaDatosYDevuelveMapeo()
        {
            CompraProducto? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<CompraProducto>()))
                .Callback<CompraProducto>(c => capturado = c)
                .ReturnsAsync(OperationResult<CompraProducto>.SuccessResult(new CompraProducto
                {
                    Id = 7,
                    IdGasto = 9,
                    Deposito = new Deposito { Nombre = "Principal" },
                    Campania = new Campania { Nombre = "2026/27" },
                    Detalles = new List<CompraProductoDetalle>
                    {
                        new() { Id = 10, IdProducto = 1, Cantidad = 2, PrecioUnitario = 100, Subtotal = 200 }
                    }
                }));
            var vm = CrearVm();
            vm.Id = 99;
            vm.IdLicencia = 77;
            vm.IdMoneda = 1;
            vm.RegistrationUser = "atacante";
            vm.Detalles[0].Id = 55;
            vm.Detalles[0].RegistrationUser = "atacante";

            var result = await _controller.Create(vm);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CompraProductoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            var creado = response.Object!;
            Assert.Equal(7, creado.Id);
            Assert.Equal(9, creado.IdGasto);
            Assert.Equal("Principal", creado.DepositoNombre);
            Assert.Equal("2026/27", creado.CampaniaNombre);
            var detalleCreado = Assert.Single(creado.Detalles);
            Assert.Equal(10, detalleCreado.Id);
            Assert.Equal(1, detalleCreado.IdProducto);
            Assert.Equal(2m, detalleCreado.Cantidad);
            Assert.Equal(200m, detalleCreado.Subtotal);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Equal(0, capturado.IdCampania);
            Assert.Equal((int)Monedas.DolarOficial, capturado.IdMoneda);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal(0, capturado.Detalles.First().Id);
            Assert.Equal(0, capturado.Detalles.First().IdCompraProducto);
            _service.Verify(s => s.CreateAsync(It.IsAny<CompraProducto>()), Times.Once);
        }

        [Fact]
        public async Task Create_EnPesos_AsignaMonedaPeso()
        {
            CompraProducto? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<CompraProducto>()))
                .Callback<CompraProducto>(c => capturado = c)
                .ReturnsAsync(OperationResult<CompraProducto>.SuccessResult(new CompraProducto
                {
                    Id = 8,
                    IdMoneda = (int)Monedas.Peso,
                    Detalles = new List<CompraProductoDetalle>()
                }));

            var vm = CrearVm();
            vm.EsDolar = false;

            var result = await _controller.Create(vm);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CompraProductoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(8, response.Object!.Id);
            Assert.Equal((int)Monedas.Peso, response.Object.IdMoneda);
            Assert.False(response.Object.EsDolar);
            Assert.Equal("ARS", response.Object.MonedaCodigo);
            Assert.Empty(response.Object.Detalles);
            Assert.NotNull(capturado);
            Assert.Equal((int)Monedas.Peso, capturado!.IdMoneda);
            _service.Verify(s => s.CreateAsync(It.IsAny<CompraProducto>()), Times.Once);
        }

        [Theory]
        [InlineData("NOT_FOUND", typeof(NotFoundObjectResult))]
        [InlineData("VALIDATION_ERROR", typeof(BadRequestObjectResult))]
        public async Task Create_ServicioFalla_MapeaNotFoundOBadRequest(string errorCode, Type tipo)
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<CompraProducto>()))
                .ReturnsAsync(OperationResult<CompraProducto>.Failure("Fallo", errorCode));

            var result = await _controller.Create(CrearVm());

            Assert.IsType(tipo, result);
            var response = tipo == typeof(NotFoundObjectResult)
                ? (GenericResponse<CompraProductoVM>)((NotFoundObjectResult)result).Value!
                : (GenericResponse<CompraProductoVM>)((BadRequestObjectResult)result).Value!;
            Assert.False(response.Success);
            Assert.Equal("Fallo", response.Message);
        }

        [Fact]
        public async Task Create_ModelStateInvalido_DevuelveBadRequestSinLlamarAlServicio()
        {
            _controller.ModelState.AddModelError("Fecha", "Requerida");

            var result = await _controller.Create(CrearVm());

            Assert.IsType<BadRequestObjectResult>(result);
            _service.Verify(s => s.CreateAsync(It.IsAny<CompraProducto>()), Times.Never);
        }

        [Fact]
        public async Task Create_ExcepcionYAccessViolation_Devuelve500OPropaga()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<CompraProducto>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(CrearVm()));

            _service.Setup(s => s.CreateAsync(It.IsAny<CompraProducto>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var error = Assert.IsType<ObjectResult>(await _controller.Create(CrearVm()));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        }

        [Fact]
        public async Task Create_Excepcion_Devuelve500()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<CompraProducto>()))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.Create(CrearVm());

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Create_SinAdministrador_LanzaAccessViolation(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(CrearVm()));
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task UpdateYDelete_DeleganAlServicio()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<CompraProducto>()))
                .ReturnsAsync(OperationResult<CompraProducto>.Failure("No editable", "VALIDATION_ERROR"));
            _service.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());

            var update = Assert.IsType<BadRequestObjectResult>(await _controller.Update(new CompraProductoVM { Id = 1 }));
            Assert.Equal("No editable", ((GenericResponse<CompraProductoVM>)update.Value!).Message);
            Assert.IsType<OkObjectResult>(await _controller.Delete(1));
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task UpdateYDelete_SinAdministrador_LanzanAccessViolation(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Update(new CompraProductoVM { Id = 1 }));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Delete(1));
        }

        [Fact]
        public async Task Delete_Errores_MapeanNotFoundYBadRequest()
        {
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
            Assert.Contains(typeof(CompraProductoController).GetCustomAttributes(typeof(AuthorizeAttribute), true)
                .Cast<AuthorizeAttribute>(), a => a.AuthenticationSchemes == "AgroFormAuth");
            var create = typeof(CompraProductoController).GetMethod(nameof(CompraProductoController.Create),
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            Assert.NotNull(create);
            Assert.NotNull(create!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            foreach (var accion in new[] { "Update", "Delete" })
            {
                var metodo = typeof(CompraProductoController).GetMethod(accion, BindingFlags.Public | BindingFlags.Instance);
                Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
        }
    }
}
