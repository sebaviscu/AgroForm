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
    public class MovimientoStockControllerTests
    {
        private readonly Mock<IStockService> _service = new();
        private readonly MovimientoStockController _controller;

        public MovimientoStockControllerTests()
        {
            _controller = new MovimientoStockController(
                Mock.Of<ILogger<MovimientoStockController>>(),
                _service.Object);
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
                    ControllerName = nameof(MovimientoStockController),
                    ActionName = "Test"
                }
            };
        }

        private static MovimientoStock CrearMovimiento(int id = 1) => new()
        {
            Id = id,
            IdLicencia = 1,
            IdProducto = 1,
            IdDeposito = 2,
            Tipo = TipoMovimientoStockEnum.Consumo,
            Cantidad = -3,
            CostoUnitario = 100,
            CostoTotal = 300,
            IdMoneda = 1,
            IdCampania = 1,
            IdLabor = 10,
            IdTipoActividad = (int)TipoActividadEnum.Siembra,
            Fecha = new DateOnly(2026, 12, 20),
            Observacion = "Consumo por labor",
            Producto = new Producto { Id = 1, Nombre = "Glifosato" },
            Deposito = new Deposito { Id = 2, Nombre = "Sucursal" },
            Campania = new Campania { Id = 1, Nombre = "2026/27" }
        };

        private static StockProductoDeposito CrearStock() => new()
        {
            Id = 1,
            IdLicencia = 1,
            IdProducto = 1,
            IdDeposito = 2,
            Cantidad = -3,
            Producto = new Producto { Id = 1, Nombre = "Glifosato", StockMinimo = 5 },
            Deposito = new Deposito { Id = 2, Nombre = "Sucursal" }
        };

        [Fact]
        public async Task Create_Update_Delete_RechazanOperacionManual()
        {
            var create = Assert.IsType<BadRequestObjectResult>(await _controller.Create(new MovimientoStockVM()));
            Assert.False(((GenericResponse<MovimientoStockVM>)create.Value!).Success);

            var update = Assert.IsType<BadRequestObjectResult>(await _controller.Update(new MovimientoStockVM()));
            Assert.False(((GenericResponse<MovimientoStockVM>)update.Value!).Success);

            var delete = Assert.IsType<BadRequestObjectResult>(await _controller.Delete(1));
            Assert.False(((GenericResponse<MovimientoStockVM>)delete.Value!).Success);

            _service.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task Create_Update_Delete_SinAdministrador_LanzanAccessViolation(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(new MovimientoStockVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Update(new MovimientoStockVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Delete(1));
        }

        [Fact]
        public async Task GetAll_DevuelveMovimientosMapeados()
        {
            _service.Setup(s => s.BuscarAsync(null, null, null, null))
                .ReturnsAsync(OperationResult<List<MovimientoStock>>.SuccessResult(new List<MovimientoStock> { CrearMovimiento() }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MovimientoStockVM>>(ok.Value);
            Assert.True(response.Success);
            var vm = Assert.Single(response.ListObject!);
            Assert.Equal("Glifosato", vm.ProductoNombre);
            Assert.Equal("Sucursal", vm.DepositoNombre);
            Assert.Equal("2026/27", vm.CampaniaNombre);
        }

        [Theory]
        [InlineData("NOT_FOUND", typeof(NotFoundObjectResult))]
        [InlineData("DATABASE_ERROR", typeof(BadRequestObjectResult))]
        public async Task GetAll_Falla_MapeaRespuesta(string errorCode, Type tipo)
        {
            _service.Setup(s => s.BuscarAsync(null, null, null, null))
                .ReturnsAsync(OperationResult<List<MovimientoStock>>.Failure("Fallo", errorCode));

            var result = await _controller.GetAll();

            Assert.IsType(tipo, result);
        }

        [Fact]
        public async Task GetAll_Excepcion_Devuelve500()
        {
            _service.Setup(s => s.BuscarAsync(null, null, null, null))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.GetAll();

            Assert.IsType<ObjectResult>(result);
        }

        [Fact]
        public async Task MetodosConServicioLanzaAccessViolation_SePropagaYConNavegacionesNulasMapea()
        {
            var sinNav = new MovimientoStock { Id = 1, IdLicencia = 1, Fecha = new DateOnly(2026, 12, 20) };
            _service.Setup(s => s.BuscarAsync(null, null, null, null))
                .ReturnsAsync(OperationResult<List<MovimientoStock>>.SuccessResult(new List<MovimientoStock> { sinNav }));
            var ok = Assert.IsType<OkObjectResult>(await _controller.GetAll());
            var vm = Assert.IsType<GenericResponse<MovimientoStockVM>>(ok.Value).ListObject![0];
            Assert.Null(vm.ProductoNombre);
            Assert.Null(vm.DepositoNombre);
            Assert.Null(vm.CampaniaNombre);

            _service.Setup(s => s.GetStockAsync(null, null))
                .ReturnsAsync(OperationResult<List<StockProductoDeposito>>.SuccessResult(new List<StockProductoDeposito>
                {
                    new() { Id = 1, IdLicencia = 1 }
                }));
            var okStock = Assert.IsType<OkObjectResult>(await _controller.GetStock(null, null));
            var stockVm = Assert.IsType<GenericResponse<StockProductoDepositoVM>>(okStock.Value).ListObject![0];
            Assert.Null(stockVm.ProductoNombre);
            Assert.Null(stockVm.DepositoNombre);
            Assert.Null(stockVm.StockMinimo);

            _service.Setup(s => s.BuscarAsync(null, null, null, null)).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetAll());
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Buscar(null, null, null, null));

            _service.Setup(s => s.GetByIdAsync(1)).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetById(1));

            _service.Setup(s => s.GetStockAsync(null, null)).ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetStock(null, null));

            _service.Setup(s => s.RegistrarAjusteAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<decimal>(), It.IsAny<string?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Ajuste(new AjusteStockVM()));

            _service.Setup(s => s.RegistrarTransferenciaAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<string?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Transferencia(new TransferenciaStockVM()));
        }

        [Fact]
        public async Task GetById_DevuelveMapeadoONotFound()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<MovimientoStock>.SuccessResult(CrearMovimiento()));
            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<MovimientoStock>.Failure("No existe", "NOT_FOUND"));

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetById(1));
            var response = Assert.IsType<GenericResponse<MovimientoStockVM>>(ok.Value);
            Assert.Equal("Glifosato", response.Object!.ProductoNombre);

            Assert.IsType<NotFoundObjectResult>(await _controller.GetById(2));
        }

        [Fact]
        public async Task GetById_Excepcion_Devuelve500()
        {
            _service.Setup(s => s.GetByIdAsync(1)).ThrowsAsync(new InvalidOperationException("boom"));

            var result = await _controller.GetById(1);

            Assert.IsType<ObjectResult>(result);
        }

        [Fact]
        public async Task Buscar_PasaFiltrosYConvierteTipo()
        {
            _service.Setup(s => s.BuscarAsync(1, 2, 3, (TipoMovimientoStockEnum?)4))
                .ReturnsAsync(OperationResult<List<MovimientoStock>>.SuccessResult(new List<MovimientoStock> { CrearMovimiento() }));

            var result = await _controller.Buscar(1, 2, 3, 4);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MovimientoStockVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.NotNull(response.ListObject);
            var vm = Assert.Single(response.ListObject!);
            Assert.Equal(1, vm.Id);
            Assert.Equal("Glifosato", vm.ProductoNombre);
            Assert.Equal("Sucursal", vm.DepositoNombre);
            Assert.Equal("2026/27", vm.CampaniaNombre);
            _service.Verify(s => s.BuscarAsync(1, 2, 3, (TipoMovimientoStockEnum?)4), Times.Once);
        }

        [Fact]
        public async Task Buscar_SinFiltrosYExcepcion_Funciona()
        {
            _service.Setup(s => s.BuscarAsync(null, null, null, null))
                .ReturnsAsync(OperationResult<List<MovimientoStock>>.SuccessResult(new List<MovimientoStock>()));
            var ok = Assert.IsType<OkObjectResult>(await _controller.Buscar(null, null, null, null));
            var response = Assert.IsType<GenericResponse<MovimientoStockVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
            _service.Verify(s => s.BuscarAsync(null, null, null, null), Times.Once);

            _service.Setup(s => s.BuscarAsync(9, null, null, null))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var error = Assert.IsType<ObjectResult>(await _controller.Buscar(9, null, null, null));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var errorBody = Assert.IsType<GenericResponse<object>>(error.Value);
            Assert.False(errorBody.Success);
            Assert.Equal("No se pudieron buscar los movimientos de stock.", errorBody.Message);
        }

        [Fact]
        public async Task GetStock_DevuelveStockMapeadoConNegativo()
        {
            _service.Setup(s => s.GetStockAsync(1, null))
                .ReturnsAsync(OperationResult<List<StockProductoDeposito>>.SuccessResult(new List<StockProductoDeposito> { CrearStock() }));

            var result = await _controller.GetStock(1, null);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<StockProductoDepositoVM>>(ok.Value);
            Assert.True(response.Success);
            var vm = Assert.Single(response.ListObject!);
            Assert.Equal("Glifosato", vm.ProductoNombre);
            Assert.Equal("Sucursal", vm.DepositoNombre);
            Assert.Equal(5m, vm.StockMinimo);
            Assert.True(vm.EsNegativo);
        }

        [Theory]
        [InlineData("NOT_FOUND", typeof(NotFoundObjectResult))]
        [InlineData("VALIDATION_ERROR", typeof(BadRequestObjectResult))]
        public async Task GetStock_Falla_MapeaRespuesta(string errorCode, Type tipo)
        {
            _service.Setup(s => s.GetStockAsync(null, null))
                .ReturnsAsync(OperationResult<List<StockProductoDeposito>>.Failure("Fallo", errorCode));

            Assert.IsType(tipo, await _controller.GetStock(null, null));
        }

        [Fact]
        public async Task GetStock_Excepcion_Devuelve500()
        {
            _service.Setup(s => s.GetStockAsync(null, null)).ThrowsAsync(new InvalidOperationException("boom"));

            Assert.IsType<ObjectResult>(await _controller.GetStock(null, null));
        }

        [Fact]
        public async Task Ajuste_Valido_DevuelveMovimiento()
        {
            _service.Setup(s => s.RegistrarAjusteAsync(1, 2, 3m, "Motivo"))
                .ReturnsAsync(OperationResult<MovimientoStock>.SuccessResult(CrearMovimiento()));

            var result = await _controller.Ajuste(new AjusteStockVM
            {
                IdProducto = 1,
                IdDeposito = 2,
                Cantidad = 3,
                Observacion = "Motivo"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MovimientoStockVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Glifosato", response.Object!.ProductoNombre);
        }

        [Theory]
        [InlineData("NOT_FOUND", typeof(NotFoundObjectResult))]
        [InlineData("VALIDATION_ERROR", typeof(BadRequestObjectResult))]
        public async Task Ajuste_Falla_MapeaRespuesta(string errorCode, Type tipo)
        {
            _service.Setup(s => s.RegistrarAjusteAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<decimal>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<MovimientoStock>.Failure("Fallo", errorCode));

            var result = await _controller.Ajuste(new AjusteStockVM { IdProducto = 1, Cantidad = 1 });

            Assert.IsType(tipo, result);
        }

        [Fact]
        public async Task Ajuste_ModelStateInvalidoOExcepcion_DevuelvenBadRequestO500()
        {
            _controller.ModelState.AddModelError("Cantidad", "Requerida");
            Assert.IsType<BadRequestObjectResult>(await _controller.Ajuste(new AjusteStockVM()));
            _controller.ModelState.Clear();

            _service.Setup(s => s.RegistrarAjusteAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<decimal>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            var error = Assert.IsType<ObjectResult>(await _controller.Ajuste(new AjusteStockVM()));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
        }

        [Theory]
        [InlineData(Roles.Operador)]
        [InlineData(null)]
        public async Task AjusteYTransferencia_SinAdministrador_LanzanAccessViolation(Roles? rol)
        {
            ConfigurarUsuario(rol);

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Ajuste(new AjusteStockVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Transferencia(new TransferenciaStockVM()));
        }

        [Fact]
        public async Task Transferencia_Valida_DevuelveDosMovimientos()
        {
            _service.Setup(s => s.RegistrarTransferenciaAsync(1, 1, 2, 5m, "Mudanza"))
                .ReturnsAsync(OperationResult<List<MovimientoStock>>.SuccessResult(new List<MovimientoStock>
                {
                    CrearMovimiento(1),
                    CrearMovimiento(2)
                }));

            var result = await _controller.Transferencia(new TransferenciaStockVM
            {
                IdProducto = 1,
                IdDepositoOrigen = 1,
                IdDepositoDestino = 2,
                Cantidad = 5,
                Observacion = "Mudanza"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MovimientoStockVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.ListObject!.Count);
        }

        [Theory]
        [InlineData("NOT_FOUND", typeof(NotFoundObjectResult))]
        [InlineData("VALIDATION_ERROR", typeof(BadRequestObjectResult))]
        public async Task Transferencia_Falla_MapeaRespuesta(string errorCode, Type tipo)
        {
            _service.Setup(s => s.RegistrarTransferenciaAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<List<MovimientoStock>>.Failure("Fallo", errorCode));

            Assert.IsType(tipo, await _controller.Transferencia(new TransferenciaStockVM()));
        }

        [Fact]
        public async Task Transferencia_ModelStateInvalidoOExcepcion_DevuelvenError()
        {
            _controller.ModelState.AddModelError("Cantidad", "Requerida");
            Assert.IsType<BadRequestObjectResult>(await _controller.Transferencia(new TransferenciaStockVM()));
            _controller.ModelState.Clear();

            _service.Setup(s => s.RegistrarTransferenciaAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<string?>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.IsType<ObjectResult>(await _controller.Transferencia(new TransferenciaStockVM()));
        }

        [Fact]
        public void Controller_TieneAuthorizeYAntiforgeryYVerbos()
        {
            Assert.Contains(typeof(MovimientoStockController).GetCustomAttributes(typeof(AuthorizeAttribute), true)
                .Cast<AuthorizeAttribute>(), a => a.AuthenticationSchemes == "AgroFormAuth");

            Assert.NotNull(typeof(MovimientoStockController).GetMethod(nameof(MovimientoStockController.Create))!
                .GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(typeof(MovimientoStockController).GetMethod(nameof(MovimientoStockController.Update))!
                .GetCustomAttribute<HttpPutAttribute>());
            Assert.NotNull(typeof(MovimientoStockController).GetMethod(nameof(MovimientoStockController.Delete))!
                .GetCustomAttribute<HttpDeleteAttribute>());
            Assert.NotNull(typeof(MovimientoStockController).GetMethod(nameof(MovimientoStockController.Ajuste))!
                .GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(typeof(MovimientoStockController).GetMethod(nameof(MovimientoStockController.Transferencia))!
                .GetCustomAttribute<HttpPostAttribute>());

            foreach (var accion in new[] { "Create", "Update", "Delete", "Ajuste", "Transferencia" })
            {
                var metodo = typeof(MovimientoStockController).GetMethod(accion,
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
        }
    }
}
