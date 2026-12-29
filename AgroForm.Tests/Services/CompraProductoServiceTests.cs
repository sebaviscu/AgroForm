using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CompraProductoServiceTests : ServiceTestBase
    {
        private readonly ICompraProductoService _service;

        public CompraProductoServiceTests()
        {
            _service = GetService<ICompraProductoService>();
        }

        private CompraProductoService CrearServicio(
            IUserContext? userContext = null,
            IMonedaService? monedaService = null,
            IStockService? stockService = null)
        {
            return new CompraProductoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<CompraProducto>>.Instance,
                userContext ?? GetService<IUserContext>(),
                monedaService ?? GetService<IMonedaService>(),
                stockService ?? GetService<IStockService>());
        }

        private IUserContext CrearUserContext(int? idCampania = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(1);
            mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.User).Returns(TestUserAuth);
            return mock.Object;
        }

        private async Task SembrarBaseAsync(
            EstadosCamapaña estado = EstadosCamapaña.EnCurso,
            decimal tasa = 1000m,
            bool sembrarMoneda = true)
        {
            if (sembrarMoneda)
            {
                await AddTestDataAsync(new Moneda
                {
                    Id = 1,
                    Codigo = "ARS",
                    Nombre = "Peso",
                    TipoCambioReferencia = tasa
                });
            }

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = estado
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 1,
                Nombre = "Principal",
                Activo = true,
                EsPredeterminado = true,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 2,
                Nombre = "Ajeno",
                Activo = true,
                IdLicencia = 2
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CostoReferencia = 100m,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Producto
            {
                Id = 2,
                Nombre = "Urea",
                Tipo = TipoProductoStockEnum.Fertilizante,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Producto
            {
                Id = 3,
                Nombre = "Ajeno",
                Tipo = TipoProductoStockEnum.Otro,
                IdLicencia = 2
            });
        }

        private static CompraProducto CrearCompra(
            int? idDeposito = 1,
            int idMoneda = (int)Monedas.Peso,
            params (int IdProducto, decimal Cantidad, decimal Precio)[] detalles)
        {
            if (detalles.Length == 0)
                detalles = new[] { (1, 2m, 100m) };

            return new CompraProducto
            {
                Fecha = new DateOnly(2026, 12, 21),
                Proveedor = "Agro",
                NumeroComprobante = "A-1",
                Observacion = "Obs",
                IdDeposito = idDeposito ?? 1,
                IdMoneda = idMoneda,
                IdCampania = 77,
                IdLicencia = 99,
                IdGasto = 777,
                RegistrationUser = "atacante",
                Detalles = detalles.Select(d => new CompraProductoDetalle
                {
                    Id = 55,
                    IdLicencia = 77,
                    IdCompraProducto = 88,
                    IdProducto = d.IdProducto,
                    Cantidad = d.Cantidad,
                    PrecioUnitario = d.Precio,
                    Subtotal = 0,
                    RegistrationUser = "atacante"
                }).ToList()
            };
        }

        private static CompraProducto CrearCompraMinima(
            int id = 10,
            int idLicencia = 1,
            int? idGasto = null,
            params (int IdProducto, decimal Cantidad, decimal Precio)[] detalles)
        {
            var compra = new CompraProducto
            {
                Id = id,
                IdLicencia = idLicencia,
                Fecha = new DateOnly(2026, 12, 21),
                IdMoneda = (int)Monedas.Peso,
                IdCampania = 1,
                IdDeposito = 1,
                IdGasto = idGasto,
                Total = 100,
                TotalARS = 100,
                TotalUSD = 0.1m
            };
            compra.Detalles = detalles.Select((d, i) => new CompraProductoDetalle
            {
                Id = id * 100 + i + 1,
                IdLicencia = 1,
                IdCompraProducto = id,
                IdProducto = d.IdProducto,
                Cantidad = d.Cantidad,
                PrecioUnitario = d.Precio,
                Subtotal = d.Cantidad * d.Precio
            }).ToList();
            return compra;
        }

        // ============================================================
        // Consultas
        // ============================================================

        [Fact]
        public async Task CreateAsync_EnPesos_CreaCompraDetallesGastoYStock()
        {
            await SembrarBaseAsync();
            var entity = CrearCompra(detalles: new[] { (1, 2m, 100m), (2, 3m, 50m) });

            var result = await _service.CreateAsync(entity);

            Assert.True(result.Success);
            var compra = result.Data!;
            Assert.True(compra.Id > 0);
            Assert.Equal(1, compra.IdLicencia);
            Assert.Equal(1, compra.IdCampania);
            Assert.Equal(350m, compra.Total);
            Assert.Equal(350m, compra.TotalARS);
            Assert.Equal(0.35m, compra.TotalUSD);
            Assert.NotNull(compra.IdGasto);
            Assert.NotEqual(777, compra.IdGasto);
            Assert.Equal(TestUserAuth.UserName, compra.RegistrationUser);
            Assert.Equal(2, compra.Detalles.Count);
            Assert.All(compra.Detalles, d =>
            {
                Assert.True(d.Id > 0);
                Assert.Equal(1, d.IdLicencia);
                Assert.Equal(compra.Id, d.IdCompraProducto);
                Assert.Equal(TestUserAuth.UserName, d.RegistrationUser);
            });

            var gasto = await DbContext.Gastos.SingleAsync();
            Assert.Equal(compra.IdGasto, gasto.Id);
            Assert.Equal(TipoGastoEnum.Insumos, gasto.TipoGasto);
            Assert.Equal("Compra de productos - Proveedor: Agro - Comprobante: A-1 - Obs", gasto.Observacion);
            Assert.Equal(new DateOnly(2026, 12, 21), gasto.Fecha);
            Assert.Equal(350m, gasto.Costo);
            Assert.Equal(350m, gasto.CostoARS);
            Assert.Equal(0.35m, gasto.CostoUSD);
            Assert.Equal((int)Monedas.Peso, gasto.IdMoneda);
            Assert.Equal(1, gasto.IdCampania);
            Assert.Equal(1, gasto.IdLicencia);

            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            Assert.All(movimientos, m =>
            {
                Assert.Equal(TipoMovimientoStockEnum.Compra, m.Tipo);
                Assert.Equal(compra.Id, m.IdCompraProducto);
                Assert.Equal(1, m.IdCampania);
                Assert.Equal(1, m.IdLicencia);
                Assert.Equal(new DateOnly(2026, 12, 21), m.Fecha);
                Assert.True(m.Cantidad > 0);
            });
            Assert.Equal(2m, movimientos[0].Cantidad);
            Assert.Equal(100m, movimientos[0].CostoUnitario);
            Assert.Equal(200m, movimientos[0].CostoTotal);
            Assert.Equal(3m, movimientos[1].Cantidad);
            Assert.Equal(50m, movimientos[1].CostoUnitario);
            Assert.Equal(150m, movimientos[1].CostoTotal);
            Assert.Contains(compra.Detalles, d => d.Id == movimientos[0].IdCompraProductoDetalle);
            Assert.Contains(compra.Detalles, d => d.Id == movimientos[1].IdCompraProductoDetalle);

            var stocks = await DbContext.StocksProductoDeposito.OrderBy(s => s.IdProducto).ToListAsync();
            Assert.Equal(2, stocks.Count);
            Assert.Equal(2m, stocks[0].Cantidad);
            Assert.Equal(3m, stocks[1].Cantidad);
        }

        [Fact]
        public async Task CreateAsync_EnDolares_CalculaTotalesYMoneda()
        {
            await SembrarBaseAsync();
            var entity = CrearCompra(idMoneda: (int)Monedas.DolarOficial, detalles: new[] { (1, 2m, 100m) });

            var result = await _service.CreateAsync(entity);

            Assert.True(result.Success);
            Assert.Equal(200m, result.Data!.Total);
            Assert.Equal(200000m, result.Data.TotalARS);
            Assert.Equal(200m, result.Data.TotalUSD);
            var gasto = await DbContext.Gastos.SingleAsync();
            Assert.Equal((int)Monedas.DolarOficial, gasto.IdMoneda);
            Assert.Equal(200m, gasto.Costo);
            Assert.Equal(200000m, gasto.CostoARS);
            Assert.Equal(200m, gasto.CostoUSD);
            Assert.Equal((int)Monedas.DolarOficial, (await DbContext.MovimientosStock.SingleAsync()).IdMoneda);
        }

        [Fact]
        public async Task CreateAsync_FechaRemitoDefault_SePersisteComoNull()
        {
            await SembrarBaseAsync();
            var entity = CrearCompra();
            entity.FechaRemito = default(DateOnly);

            var result = await _service.CreateAsync(entity);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.FechaRemito);
            var guardada = await DbContext.ComprasProducto.AsNoTracking().SingleAsync(c => c.Id == result.Data.Id);
            Assert.Null(guardada.FechaRemito);
        }

        [Fact]
        public async Task CreateAsync_SinProveedorNiComprobanteNiObservacion_UsaDescripcionSimple()
        {
            await SembrarBaseAsync();
            var entity = CrearCompra();
            entity.Proveedor = null;
            entity.NumeroComprobante = null;
            entity.Observacion = null;

            var result = await _service.CreateAsync(entity);

            Assert.True(result.Success);
            Assert.Equal("Compra de productos", (await DbContext.Gastos.SingleAsync()).Observacion);
        }

        [Fact]
        public async Task CreateAsync_Nulo_DevuelveValidacion()
        {
            var result = await _service.CreateAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_SinCampaniaActiva_DevuelveNoCampaign()
        {
            await SembrarBaseAsync();
            var service = CrearServicio(CrearUserContext(idCampania: null));

            var result = await service.CreateAsync(CrearCompra());

            Assert.False(result.Success);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_CampaniaAjena_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var service = CrearServicio(CrearUserContext(idCampania: 2));

            var result = await service.CreateAsync(CrearCompra());

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData(EstadosCamapaña.Finalizada)]
        [InlineData(EstadosCamapaña.Cancelada)]
        public async Task CreateAsync_CampaniaFinalizadaOCancelada_DevuelveValidacion(EstadosCamapaña estado)
        {
            await SembrarBaseAsync(estado);

            var result = await _service.CreateAsync(CrearCompra());

            Assert.False(result.Success);
            Assert.Contains("finalizada o cancelada", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_DatosInvalidos_DevuelvenValidacionONotFound()
        {
            await SembrarBaseAsync();

            var sinFecha = CrearCompra();
            sinFecha.Fecha = default;
            var rFecha = await _service.CreateAsync(sinFecha);
            Assert.False(rFecha.Success);
            Assert.Contains("fecha", rFecha.ErrorMessage);

            foreach (var moneda in new[] { 0, 3 })
            {
                var rMoneda = await _service.CreateAsync(CrearCompra(idMoneda: moneda));
                Assert.False(rMoneda.Success);
                Assert.Contains("moneda", rMoneda.ErrorMessage);
            }

            var rDeposito = await _service.CreateAsync(CrearCompra(idDeposito: 0));
            Assert.False(rDeposito.Success);
            Assert.Equal("NOT_FOUND", rDeposito.ErrorCode);

            var rDepositoAjeno = await _service.CreateAsync(CrearCompra(idDeposito: 2));
            Assert.False(rDepositoAjeno.Success);
            Assert.Equal("NOT_FOUND", rDepositoAjeno.ErrorCode);

            var proveedor = CrearCompra();
            proveedor.Proveedor = new string('p', 201);
            var rProveedor = await _service.CreateAsync(proveedor);
            Assert.False(rProveedor.Success);
            Assert.Contains("proveedor", rProveedor.ErrorMessage);

            var comprobante = CrearCompra();
            comprobante.NumeroComprobante = new string('c', 101);
            var rComprobante = await _service.CreateAsync(comprobante);
            Assert.False(rComprobante.Success);
            Assert.Contains("comprobante", rComprobante.ErrorMessage);

            var observacion = CrearCompra();
            observacion.Observacion = new string('o', 501);
            var rObservacion = await _service.CreateAsync(observacion);
            Assert.False(rObservacion.Success);
            Assert.Contains("observación", rObservacion.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_SinDetalles_DevuelveValidacion()
        {
            await SembrarBaseAsync();

            var sinDetalles = CrearCompra();
            sinDetalles.Detalles = null!;
            var rNulo = await _service.CreateAsync(sinDetalles);
            Assert.False(rNulo.Success);
            Assert.Contains("al menos un detalle", rNulo.ErrorMessage);

            var vacio = CrearCompra();
            vacio.Detalles = new List<CompraProductoDetalle>();
            var rVacio = await _service.CreateAsync(vacio);
            Assert.False(rVacio.Success);
            Assert.Contains("al menos un detalle", rVacio.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_DetallesInvalidos_DevuelvenValidacionONotFound()
        {
            await SembrarBaseAsync();

            var nulo = CrearCompra();
            nulo.Detalles = new List<CompraProductoDetalle> { null! };
            var rNulo = await _service.CreateAsync(nulo);
            Assert.False(rNulo.Success);
            Assert.Equal("VALIDATION_ERROR", rNulo.ErrorCode);

            var productoAjeno = CrearCompra(detalles: new[] { (3, 1m, 10m) });
            var rAjeno = await _service.CreateAsync(productoAjeno);
            Assert.False(rAjeno.Success);
            Assert.Equal("NOT_FOUND", rAjeno.ErrorCode);

            var productoCero = CrearCompra(detalles: new[] { (0, 1m, 10m) });
            var rCero = await _service.CreateAsync(productoCero);
            Assert.False(rCero.Success);
            Assert.Equal("NOT_FOUND", rCero.ErrorCode);

            var cantidadCero = CrearCompra(detalles: new[] { (1, 0m, 10m) });
            var rCantidad = await _service.CreateAsync(cantidadCero);
            Assert.False(rCantidad.Success);
            Assert.Contains("cantidad", rCantidad.ErrorMessage);

            var precioCero = CrearCompra(detalles: new[] { (1, 1m, 0m) });
            var rPrecio = await _service.CreateAsync(precioCero);
            Assert.False(rPrecio.Success);
            Assert.Contains("precio unitario", rPrecio.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_CotizacionCero_DevuelveValidacion()
        {
            await SembrarBaseAsync(tasa: 0m);

            var result = await _service.CreateAsync(CrearCompra());

            Assert.False(result.Success);
            Assert.Contains("cotización", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_SinMonedaEnBase_DevuelveDatabaseError()
        {
            await SembrarBaseAsync(sembrarMoneda: false);

            var result = await _service.CreateAsync(CrearCompra());

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_SiStockFalla_DevuelveElErrorYNoAceptaStockMock()
        {
            await SembrarBaseAsync();
            var stockMock = new Mock<IStockService>();
            stockMock.Setup(s => s.RegistrarEntradaCompraAsync(It.IsAny<CompraProducto>(), It.IsAny<CompraProductoDetalle>()))
                .ReturnsAsync(OperationResult<MovimientoStock>.Failure("Stock caído", "DATABASE_ERROR"));
            var service = CrearServicio(stockService: stockMock.Object);

            var result = await service.CreateAsync(CrearCompra());

            Assert.False(result.Success);
            Assert.Equal("Stock caído", result.ErrorMessage);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_CuandoFalla_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            DbContext.Dispose();

            var result = await _service.CreateAsync(CrearCompra());

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateYRange_NoEstanSoportados()
        {
            var update = await _service.UpdateAsync(CrearCompra());
            Assert.False(update.Success);
            Assert.Equal("VALIDATION_ERROR", update.ErrorCode);

            var createRange = await _service.CreateRangeAsync(new List<CompraProducto> { CrearCompra() });
            Assert.False(createRange.Success);
            Assert.Equal("VALIDATION_ERROR", createRange.ErrorCode);

            var updateRange = await _service.UpdateRangeAsync(new List<CompraProducto> { CrearCompra() });
            Assert.False(updateRange.Success);
            Assert.Equal("VALIDATION_ERROR", updateRange.ErrorCode);
        }

        [Fact]
        public async Task GetAllAsync_IncluyeDetallesYAislaPorLicencia()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(1, 1, detalles: new[] { (1, 2m, 100m) }));
            await AddTestDataAsync(CrearCompraMinima(2, 2, detalles: new[] { (3, 1m, 20m) }));

            var result = await _service.GetAllAsync();

            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(1, result.Data[0].Id);
            Assert.Single(result.Data[0].Detalles);
            Assert.Equal(1, result.Data[0].IdLicencia);
        }

        [Fact]
        public async Task GetAllAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetAllAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_FiltraCampaniaActivaYSinCampaniaDevuelveVacio()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(1, 1, detalles: new[] { (1, 2m, 100m) }));

            var conCampania = await _service.GetAllByCamapniaAsync();
            Assert.True(conCampania.Success);
            Assert.Single(conCampania.Data);

            var serviceSinCampania = CrearServicio(CrearUserContext(idCampania: null));
            var sinCampania = await serviceSinCampania.GetAllByCamapniaAsync();
            Assert.True(sinCampania.Success);
            Assert.Empty(sinCampania.Data);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetAllByCamapniaAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_IncluyeDetallesYAjenoNotFound()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(1, 1, detalles: new[] { (1, 2m, 100m) }));
            await AddTestDataAsync(CrearCompraMinima(2, 2));

            var propio = await _service.GetByIdAsync(1);
            Assert.True(propio.Success);
            Assert.Equal(1, propio.Data!.Id);
            Assert.Single(propio.Data.Detalles);

            var ajeno = await _service.GetByIdAsync(2);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var inexistente = await _service.GetByIdAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Eliminación / anulación
        // ============================================================

        [Fact]
        public async Task DeleteAsync_ConDetallesYGasto_RevierteStockBorraGastoYConservaMovimientos()
        {
            await SembrarBaseAsync();
            var creada = (await _service.CreateAsync(CrearCompra(detalles: new[] { (1, 4m, 50m) }))).Data!;
            var detalleId = creada.Detalles.Single().Id;
            var gastoId = creada.IdGasto!.Value;

            var result = await _service.DeleteAsync(creada.Id);

            Assert.True(result.Success);
            Assert.Equal(0, await DbContext.ComprasProducto.CountAsync());
            Assert.Equal(0, await DbContext.ComprasProductoDetalle.CountAsync());
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
            Assert.Equal(0m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);

            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            var devolucion = movimientos[1];
            Assert.Equal(TipoMovimientoStockEnum.Devolucion, devolucion.Tipo);
            Assert.Equal(-4m, devolucion.Cantidad);
            Assert.Null(devolucion.IdCompraProducto);
            Assert.Null(devolucion.IdCompraProductoDetalle);
            Assert.Equal(DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()), devolucion.Fecha);
            Assert.Equal("Reversión de compra: Glifosato", devolucion.Observacion);
            Assert.NotEqual(0, gastoId);
        }

        [Fact]
        public async Task DeleteAsync_SinDetallesNiGasto_BorraLaCompra()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(50));

            var result = await _service.DeleteAsync(50);

            Assert.True(result.Success);
            Assert.Equal(0, await DbContext.ComprasProducto.CountAsync());
        }

        [Fact]
        public async Task DeleteAsync_ConGastoInexistente_BorraLaCompra()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(51, idGasto: 999));

            var result = await _service.DeleteAsync(51);

            Assert.True(result.Success);
            Assert.Equal(0, await DbContext.ComprasProducto.CountAsync());
        }

        [Fact]
        public async Task DeleteAsync_InexistenteOAjeno_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(60, idLicencia: 2));

            var ajeno = await _service.DeleteAsync(60);
            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);

            var inexistente = await _service.DeleteAsync(999);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_SiReversionFalla_DevuelveError()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(52, detalles: new[] { (1, 2m, 10m) }));
            var stockMock = new Mock<IStockService>();
            stockMock.Setup(s => s.RegistrarReversionCompraAsync(
                    It.IsAny<CompraProducto>(), It.IsAny<CompraProductoDetalle>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(OperationResult<MovimientoStock>.Failure("No reversible", "DATABASE_ERROR"));
            var service = CrearServicio(stockService: stockMock.Object);

            var result = await service.DeleteAsync(52);

            Assert.False(result.Success);
            Assert.Equal("No reversible", result.ErrorMessage);
            Assert.Equal(1, await DbContext.ComprasProducto.CountAsync());
        }

        [Fact]
        public async Task DeleteAsync_CampaniaInexistenteOFinalizada_CancelaEliminacion()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(CrearCompraMinima(70, detalles: new[] { (1, 1m, 10m) }));
            var stockMock = new Mock<IStockService>();
            stockMock.Setup(s => s.RegistrarReversionCompraAsync(
                    It.IsAny<CompraProducto>(), It.IsAny<CompraProductoDetalle>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(OperationResult<MovimientoStock>.SuccessResult(new MovimientoStock()));

            // La compra 70 apunta a la campaña 1, que existe y está en curso: control positivo.
            var service = CrearServicio(stockService: stockMock.Object);
            Assert.True((await service.DeleteAsync(70)).Success);

            // Campaña inexistente: no se elimina ni revierte stock.
            var compraCampaniaInexistente = CrearCompraMinima(71, detalles: new[] { (1, 1m, 10m) });
            compraCampaniaInexistente.IdCampania = 999;
            await AddTestDataAsync(compraCampaniaInexistente);
            var inexistente = await service.DeleteAsync(71);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.Equal(1, await DbContext.ComprasProducto.CountAsync(c => c.Id == 71));

            // Campaña finalizada/cancelada: rechaza eliminación.
            await AddTestDataAsync(new Campania
            {
                Id = 3, Nombre = "Finalizada", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Finalizada
            });
            await AddTestDataAsync(new Campania
            {
                Id = 4, Nombre = "Cancelada", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Cancelada
            });
            var compraFinalizada = CrearCompraMinima(72, detalles: new[] { (1, 1m, 10m) });
            compraFinalizada.IdCampania = 3;
            await AddTestDataAsync(compraFinalizada);
            var finalizada = await service.DeleteAsync(72);
            Assert.Equal("VALIDATION_ERROR", finalizada.ErrorCode);

            var compraCancelada = CrearCompraMinima(73, detalles: new[] { (1, 1m, 10m) });
            compraCancelada.IdCampania = 4;
            await AddTestDataAsync(compraCancelada);
            var cancelada = await service.DeleteAsync(73);
            Assert.Equal("VALIDATION_ERROR", cancelada.ErrorCode);

            stockMock.Verify(s => s.RegistrarReversionCompraAsync(
                It.IsAny<CompraProducto>(), It.IsAny<CompraProductoDetalle>(), It.IsAny<DateOnly>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }
    }
}
