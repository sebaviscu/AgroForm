using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2SenasaRemitosTests : ServiceTestBase
    {
        private readonly ProductoService _productoService;
        private readonly CompraProductoService _compraService;

        public Fase2SenasaRemitosTests()
        {
            _productoService = (ProductoService)GetService<IProductoService>();
            _compraService = (CompraProductoService)GetService<ICompraProductoService>();
        }

        private async Task SembrarCompraBaseAsync()
        {
            await AddTestDataAsync(new Moneda
            {
                Id = 1,
                Codigo = "ARS",
                Nombre = "Peso",
                TipoCambioReferencia = 1000m
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campaña 2026/27",
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Principal",
                Activo = true,
                EsPredeterminado = true
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CostoReferencia = 100m,
                Activo = true
            });
        }

        private static CompraProducto CrearCompra(CompraProductoDetalle? detalle = null)
        {
            return new CompraProducto
            {
                Fecha = new DateOnly(2026, 12, 22),
                Proveedor = "Agro SRL",
                NumeroComprobante = "A-001",
                IdDeposito = 1,
                IdMoneda = (int)Monedas.Peso,
                Detalles = new List<CompraProductoDetalle>
                {
                    detalle ?? new CompraProductoDetalle
                    {
                        IdProducto = 1,
                        Cantidad = 2m,
                        PrecioUnitario = 100m
                    }
                }
            };
        }

        // ============================================================
        // Producto: SENASA
        // ============================================================

        [Fact]
        public async Task Producto_CreaYPersisteCamposSENASA()
        {
            var producto = new Producto
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = "SENASA-12345",
                PrincipioActivo = "Glifosato sal potásica",
                CarenciaDias = 14,
                PeriodoReingresoHoras = 24,
                Activo = true
            };

            var result = await _productoService.CreateAsync(producto);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("SENASA-12345", result.Data!.RegistroSENASA);
            Assert.Equal("Glifosato sal potásica", result.Data.PrincipioActivo);
            Assert.Equal(14, result.Data.CarenciaDias);
            Assert.Equal(24, result.Data.PeriodoReingresoHoras);

            var guardado = await DbContext.Productos.AsNoTracking().SingleAsync();
            Assert.Equal("SENASA-12345", guardado.RegistroSENASA);
            Assert.Equal("Glifosato sal potásica", guardado.PrincipioActivo);
            Assert.Equal(14, guardado.CarenciaDias);
            Assert.Equal(24, guardado.PeriodoReingresoHoras);
        }

        [Fact]
        public async Task Producto_UpdatePersisteCambiosSENASA()
        {
            await _productoService.CreateAsync(new Producto
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = "VIEJO",
                CarenciaDias = 10,
                Activo = true
            });
            var id = (await DbContext.Productos.AsNoTracking().SingleAsync()).Id;

            var result = await _productoService.UpdateAsync(new Producto
            {
                Id = id,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = "NUEVO",
                PrincipioActivo = "Nuevo principio",
                CarenciaDias = 0,
                PeriodoReingresoHoras = 48,
                Activo = true
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Productos.AsNoTracking().SingleAsync();
            Assert.Equal("NUEVO", guardado.RegistroSENASA);
            Assert.Equal("Nuevo principio", guardado.PrincipioActivo);
            Assert.Equal(0, guardado.CarenciaDias);
            Assert.Equal(48, guardado.PeriodoReingresoHoras);
        }

        [Fact]
        public async Task Producto_ValidaLongitudesYNoNegativosSENASA()
        {
            var registroLargo = await _productoService.CreateAsync(new Producto
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = new string('r', 51)
            });
            Assert.False(registroLargo.Success);
            Assert.Contains("registro SENASA", registroLargo.ErrorMessage);

            var principioLargo = await _productoService.CreateAsync(new Producto
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                PrincipioActivo = new string('p', 201)
            });
            Assert.False(principioLargo.Success);
            Assert.Contains("principio activo", principioLargo.ErrorMessage);

            var carenciaNegativa = await _productoService.CreateAsync(new Producto
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CarenciaDias = -1
            });
            Assert.False(carenciaNegativa.Success);
            Assert.Contains("carencia", carenciaNegativa.ErrorMessage);

            var reingresoNegativo = await _productoService.CreateAsync(new Producto
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                PeriodoReingresoHoras = -2
            });
            Assert.False(reingresoNegativo.Success);
            Assert.Contains("reingreso", reingresoNegativo.ErrorMessage);

            var limites = await _productoService.CreateAsync(new Producto
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = new string('r', 50),
                PrincipioActivo = new string('p', 200),
                CarenciaDias = 0,
                PeriodoReingresoHoras = 0
            });
            Assert.True(limites.Success, limites.ErrorMessage);
        }

        [Fact]
        public async Task ProductoController_MapeaCamposSENASAEnVm()
        {
            var service = new Mock<IProductoService>();
            var producto = new Producto
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = "SENASA-1",
                PrincipioActivo = "Glifosato",
                CarenciaDias = 14,
                PeriodoReingresoHoras = 24,
                Activo = true
            };
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Producto>>.SuccessResult(new List<Producto> { producto }));
            service.Setup(s => s.CreateAsync(It.IsAny<Producto>()))
                .ReturnsAsync(OperationResult<Producto>.SuccessResult(producto));
            var controller = new ProductoController(Mock.Of<ILogger<ProductoController>>(), service.Object);
            ConfigurarUsuarioAcciones(controller, Roles.Administrador);

            var getAll = await controller.GetAll();
            var ok = Assert.IsType<OkObjectResult>(getAll);
            var vm = Assert.IsType<GenericResponse<ProductoVM>>(ok.Value).ListObject!.Single();
            Assert.Equal("SENASA-1", vm.RegistroSENASA);
            Assert.Equal("Glifosato", vm.PrincipioActivo);
            Assert.Equal(14, vm.CarenciaDias);
            Assert.Equal(24, vm.PeriodoReingresoHoras);

            Producto? capturado = null;
            service.Setup(s => s.CreateAsync(It.IsAny<Producto>()))
                .Callback<Producto>(p => capturado = p)
                .ReturnsAsync(OperationResult<Producto>.SuccessResult(producto));
            await controller.Create(new ProductoVM
            {
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = "SENASA-1",
                PrincipioActivo = "Glifosato",
                CarenciaDias = 14,
                PeriodoReingresoHoras = 24
            });
            Assert.NotNull(capturado);
            Assert.Equal("SENASA-1", capturado!.RegistroSENASA);
            Assert.Equal("Glifosato", capturado.PrincipioActivo);
            Assert.Equal(14, capturado.CarenciaDias);
            Assert.Equal(24, capturado.PeriodoReingresoHoras);
        }

        // ============================================================
        // CompraProducto: remito
        // ============================================================

        [Fact]
        public async Task CompraProducto_PersisteRemitoNormalizado()
        {
            await SembrarCompraBaseAsync();
            var compra = CrearCompra();
            compra.NumeroRemito = "  R-0001  ";
            compra.FechaRemito = new DateOnly(2026, 12, 21);

            var result = await _compraService.CreateAsync(compra);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("R-0001", result.Data!.NumeroRemito);
            Assert.Equal(new DateOnly(2026, 12, 21), result.Data.FechaRemito);

            var guardada = await DbContext.ComprasProducto.AsNoTracking().SingleAsync();
            Assert.Equal("R-0001", guardada.NumeroRemito);
            Assert.Equal(new DateOnly(2026, 12, 21), guardada.FechaRemito);

            var gasto = await DbContext.Gastos.AsNoTracking().SingleAsync();
            Assert.Contains("Remito: R-0001", gasto.Observacion);
        }

        [Fact]
        public async Task CompraProducto_NormalizaRemitoVacioYFechaDefault()
        {
            await SembrarCompraBaseAsync();
            var compra = CrearCompra();
            compra.NumeroRemito = "   ";
            compra.FechaRemito = default;

            var result = await _compraService.CreateAsync(compra);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.NumeroRemito);
            Assert.Null(result.Data.FechaRemito);
            var gasto = await DbContext.Gastos.AsNoTracking().SingleAsync();
            Assert.DoesNotContain("Remito:", gasto.Observacion);
        }

        [Fact]
        public async Task CompraProducto_ValidaNumeroRemitoLargo()
        {
            await SembrarCompraBaseAsync();
            var compra = CrearCompra();
            compra.NumeroRemito = new string('r', 101);

            var result = await _compraService.CreateAsync(compra);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("número de remito", result.ErrorMessage);
            Assert.Equal(0, await DbContext.ComprasProducto.CountAsync());
        }

        [Fact]
        public async Task CompraProductoController_MapeaRemitoEnVmYEnCreate()
        {
            var service = new Mock<ICompraProductoService>();
            var compra = new CompraProducto
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdDeposito = 1,
                IdMoneda = (int)Monedas.Peso,
                Fecha = new DateOnly(2026, 12, 22),
                Proveedor = "Agro SRL",
                NumeroComprobante = "A-1",
                NumeroRemito = "R-1",
                FechaRemito = new DateOnly(2026, 12, 21),
                Total = 100,
                TotalARS = 100,
                TotalUSD = 0.1m,
                Deposito = new Deposito { Id = 1, Nombre = "Principal" },
                Campania = new Campania { Id = 1, Nombre = "2026/27" },
                Detalles = new List<CompraProductoDetalle>
                {
                    new()
                    {
                        Id = 1,
                        IdProducto = 1,
                        Cantidad = 1,
                        PrecioUnitario = 100,
                        Subtotal = 100,
                        Producto = new Producto { Id = 1, Nombre = "Glifosato" }
                    }
                }
            };
            service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<CompraProducto>>.SuccessResult(new List<CompraProducto> { compra }));
            service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<CompraProducto>.SuccessResult(compra));

            CompraProducto? capturado = null;
            service.Setup(s => s.CreateAsync(It.IsAny<CompraProducto>()))
                .Callback<CompraProducto>(c => capturado = c)
                .ReturnsAsync(OperationResult<CompraProducto>.SuccessResult(compra));

            var controller = new CompraProductoController(Mock.Of<ILogger<CompraProductoController>>(), service.Object);
            ConfigurarUsuarioAcciones(controller, Roles.Administrador);

            var getAll = Assert.IsType<OkObjectResult>(await controller.GetAll());
            var listVm = Assert.IsType<GenericResponse<CompraProductoVM>>(getAll.Value).ListObject!.Single();
            Assert.Equal("R-1", listVm.NumeroRemito);
            Assert.Equal(new DateOnly(2026, 12, 21), listVm.FechaRemito);

            var getById = Assert.IsType<OkObjectResult>(await controller.GetById(1));
            var vm = Assert.IsType<GenericResponse<CompraProductoVM>>(getById.Value).Object!;
            Assert.Equal("R-1", vm.NumeroRemito);
            Assert.Equal(new DateOnly(2026, 12, 21), vm.FechaRemito);

            var create = await controller.Create(new CompraProductoVM
            {
                Fecha = new DateOnly(2026, 12, 22),
                Proveedor = "Agro SRL",
                NumeroComprobante = "A-1",
                NumeroRemito = "R-1",
                FechaRemito = new DateOnly(2026, 12, 21),
                EsDolar = false,
                IdDeposito = 1,
                Detalles = new List<CompraProductoDetalleVM>
                {
                    new() { IdProducto = 1, Cantidad = 1, PrecioUnitario = 100 }
                }
            });
            Assert.IsType<OkObjectResult>(create);
            Assert.NotNull(capturado);
            Assert.Equal("R-1", capturado!.NumeroRemito);
            Assert.Equal(new DateOnly(2026, 12, 21), capturado.FechaRemito);
        }

        private static void ConfigurarUsuarioAcciones(Controller controller, Roles rol)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Admin"),
                new(ClaimTypes.Role, ((int)rol).ToString()),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }
    }
}
