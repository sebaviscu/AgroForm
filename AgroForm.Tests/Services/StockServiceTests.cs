using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class StockServiceTests : ServiceTestBase
    {
        private IStockService _service = null!;

        public StockServiceTests()
        {
            _service = GetService<IStockService>();
        }

        private StockService CrearServicio(IUserContext? userContext = null)
        {
            var user = userContext ?? GetService<IUserContext>();
            var depositoService = new DepositoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Deposito>>.Instance,
                user);
            return new StockService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<MovimientoStock>>.Instance,
                user,
                depositoService);
        }

        private IUserContext CrearUserContext(int? idLicencia = 1, int? idCampania = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            mock.SetupGet(u => u.User).Returns(TestUserAuth);
            return mock.Object;
        }

        private async Task SembrarBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.EnCurso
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
                Nombre = "Sucursal",
                Activo = true,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Deposito
            {
                Id = 3,
                Nombre = "Ajeno",
                Activo = true,
                IdLicencia = 2
            });
        }

        private static Siembra CrearSiembra(
            int id = 10,
            int? idProducto = 1,
            decimal? cantidad = 5m,
            int? idDeposito = 1,
            DateTime? fecha = null)
            => new()
            {
                Id = id,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdCampania = 1,
                Fecha = fecha ?? new DateTime(2026, 12, 20, 8, 0, 0),
                IdProductoStock = idProducto,
                CantidadProductoStock = cantidad,
                IdDepositoStock = idDeposito
            };

        private async Task<StockProductoDeposito> AgregarStockAsync(int id, int idProducto, int idDeposito, decimal cantidad)
        {
            var stock = new StockProductoDeposito
            {
                Id = id,
                IdLicencia = 1,
                IdProducto = idProducto,
                IdDeposito = idDeposito,
                Cantidad = cantidad
            };
            await AddTestDataAsync(stock);
            return stock;
        }

        private async Task<MovimientoStock> AgregarMovimientoAsync(
            int id,
            int idProducto,
            int idDeposito,
            decimal cantidad,
            TipoMovimientoStockEnum tipo = TipoMovimientoStockEnum.Ajuste,
            int? idLabor = null,
            int? idTipoActividad = null,
            decimal? costoUnitario = null)
        {
            var movimiento = new MovimientoStock
            {
                Id = id,
                IdLicencia = 1,
                IdProducto = idProducto,
                IdDeposito = idDeposito,
                Tipo = tipo,
                Cantidad = cantidad,
                CostoUnitario = costoUnitario,
                IdMoneda = (int)Monedas.Peso,
                IdCampania = 1,
                IdLabor = idLabor,
                IdTipoActividad = idTipoActividad,
                Fecha = new DateOnly(2026, 12, 20)
            };
            await AddTestDataAsync(movimiento);
            return movimiento;
        }

        // ============================================================
        // Consultas
        // ============================================================

        [Fact]
        public async Task GetStockAsync_DevuelveSoloLicenciaActualConNombresYFiltros()
        {
            await SembrarBaseAsync();
            await AgregarStockAsync(1, 1, 1, 10);
            await AgregarStockAsync(2, 2, 2, -3);
            await AgregarStockAsync(3, 3, 3, 5);

            var todos = await _service.GetStockAsync();
            Assert.True(todos.Success);
            Assert.Equal(2, todos.Data.Count);
            Assert.All(todos.Data, s => Assert.Equal(1, s.IdLicencia));
            Assert.Equal("Glifosato", todos.Data[0].Producto?.Nombre);
            Assert.Equal("Principal", todos.Data[0].Deposito?.Nombre);

            var porProducto = await _service.GetStockAsync(idProducto: 1);
            Assert.True(porProducto.Success);
            Assert.Single(porProducto.Data);
            Assert.Equal(1, porProducto.Data[0].IdProducto);

            var porDeposito = await _service.GetStockAsync(idDeposito: 2);
            Assert.True(porDeposito.Success);
            Assert.Single(porDeposito.Data);
            Assert.Equal(2, porDeposito.Data[0].IdDeposito);
        }

        [Fact]
        public async Task GetStockAsync_ProductoODepositoAjeno_DevuelveNotFound()
        {
            await SembrarBaseAsync();

            var productoAjeno = await _service.GetStockAsync(idProducto: 3);
            Assert.False(productoAjeno.Success);
            Assert.Equal("NOT_FOUND", productoAjeno.ErrorCode);

            var productoInvalido = await _service.GetStockAsync(idProducto: 0);
            Assert.False(productoInvalido.Success);
            Assert.Equal("NOT_FOUND", productoInvalido.ErrorCode);

            var depositoAjeno = await _service.GetStockAsync(idDeposito: 3);
            Assert.False(depositoAjeno.Success);
            Assert.Equal("NOT_FOUND", depositoAjeno.ErrorCode);

            var depositoInvalido = await _service.GetStockAsync(idDeposito: 0);
            Assert.False(depositoInvalido.Success);
            Assert.Equal("NOT_FOUND", depositoInvalido.ErrorCode);
        }

        [Fact]
        public async Task GetStockAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetStockAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task BuscarAsync_FiltraPorProductoDepositoCampaniaYTipo()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 1, 1, 2, TipoMovimientoStockEnum.Compra);
            await AgregarMovimientoAsync(2, 1, 1, -1, TipoMovimientoStockEnum.Consumo);
            await AgregarMovimientoAsync(3, 2, 2, 3, TipoMovimientoStockEnum.Ajuste);

            var todos = await _service.BuscarAsync();
            Assert.True(todos.Success);
            Assert.Equal(3, todos.Data.Count);

            var porProducto = await _service.BuscarAsync(idProducto: 1);
            Assert.True(porProducto.Success);
            Assert.Equal(2, porProducto.Data.Count);

            var porDeposito = await _service.BuscarAsync(idDeposito: 2);
            Assert.True(porDeposito.Success);
            Assert.Single(porDeposito.Data);

            var porCampania = await _service.BuscarAsync(idCampania: 1);
            Assert.True(porCampania.Success);
            Assert.Equal(3, porCampania.Data.Count);

            var porTipo = await _service.BuscarAsync(tipo: TipoMovimientoStockEnum.Consumo);
            Assert.True(porTipo.Success);
            Assert.Single(porTipo.Data);
            Assert.Equal(-1, porTipo.Data[0].Cantidad);
        }

        [Fact]
        public async Task BuscarAsync_FiltrosAjenos_DevuelvenNotFound()
        {
            await SembrarBaseAsync();

            var producto = await _service.BuscarAsync(idProducto: 3);
            Assert.False(producto.Success);
            Assert.Equal("NOT_FOUND", producto.ErrorCode);

            var deposito = await _service.BuscarAsync(idDeposito: 3);
            Assert.False(deposito.Success);
            Assert.Equal("NOT_FOUND", deposito.ErrorCode);

            var campania = await _service.BuscarAsync(idCampania: 2);
            Assert.False(campania.Success);
            Assert.Equal("NOT_FOUND", campania.ErrorCode);

            var campaniaCero = await _service.BuscarAsync(idCampania: 0);
            Assert.False(campaniaCero.Success);
            Assert.Equal("NOT_FOUND", campaniaCero.ErrorCode);
        }

        [Fact]
        public async Task BuscarAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.BuscarAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_PropioDevuelveConNavegacionesYAjenoNotFound()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 1, 1, 2);

            var propio = await _service.GetByIdAsync(1);
            Assert.True(propio.Success);
            Assert.Equal("Glifosato", propio.Data!.Producto?.Nombre);
            Assert.Equal("Principal", propio.Data.Deposito?.Nombre);
            Assert.Equal("2026/27", propio.Data.Campania?.Nombre);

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

        [Fact]
        public async Task GetAllWithDetailsYGetByIdWithDetails_DeleganEnBusqueda()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 1, 1, 2);

            var todos = await _service.GetAllWithDetailsAsync();
            Assert.True(todos.Success);
            Assert.Single(todos.Data);

            var uno = await _service.GetByIdWithDetailsAsync(1);
            Assert.True(uno.Success);
            Assert.Equal(1, uno.Data!.Id);
        }

        // ============================================================
        // Ajustes
        // ============================================================

        [Fact]
        public async Task RegistrarAjusteAsync_PositivoSobreStockExistente_ActualizaSaldoYMovimiento()
        {
            await SembrarBaseAsync();
            await AgregarStockAsync(1, 1, 1, 5);

            var result = await _service.RegistrarAjusteAsync(1, 1, 2.5m, "  Conteo físico  ");

            Assert.True(result.Success);
            var movimiento = result.Data!;
            Assert.Equal(TipoMovimientoStockEnum.Ajuste, movimiento.Tipo);
            Assert.Equal(2.5m, movimiento.Cantidad);
            Assert.Equal(100m, movimiento.CostoUnitario);
            Assert.Equal(250m, movimiento.CostoTotal);
            Assert.Equal(1, movimiento.IdCampania);
            Assert.Equal((int)Monedas.Peso, movimiento.IdMoneda);
            Assert.Equal("Conteo físico", movimiento.Observacion);
            Assert.Equal(DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()), movimiento.Fecha);
            Assert.Equal(1, movimiento.IdLicencia);
            Assert.Equal(TestUserAuth.UserName, movimiento.RegistrationUser);
            Assert.Equal(7.5m, (await DbContext.StocksProductoDeposito.FirstAsync(s => s.Id == 1)).Cantidad);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_NegativoSinStockPrevio_PermiteNegativo()
        {
            await SembrarBaseAsync();

            var result = await _service.RegistrarAjusteAsync(2, null, -3m, "Merma");

            Assert.True(result.Success);
            Assert.Equal(-3m, result.Data!.Cantidad);
            Assert.Null(result.Data.CostoUnitario);
            Assert.Null(result.Data.CostoTotal);
            Assert.Equal(1, result.Data.IdDeposito);
            var stock = await DbContext.StocksProductoDeposito.SingleAsync();
            Assert.Equal(-3m, stock.Cantidad);
            Assert.Equal(1, stock.IdDeposito);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_SinCostoReferencia_UsaUltimoCostoDeCompra()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 2, 1, 4, TipoMovimientoStockEnum.Compra, costoUnitario: 25m);

            var result = await _service.RegistrarAjusteAsync(2, 1, 2m, "Ajuste");

            Assert.True(result.Success);
            Assert.Equal(25m, result.Data!.CostoUnitario);
            Assert.Equal(50m, result.Data.CostoTotal);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_SinDepositos_CreaDepositoPredeterminado()
        {
            await AddTestDataAsync(new Campania { Id = 1, Nombre = "2026/27", IdLicencia = 1 });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                IdLicencia = 1
            });

            var result = await _service.RegistrarAjusteAsync(1, null, 1m, "Inicial");

            Assert.True(result.Success);
            var deposito = await DbContext.Depositos.SingleAsync();
            Assert.Equal("Depósito principal", deposito.Nombre);
            Assert.Equal(deposito.Id, result.Data!.IdDeposito);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_DatosInvalidos_DevuelvenError()
        {
            await SembrarBaseAsync();

            var cero = await _service.RegistrarAjusteAsync(1, 1, 0m, "Motivo");
            Assert.False(cero.Success);
            Assert.Equal("VALIDATION_ERROR", cero.ErrorCode);

            var sinMotivo = await _service.RegistrarAjusteAsync(1, 1, 1m, " ");
            Assert.False(sinMotivo.Success);
            Assert.Equal("VALIDATION_ERROR", sinMotivo.ErrorCode);

            var productoAjeno = await _service.RegistrarAjusteAsync(3, 1, 1m, "Motivo");
            Assert.False(productoAjeno.Success);
            Assert.Equal("NOT_FOUND", productoAjeno.ErrorCode);

            var productoInvalido = await _service.RegistrarAjusteAsync(0, 1, 1m, "Motivo");
            Assert.False(productoInvalido.Success);
            Assert.Equal("NOT_FOUND", productoInvalido.ErrorCode);

            var depositoAjeno = await _service.RegistrarAjusteAsync(1, 3, 1m, "Motivo");
            Assert.False(depositoAjeno.Success);
            Assert.Equal("NOT_FOUND", depositoAjeno.ErrorCode);

            var depositoInvalido = await _service.RegistrarAjusteAsync(1, 0, 1m, "Motivo");
            Assert.False(depositoInvalido.Success);
            Assert.Equal("NOT_FOUND", depositoInvalido.ErrorCode);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_ObservacionLarga_SeTrunca()
        {
            await SembrarBaseAsync();

            var result = await _service.RegistrarAjusteAsync(1, 1, 1m, new string('x', 600));

            Assert.True(result.Success);
            Assert.Equal(500, result.Data!.Observacion!.Length);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_SinCampaniaActiva_DevuelveNoCampaign()
        {
            await SembrarBaseAsync();
            var service = CrearServicio(CrearUserContext(idCampania: null));

            var result = await service.RegistrarAjusteAsync(1, 1, 1m, "Motivo");

            Assert.False(result.Success);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_CampaniaAjeno_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var service = CrearServicio(CrearUserContext(idCampania: 2));

            var result = await service.RegistrarAjusteAsync(1, 1, 1m, "Motivo");

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RegistrarAjusteAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.RegistrarAjusteAsync(1, 1, 1m, "Motivo");

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Transferencias
        // ============================================================

        [Fact]
        public async Task RegistrarTransferenciaAsync_ValidaGeneraDosMovimientosYActualizaAmbosSaldos()
        {
            await SembrarBaseAsync();
            await AgregarStockAsync(1, 1, 1, 10);

            var result = await _service.RegistrarTransferenciaAsync(1, 1, 2, 15m, "Mudanza");

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.Count);
            var salida = result.Data.Single(m => m.IdDeposito == 1);
            var entrada = result.Data.Single(m => m.IdDeposito == 2);
            Assert.Equal(TipoMovimientoStockEnum.Transferencia, salida.Tipo);
            Assert.Equal(-15m, salida.Cantidad);
            Assert.Equal(15m, entrada.Cantidad);
            Assert.Equal(100m, salida.CostoUnitario);
            Assert.Equal(1500m, entrada.CostoTotal);
            Assert.Equal("Mudanza", salida.Observacion);
            Assert.Equal(DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()), salida.Fecha);

            var stocks = await DbContext.StocksProductoDeposito.OrderBy(s => s.IdDeposito).ToListAsync();
            Assert.Equal(2, stocks.Count);
            Assert.Equal(-5m, stocks[0].Cantidad);
            Assert.Equal(15m, stocks[1].Cantidad);
        }

        [Fact]
        public async Task RegistrarTransferenciaAsync_SinObservacion_UsaTextoPorDefecto()
        {
            await SembrarBaseAsync();

            var result = await _service.RegistrarTransferenciaAsync(1, 1, 2, 1m, null);

            Assert.True(result.Success);
            Assert.All(result.Data, m => Assert.Equal("Transferencia entre depósitos", m.Observacion));
        }

        [Fact]
        public async Task RegistrarTransferenciaAsync_DatosInvalidos_DevuelvenError()
        {
            await SembrarBaseAsync();

            var cantidad = await _service.RegistrarTransferenciaAsync(1, 1, 2, 0m, "x");
            Assert.False(cantidad.Success);
            Assert.Equal("VALIDATION_ERROR", cantidad.ErrorCode);

            var iguales = await _service.RegistrarTransferenciaAsync(1, 1, 1, 1m, "x");
            Assert.False(iguales.Success);
            Assert.Equal("VALIDATION_ERROR", iguales.ErrorCode);

            var origenInvalido = await _service.RegistrarTransferenciaAsync(1, 0, 2, 1m, "x");
            Assert.False(origenInvalido.Success);
            Assert.Equal("VALIDATION_ERROR", origenInvalido.ErrorCode);

            var productoAjeno = await _service.RegistrarTransferenciaAsync(3, 1, 2, 1m, "x");
            Assert.False(productoAjeno.Success);
            Assert.Equal("NOT_FOUND", productoAjeno.ErrorCode);

            var origenAjeno = await _service.RegistrarTransferenciaAsync(1, 3, 2, 1m, "x");
            Assert.False(origenAjeno.Success);
            Assert.Equal("NOT_FOUND", origenAjeno.ErrorCode);

            var destinoAjeno = await _service.RegistrarTransferenciaAsync(1, 1, 3, 1m, "x");
            Assert.False(destinoAjeno.Success);
            Assert.Equal("NOT_FOUND", destinoAjeno.ErrorCode);
        }

        [Fact]
        public async Task RegistrarTransferenciaAsync_SinCampaniaActiva_DevuelveNoCampaign()
        {
            await SembrarBaseAsync();
            var service = CrearServicio(CrearUserContext(idCampania: null));

            var result = await service.RegistrarTransferenciaAsync(1, 1, 2, 1m, "x");

            Assert.False(result.Success);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
        }

        [Fact]
        public async Task RegistrarTransferenciaAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.RegistrarTransferenciaAsync(1, 1, 2, 1m, "x");

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Compras (entrada y reversión)
        // ============================================================

        private static CompraProducto CrearCompra(int id = 10, int idDeposito = 1, int idCampania = 1)
            => new()
            {
                Id = id,
                IdLicencia = 1,
                Fecha = new DateOnly(2026, 12, 21),
                IdDeposito = idDeposito,
                IdCampania = idCampania,
                IdMoneda = (int)Monedas.Peso
            };

        private static CompraProductoDetalle CrearDetalle(int id = 11, int idProducto = 1, decimal cantidad = 4m, decimal precio = 50m)
            => new()
            {
                Id = id,
                IdLicencia = 1,
                IdProducto = idProducto,
                Cantidad = cantidad,
                PrecioUnitario = precio,
                Subtotal = cantidad * precio
            };

        [Fact]
        public async Task RegistrarEntradaCompraAsync_Valida_SumaStockYRegistraMovimientoCompra()
        {
            await SembrarBaseAsync();
            var compra = CrearCompra();
            var detalle = CrearDetalle();

            var result = await _service.RegistrarEntradaCompraAsync(compra, detalle);

            Assert.True(result.Success);
            var movimiento = result.Data!;
            Assert.Equal(TipoMovimientoStockEnum.Compra, movimiento.Tipo);
            Assert.Equal(4m, movimiento.Cantidad);
            Assert.Equal(50m, movimiento.CostoUnitario);
            Assert.Equal(200m, movimiento.CostoTotal);
            Assert.Equal(10, movimiento.IdCompraProducto);
            Assert.Equal(11, movimiento.IdCompraProductoDetalle);
            Assert.Equal(new DateOnly(2026, 12, 21), movimiento.Fecha);
            Assert.Equal("Compra de Glifosato", movimiento.Observacion);
            Assert.Equal(4m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task RegistrarEntradaCompraAsync_DatosInvalidos_DevuelvenError()
        {
            await SembrarBaseAsync();

            var nula = await _service.RegistrarEntradaCompraAsync(null!, CrearDetalle());
            Assert.False(nula.Success);
            Assert.Equal("VALIDATION_ERROR", nula.ErrorCode);

            var detalleNulo = await _service.RegistrarEntradaCompraAsync(CrearCompra(), null!);
            Assert.False(detalleNulo.Success);
            Assert.Equal("VALIDATION_ERROR", detalleNulo.ErrorCode);

            var idCero = await _service.RegistrarEntradaCompraAsync(CrearCompra(id: 0), CrearDetalle());
            Assert.False(idCero.Success);
            Assert.Equal("VALIDATION_ERROR", idCero.ErrorCode);

            var cantidadCero = await _service.RegistrarEntradaCompraAsync(CrearCompra(), CrearDetalle(cantidad: 0m));
            Assert.False(cantidadCero.Success);
            Assert.Equal("VALIDATION_ERROR", cantidadCero.ErrorCode);

            var productAjeno = await _service.RegistrarEntradaCompraAsync(CrearCompra(), CrearDetalle(idProducto: 3));
            Assert.False(productAjeno.Success);
            Assert.Equal("NOT_FOUND", productAjeno.ErrorCode);

            var depositoAjeno = await _service.RegistrarEntradaCompraAsync(CrearCompra(idDeposito: 3), CrearDetalle());
            Assert.False(depositoAjeno.Success);
            Assert.Equal("NOT_FOUND", depositoAjeno.ErrorCode);

            var campaniaAjena = await _service.RegistrarEntradaCompraAsync(CrearCompra(idCampania: 2), CrearDetalle());
            Assert.False(campaniaAjena.Success);
            Assert.Equal("NOT_FOUND", campaniaAjena.ErrorCode);
        }

        [Fact]
        public async Task RegistrarEntradaCompraAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.RegistrarEntradaCompraAsync(CrearCompra(), CrearDetalle());

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RegistrarReversionCompraAsync_Valida_RestaStockYRegistraDevolucion()
        {
            await SembrarBaseAsync();
            await AgregarStockAsync(1, 1, 1, 2);
            var compra = CrearCompra();
            var detalle = CrearDetalle();

            var result = await _service.RegistrarReversionCompraAsync(compra, detalle, new DateOnly(2026, 12, 23));

            Assert.True(result.Success);
            var movimiento = result.Data!;
            Assert.Equal(TipoMovimientoStockEnum.Devolucion, movimiento.Tipo);
            Assert.Equal(-4m, movimiento.Cantidad);
            Assert.Equal(50m, movimiento.CostoUnitario);
            Assert.Equal(200m, movimiento.CostoTotal);
            Assert.Equal(new DateOnly(2026, 12, 23), movimiento.Fecha);
            Assert.Equal(-2m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task RegistrarReversionCompraAsync_DatosInvalidos_DevuelvenError()
        {
            await SembrarBaseAsync();

            var nula = await _service.RegistrarReversionCompraAsync(null!, CrearDetalle(), DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()));
            Assert.False(nula.Success);
            Assert.Equal("VALIDATION_ERROR", nula.ErrorCode);

            var detalleNulo = await _service.RegistrarReversionCompraAsync(CrearCompra(), null!, DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()));
            Assert.False(detalleNulo.Success);
            Assert.Equal("VALIDATION_ERROR", detalleNulo.ErrorCode);

            var productoAjeno = await _service.RegistrarReversionCompraAsync(CrearCompra(), CrearDetalle(idProducto: 3), DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()));
            Assert.False(productoAjeno.Success);
            Assert.Equal("NOT_FOUND", productoAjeno.ErrorCode);

            var depositoAjeno = await _service.RegistrarReversionCompraAsync(CrearCompra(idDeposito: 3), CrearDetalle(), DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()));
            Assert.False(depositoAjeno.Success);
            Assert.Equal("NOT_FOUND", depositoAjeno.ErrorCode);

            var campaniaAjena = await _service.RegistrarReversionCompraAsync(CrearCompra(idCampania: 2), CrearDetalle(), DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()));
            Assert.False(campaniaAjena.Success);
            Assert.Equal("NOT_FOUND", campaniaAjena.ErrorCode);
        }

        [Fact]
        public async Task RegistrarReversionCompraAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.RegistrarReversionCompraAsync(CrearCompra(), CrearDetalle(), new DateOnly(2026, 12, 23));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        // ============================================================
        // Consumo desde labores
        // ============================================================

        [Fact]
        public async Task ValidarConsumoLaborAsync_SinProductoNiCantidad_EsValido()
        {
            await SembrarBaseAsync();

            var sinInterfaz = await _service.ValidarConsumoLaborAsync(new Riego());
            Assert.True(sinInterfaz.Success);

            var sinDatos = await _service.ValidarConsumoLaborAsync(CrearSiembra(idProducto: null, cantidad: null));
            Assert.True(sinDatos.Success);
        }

        [Fact]
        public async Task ValidarConsumoLaborAsync_CantidadSinProducto_DevuelveValidacion()
        {
            await SembrarBaseAsync();

            var result = await _service.ValidarConsumoLaborAsync(CrearSiembra(idProducto: null, cantidad: 3m, idDeposito: null));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ValidarConsumoLaborAsync_ProductoSinCantidadOInvalida_DevuelveValidacion()
        {
            await SembrarBaseAsync();

            foreach (var cantidad in new decimal?[] { null, 0m, -1m })
            {
                var result = await _service.ValidarConsumoLaborAsync(CrearSiembra(cantidad: cantidad));
                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            }
        }

        [Fact]
        public async Task ValidarConsumoLaborAsync_ProductoODepositoAjeno_DevuelveNotFound()
        {
            await SembrarBaseAsync();

            var producto = await _service.ValidarConsumoLaborAsync(CrearSiembra(idProducto: 3));
            Assert.False(producto.Success);
            Assert.Equal("NOT_FOUND", producto.ErrorCode);

            var deposito = await _service.ValidarConsumoLaborAsync(CrearSiembra(idDeposito: 3));
            Assert.False(deposito.Success);
            Assert.Equal("NOT_FOUND", deposito.ErrorCode);
        }

        [Fact]
        public async Task ValidarConsumoLaborAsync_ValidaConDepositoExplicitoONulo()
        {
            await SembrarBaseAsync();

            Assert.True((await _service.ValidarConsumoLaborAsync(CrearSiembra(idDeposito: 1))).Success);
            Assert.True((await _service.ValidarConsumoLaborAsync(CrearSiembra(idDeposito: null))).Success);
        }

        [Fact]
        public async Task ValidarConsumoLaborAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.ValidarConsumoLaborAsync(CrearSiembra());

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_SinConsumo_NoRegistraMovimientos()
        {
            await SembrarBaseAsync();

            var sinInterfaz = await _service.SincronizarConsumoLaborAsync(new Riego { Id = 10 });
            Assert.True(sinInterfaz.Success);

            var sinDatos = await _service.SincronizarConsumoLaborAsync(CrearSiembra(idProducto: null, cantidad: null));
            Assert.True(sinDatos.Success);
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_LaborSinGuardar_DevuelveValidacion()
        {
            await SembrarBaseAsync();

            var result = await _service.SincronizarConsumoLaborAsync(CrearSiembra(id: 0));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_CampaniaAjena_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra();
            siembra.IdCampania = 2;

            var result = await _service.SincronizarConsumoLaborAsync(siembra);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_Alta_DescuentaStockPermitiendoNegativoYRegistraConsumo()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(cantidad: 7m);
            await _unitOfWorkSaveAsync();

            var result = await _service.SincronizarConsumoLaborAsync(siembra);

            Assert.True(result.Success);
            await _unitOfWorkSaveAsync();

            var movimiento = await DbContext.MovimientosStock.SingleAsync();
            Assert.Equal(TipoMovimientoStockEnum.Consumo, movimiento.Tipo);
            Assert.Equal(-7m, movimiento.Cantidad);
            Assert.Equal(10, movimiento.IdLabor);
            Assert.Equal((int)TipoActividadEnum.Siembra, movimiento.IdTipoActividad);
            Assert.Equal(1, movimiento.IdCampania);
            Assert.Equal(100m, movimiento.CostoUnitario);
            Assert.Equal(700m, movimiento.CostoTotal);
            Assert.Equal("Consumo por labor", movimiento.Observacion);
            Assert.Equal(DateOnly.FromDateTime(new DateTime(2026, 12, 20)), movimiento.Fecha);
            Assert.Equal(-7m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_DepositoNulo_UsaYCreaPredeterminado()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Producto
            {
                Id = 1,
                Nombre = "Glifosato",
                Tipo = TipoProductoStockEnum.Agroquimico,
                CostoReferencia = 100m,
                IdLicencia = 1
            });
            var siembra = CrearSiembra(idDeposito: null, cantidad: 2m);

            var result = await _service.SincronizarConsumoLaborAsync(siembra);
            await _unitOfWorkSaveAsync();

            Assert.True(result.Success);
            var deposito = await DbContext.Depositos.SingleAsync();
            var movimiento = await DbContext.MovimientosStock.SingleAsync();
            Assert.Equal(deposito.Id, movimiento.IdDeposito);
            Assert.Equal("Depósito principal", deposito.Nombre);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_FechaPorDefecto_UsaFechaArgentina()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(fecha: DateTime.MinValue);

            var result = await _service.SincronizarConsumoLaborAsync(siembra);
            await _unitOfWorkSaveAsync();

            Assert.True(result.Success);
            var movimiento = await DbContext.MovimientosStock.SingleAsync();
            Assert.Equal(DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()), movimiento.Fecha);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_Repetido_NoDuplicaMovimientos()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(cantidad: 5m);

            Assert.True((await _service.SincronizarConsumoLaborAsync(siembra)).Success);
            await _unitOfWorkSaveAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(siembra)).Success);
            await _unitOfWorkSaveAsync();

            Assert.Equal(1, await DbContext.MovimientosStock.CountAsync());
            Assert.Equal(-5m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_EditarCantidad_AjustaDiferenciaConAjuste()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 5m))).Success);
            await _unitOfWorkSaveAsync();

            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 8m))).Success);
            await _unitOfWorkSaveAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 6m))).Success);
            await _unitOfWorkSaveAsync();

            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(3, movimientos.Count);
            Assert.Equal(TipoMovimientoStockEnum.Consumo, movimientos[0].Tipo);
            Assert.Equal(-5m, movimientos[0].Cantidad);
            Assert.Equal(TipoMovimientoStockEnum.Ajuste, movimientos[1].Tipo);
            Assert.Equal(-3m, movimientos[1].Cantidad);
            Assert.Equal("Ajuste de consumo por edición de labor", movimientos[1].Observacion);
            Assert.Equal(TipoMovimientoStockEnum.Ajuste, movimientos[2].Tipo);
            Assert.Equal(2m, movimientos[2].Cantidad);
            Assert.Equal(-6m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_EditarProductoReverteAnteriorYConsumeNuevo()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 5m))).Success);
            await _unitOfWorkSaveAsync();

            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(idProducto: 2, cantidad: 3m))).Success);
            await _unitOfWorkSaveAsync();

            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(3, movimientos.Count);
            Assert.Contains(movimientos, m => m.IdProducto == 1 && m.Tipo == TipoMovimientoStockEnum.Devolucion && m.Cantidad == 5m);
            Assert.Contains(movimientos, m => m.IdProducto == 2 && m.Tipo == TipoMovimientoStockEnum.Consumo && m.Cantidad == -3m);
            var stock1 = await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdProducto == 1);
            var stock2 = await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdProducto == 2);
            Assert.Equal(0m, stock1.Cantidad);
            Assert.Equal(-3m, stock2.Cantidad);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_EditarDepositoReverteYConsumeEnNuevo()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 5m))).Success);
            await _unitOfWorkSaveAsync();

            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 5m, idDeposito: 2))).Success);
            await _unitOfWorkSaveAsync();

            var stock1 = await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdDeposito == 1);
            var stock2 = await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdDeposito == 2);
            Assert.Equal(0m, stock1.Cantidad);
            Assert.Equal(-5m, stock2.Cantidad);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_QuitarProducto_ReverteConsumo()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 5m))).Success);
            await _unitOfWorkSaveAsync();

            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(idProducto: null, cantidad: null))).Success);
            await _unitOfWorkSaveAsync();

            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            Assert.Equal(TipoMovimientoStockEnum.Devolucion, movimientos[1].Tipo);
            Assert.Equal(5m, movimientos[1].Cantidad);
            Assert.Equal(0m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_LuegoDeRevertir_ReconsumirUsaConsumo()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 5m))).Success);
            await _unitOfWorkSaveAsync();
            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(idProducto: null, cantidad: null))).Success);
            await _unitOfWorkSaveAsync();

            Assert.True((await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 2m))).Success);
            await _unitOfWorkSaveAsync();

            var ultimo = await DbContext.MovimientosStock.OrderBy(m => m.Id).LastAsync();
            Assert.Equal(TipoMovimientoStockEnum.Consumo, ultimo.Tipo);
            Assert.Equal(-2m, ultimo.Cantidad);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_DatosInvalidos_DevuelvenError()
        {
            await SembrarBaseAsync();

            var productoAjeno = await _service.SincronizarConsumoLaborAsync(CrearSiembra(idProducto: 3));
            Assert.False(productoAjeno.Success);
            Assert.Equal("NOT_FOUND", productoAjeno.ErrorCode);

            var depositoAjeno = await _service.SincronizarConsumoLaborAsync(CrearSiembra(idDeposito: 3));
            Assert.False(depositoAjeno.Success);
            Assert.Equal("NOT_FOUND", depositoAjeno.ErrorCode);

            var cantidadInvalida = await _service.SincronizarConsumoLaborAsync(CrearSiembra(cantidad: 0m));
            Assert.False(cantidadInvalida.Success);
            Assert.Equal("VALIDATION_ERROR", cantidadInvalida.ErrorCode);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_MovimientoConProductoAjeno_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 3, 1, -1, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);

            var productoAjeno = await _service.SincronizarConsumoLaborAsync(CrearSiembra(idProducto: null, cantidad: null));

            Assert.False(productoAjeno.Success);
            Assert.Equal("NOT_FOUND", productoAjeno.ErrorCode);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_MovimientoConDepositoAjeno_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(2, 1, 3, -1, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);

            var depositoAjeno = await _service.SincronizarConsumoLaborAsync(CrearSiembra(idProducto: null, cantidad: null));

            Assert.False(depositoAjeno.Success);
            Assert.Equal("NOT_FOUND", depositoAjeno.ErrorCode);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_CuandoFalla_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            DbContext.Dispose();

            var result = await _service.SincronizarConsumoLaborAsync(
                CrearSiembra(idProducto: null, cantidad: null));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SincronizarConsumoLaborAsync_SinLicenciaParaDeposito_DevuelveError()
        {
            await SembrarBaseAsync();
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            userContext.SetupGet(u => u.User).Returns(TestUserAuth);
            var service = CrearServicio(userContext.Object);
            var siembra = CrearSiembra(idDeposito: null, cantidad: 2m);

            var result = await service.SincronizarConsumoLaborAsync(siembra);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RevertirConsumoLaborAsync_SinMovimientosOConNetoCero_EsNoOp()
        {
            await SembrarBaseAsync();

            var sinMovimientos = await _service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);
            Assert.True(sinMovimientos.Success);

            await AgregarMovimientoAsync(1, 1, 1, -5, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);
            await AgregarMovimientoAsync(2, 1, 1, 5, TipoMovimientoStockEnum.Devolucion, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);

            var netoCero = await _service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);
            Assert.True(netoCero.Success);
            Assert.Equal(2, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task RevertirConsumoLaborAsync_SinCampaniaActiva_DevuelveNoCampaign()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 1, 1, -5, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);
            var service = CrearServicio(CrearUserContext(idCampania: null));

            var result = await service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
        }

        [Fact]
        public async Task RevertirConsumoLaborAsync_CampaniaAjena_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 1, 1, -5, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);
            var service = CrearServicio(CrearUserContext(idCampania: 2));

            var result = await service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RevertirConsumoLaborAsync_Valido_RestauraStockYEsIdempotente()
        {
            await SembrarBaseAsync();
            await AgregarStockAsync(1, 1, 1, -5);
            await AgregarMovimientoAsync(1, 1, 1, -5, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);

            var result = await _service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);
            Assert.True(result.Success);
            await _unitOfWorkSaveAsync();

            var devolucion = await DbContext.MovimientosStock.OrderBy(m => m.Id).LastAsync();
            Assert.Equal(TipoMovimientoStockEnum.Devolucion, devolucion.Tipo);
            Assert.Equal(5m, devolucion.Cantidad);
            Assert.Equal(10, devolucion.IdLabor);
            Assert.Equal("Reversión de consumo por eliminación de labor", devolucion.Observacion);
            Assert.Equal(0m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);

            var repetido = await _service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);
            Assert.True(repetido.Success);
            Assert.Equal(2, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task RevertirConsumoLaborAsync_ProductoAjeno_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(1, 3, 1, -5, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);

            var productoAjeno = await _service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);

            Assert.False(productoAjeno.Success);
            Assert.Equal("NOT_FOUND", productoAjeno.ErrorCode);
        }

        [Fact]
        public async Task RevertirConsumoLaborAsync_DepositoAjeno_DevuelveNotFound()
        {
            await SembrarBaseAsync();
            await AgregarMovimientoAsync(2, 1, 3, -5, TipoMovimientoStockEnum.Consumo, idLabor: 10, idTipoActividad: (int)TipoActividadEnum.Siembra);

            var depositoAjeno = await _service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);

            Assert.False(depositoAjeno.Success);
            Assert.Equal("NOT_FOUND", depositoAjeno.ErrorCode);
        }

        [Fact]
        public async Task RevertirConsumoLaborAsync_CuandoFalla_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.RevertirConsumoLaborAsync(10, (int)TipoActividadEnum.Siembra);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        private Task<int> _unitOfWorkSaveAsync() => GetService<IUnitOfWork>().SaveAsync();
    }
}
