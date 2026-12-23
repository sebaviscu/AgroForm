using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ActividadConsumoStockTests : ServiceTestBase
    {
        private readonly IActividadService _service;

        public ActividadConsumoStockTests()
        {
            _service = GetService<IActividadService>();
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
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote 2",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja" });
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
            int id = 0,
            int idLote = 1,
            int? idProducto = 1,
            decimal? cantidad = 5m,
            int? idDeposito = 1,
            DateTime? fecha = null)
            => new()
            {
                Id = id,
                IdCampania = 1,
                IdLote = idLote,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = fecha ?? new DateTime(2026, 12, 20, 9, 0, 0),
                Observacion = "Labor",
                IdProductoStock = idProducto,
                CantidadProductoStock = cantidad,
                IdDepositoStock = idDeposito
            };

        [Fact]
        public async Task SaveActividadAsync_SinProducto_NoRegistraConsumo()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(idProducto: null, cantidad: null);

            var result = await _service.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.True(result.Success);
            Assert.Single(await DbContext.Siembras.ToListAsync());
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
            Assert.Equal(0, await DbContext.StocksProductoDeposito.CountAsync());
        }

        [Fact]
        public async Task SaveActividadAsync_ConProductoYDeposito_DescuentaStockPermitiendoNegativo()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(cantidad: 7m);

            var result = await _service.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.True(result.Success);
            var guardada = await DbContext.Siembras.SingleAsync();
            Assert.True(guardada.Id > 0);
            Assert.Equal(1, guardada.IdLicencia);
            Assert.Equal(1, guardada.IdProductoStock);
            Assert.Equal(7m, guardada.CantidadProductoStock);

            var movimiento = await DbContext.MovimientosStock.SingleAsync();
            Assert.Equal(TipoMovimientoStockEnum.Consumo, movimiento.Tipo);
            Assert.Equal(-7m, movimiento.Cantidad);
            Assert.Equal(guardada.Id, movimiento.IdLabor);
            Assert.Equal((int)TipoActividadEnum.Siembra, movimiento.IdTipoActividad);
            Assert.Equal(1, movimiento.IdCampania);
            Assert.Equal(100m, movimiento.CostoUnitario);
            Assert.Equal(700m, movimiento.CostoTotal);
            Assert.Equal("Consumo por labor", movimiento.Observacion);
            Assert.Equal(guardada.Fecha, new DateTime(2026, 12, 20, 9, 0, 0));
            Assert.Equal(new DateOnly(2026, 12, 20), movimiento.Fecha);

            var stock = await DbContext.StocksProductoDeposito.SingleAsync();
            Assert.Equal(-7m, stock.Cantidad);
            Assert.Equal(1, stock.IdProducto);
            Assert.Equal(1, stock.IdDeposito);
            Assert.Equal(1, stock.IdLicencia);
        }

        [Fact]
        public async Task SaveActividadAsync_SinDeposito_UsaDepositoPredeterminado()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(idDeposito: null, cantidad: 3m);

            var result = await _service.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.True(result.Success);
            Assert.Equal(1, (await DbContext.MovimientosStock.SingleAsync()).IdDeposito);
        }

        [Fact]
        public async Task SaveActividadAsync_ProductoAjeno_DevuelveValidacionYSinPersistir()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(idProducto: 3);

            var result = await _service.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Siembras.CountAsync());
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task SaveActividadAsync_CantidadInvalida_DevuelveValidacion()
        {
            await SembrarBaseAsync();

            foreach (var cantidad in new decimal?[] { null, 0m, -2m })
            {
                var siembra = CrearSiembra(cantidad: cantidad);
                var result = await _service.SaveActividadAsync(new List<ILabor> { siembra });
                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            }

            Assert.Equal(0, await DbContext.Siembras.CountAsync());
        }

        [Fact]
        public async Task SaveActividadAsync_DepositoAjeno_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            var siembra = CrearSiembra(idDeposito: 3);

            var result = await _service.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Siembras.CountAsync());
        }

        [Fact]
        public async Task SaveActividadAsync_PulverizacionYFertilizacion_TambienConsumenStock()
        {
            await SembrarBaseAsync();
            var pulverizacion = new Pulverizacion
            {
                IdCampania = 1,
                IdLote = 1,
                IdTipoActividad = (int)TipoActividadEnum.Pulverizacion,
                Fecha = new DateTime(2026, 12, 20),
                IdProductoStock = 1,
                CantidadProductoStock = 2m,
                IdDepositoStock = 2
            };
            var fertilizacion = new Fertilizacion
            {
                IdCampania = 1,
                IdLote = 1,
                IdTipoActividad = (int)TipoActividadEnum.Fertilizado,
                Fecha = new DateTime(2026, 12, 21),
                IdProductoStock = 2,
                CantidadProductoStock = 4m,
                IdDepositoStock = 1
            };

            var result = await _service.SaveActividadAsync(new List<ILabor> { pulverizacion, fertilizacion });

            Assert.True(result.Success);
            Assert.Equal(1, await DbContext.Pulverizaciones.CountAsync());
            Assert.Equal(1, await DbContext.Fertilizaciones.CountAsync());
            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            Assert.Contains(movimientos, m => m.IdProducto == 1 && m.IdDeposito == 2 && m.Cantidad == -2m);
            Assert.Contains(movimientos, m => m.IdProducto == 2 && m.IdDeposito == 1 && m.Cantidad == -4m);
            Assert.Equal(-2m, (await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdProducto == 1 && s.IdDeposito == 2)).Cantidad);
            Assert.Equal(-4m, (await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdProducto == 2 && s.IdDeposito == 1)).Cantidad);
        }

        [Fact]
        public async Task SaveActividadAsync_MultiplesLabores_RegistraUnConsumoPorLabor()
        {
            await SembrarBaseAsync();
            var s1 = CrearSiembra(idLote: 1, cantidad: 2m);
            var s2 = CrearSiembra(idLote: 2, cantidad: 3m);

            var result = await _service.SaveActividadAsync(new List<ILabor> { s1, s2 });

            Assert.True(result.Success);
            var labores = await DbContext.Siembras.OrderBy(s => s.Id).ToListAsync();
            Assert.Equal(2, labores.Count);
            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            Assert.Equal(labores[0].Id, movimientos[0].IdLabor);
            Assert.Equal(labores[1].Id, movimientos[1].IdLabor);
            Assert.Equal(-5m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task SaveActividadAsync_CuandoFalla_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            DbContext.Dispose();

            var result = await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra() });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateActividadAsync_CambiarCantidad_AjustaDiferencia()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            var cambios = CrearSiembra(id: laborId, cantidad: 8m);
            var result = await _service.UpdateActividadAsync(cambios);

            Assert.True(result.Success);
            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            Assert.Equal(TipoMovimientoStockEnum.Ajuste, movimientos[1].Tipo);
            Assert.Equal(-3m, movimientos[1].Cantidad);
            Assert.Equal(-8m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
            Assert.Equal(8m, (await DbContext.Siembras.SingleAsync()).CantidadProductoStock);
        }

        [Fact]
        public async Task UpdateActividadAsync_MismosDatos_NoDuplicaConsumo()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            var result = await _service.UpdateActividadAsync(CrearSiembra(id: laborId, cantidad: 5m));

            Assert.True(result.Success);
            Assert.Equal(1, await DbContext.MovimientosStock.CountAsync());
            Assert.Equal(-5m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
        }

        [Fact]
        public async Task UpdateActividadAsync_CambiarProducto_ReverteYConsumeNuevo()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            var result = await _service.UpdateActividadAsync(
                CrearSiembra(id: laborId, idProducto: 2, cantidad: 4m));

            Assert.True(result.Success);
            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Contains(movimientos, m => m.IdProducto == 1 && m.Tipo == TipoMovimientoStockEnum.Devolucion && m.Cantidad == 5m);
            Assert.Contains(movimientos, m => m.IdProducto == 2 && m.Tipo == TipoMovimientoStockEnum.Consumo && m.Cantidad == -4m);
            Assert.Equal(0m, (await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdProducto == 1)).Cantidad);
            Assert.Equal(-4m, (await DbContext.StocksProductoDeposito.FirstAsync(s => s.IdProducto == 2)).Cantidad);
        }

        [Fact]
        public async Task UpdateActividadAsync_QuitarProducto_ReverteConsumo()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            var result = await _service.UpdateActividadAsync(
                CrearSiembra(id: laborId, idProducto: null, cantidad: null));

            Assert.True(result.Success);
            var guardada = await DbContext.Siembras.SingleAsync();
            Assert.Null(guardada.IdProductoStock);
            Assert.Null(guardada.CantidadProductoStock);
            Assert.Equal(0m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);
            Assert.Contains(await DbContext.MovimientosStock.ToListAsync(),
                m => m.Tipo == TipoMovimientoStockEnum.Devolucion && m.Cantidad == 5m);
        }

        [Fact]
        public async Task UpdateActividadAsync_ProductoAjeno_DevuelveNotFoundSinCambios()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            var result = await _service.UpdateActividadAsync(
                CrearSiembra(id: laborId, idProducto: 3, cantidad: 5m));

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal(1, (await DbContext.Siembras.FirstAsync()).IdProductoStock);
        }

        [Fact]
        public async Task UpdateActividadAsync_CantidadInvalida_DevuelveValidacion()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            var result = await _service.UpdateActividadAsync(
                CrearSiembra(id: laborId, cantidad: 0m));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateActividadAsync_CuandoFalla_DevuelveDatabaseError()
        {
            await SembrarBaseAsync();
            DbContext.Dispose();

            var result = await _service.UpdateActividadAsync(CrearSiembra(id: 1));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteActividadAsync_ConConsumo_EliminaYRevierteStock()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            await _service.DeteleActividadAsync(laborId, TipoActividadEnum.Siembra);

            Assert.Equal(0, await DbContext.Siembras.CountAsync());
            var movimientos = await DbContext.MovimientosStock.OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(2, movimientos.Count);
            var devolucion = movimientos[1];
            Assert.Equal(TipoMovimientoStockEnum.Devolucion, devolucion.Tipo);
            Assert.Equal(5m, devolucion.Cantidad);
            Assert.Equal(laborId, devolucion.IdLabor);
            Assert.Equal("Reversión de consumo por eliminación de labor", devolucion.Observacion);
            Assert.Equal(0m, (await DbContext.StocksProductoDeposito.SingleAsync()).Cantidad);

            await _service.DeteleActividadAsync(laborId, TipoActividadEnum.Siembra);
            Assert.Equal(2, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task DeleteActividadAsync_TipoNoSoportado_NoHaceNada()
        {
            await _service.DeteleActividadAsync(1, (TipoActividadEnum)999);

            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task DeleteActividadAsync_CuandoFalla_NoPropagaExcepcion()
        {
            await SembrarBaseAsync();
            DbContext.Dispose();

            await _service.DeteleActividadAsync(1, TipoActividadEnum.Siembra);
        }

        [Fact]
        public async Task SaveActividadAsync_SiFallaStockDespuesDeGuardar_DevuelveError()
        {
            await SembrarBaseAsync();
            var userMock = new Mock<IUserContext>();
            userMock.SetupGet(u => u.IdLicencia).Returns((int?)null);
            userMock.SetupGet(u => u.IdCampaña).Returns(1);
            userMock.SetupGet(u => u.User).Returns(TestUserAuth);
            var uow = GetService<IUnitOfWork>();
            var depositoService = new AgroForm.Business.Services.DepositoService(
                uow,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ServiceBase<Deposito>>.Instance,
                userMock.Object);
            var stockService = new AgroForm.Business.Services.StockService(
                uow,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ServiceBase<MovimientoStock>>.Instance,
                userMock.Object,
                depositoService);
            var service = new AgroForm.Business.Services.ActividadService(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ActividadService>.Instance,
                userMock.Object,
                uow,
                DbContext,
                stockService);
            var siembra = CrearSiembra(idDeposito: null, cantidad: 2m);

            var result = await service.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.MovimientosStock.CountAsync());
        }

        [Fact]
        public async Task UpdateActividadAsync_SiFallaStock_DevuelveError()
        {
            await SembrarBaseAsync();
            Assert.True((await _service.SaveActividadAsync(new List<ILabor> { CrearSiembra(cantidad: 5m) })).Success);
            var laborId = (await DbContext.Siembras.SingleAsync()).Id;

            var userMock = new Mock<IUserContext>();
            userMock.SetupGet(u => u.IdLicencia).Returns((int?)null);
            userMock.SetupGet(u => u.IsSuperAdmin).Returns(true);
            userMock.SetupGet(u => u.IdCampaña).Returns(1);
            userMock.SetupGet(u => u.User).Returns(TestUserAuth);
            var uow = GetService<IUnitOfWork>();
            var depositoService = new AgroForm.Business.Services.DepositoService(
                uow,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ServiceBase<Deposito>>.Instance,
                userMock.Object);
            var stockService = new AgroForm.Business.Services.StockService(
                uow,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ServiceBase<MovimientoStock>>.Instance,
                userMock.Object,
                depositoService);
            var service = new AgroForm.Business.Services.ActividadService(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ActividadService>.Instance,
                userMock.Object,
                uow,
                DbContext,
                stockService);

            var result = await service.UpdateActividadAsync(
                CrearSiembra(id: laborId, idDeposito: null, cantidad: 7m));

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteActividadAsync_SiReversionFalla_LoRegistraSinPropagar()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = new DateTime(2026, 12, 20)
            });
            var stockMock = new Mock<IStockService>();
            stockMock.Setup(s => s.RevertirConsumoLaborAsync(1, (int)TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.Failure("No reversible", "DATABASE_ERROR"));
            var service = new AgroForm.Business.Services.ActividadService(
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ActividadService>.Instance,
                GetService<IUserContext>(),
                GetService<IUnitOfWork>(),
                DbContext,
                stockMock.Object);

            await service.DeteleActividadAsync(1, TipoActividadEnum.Siembra);

            stockMock.Verify(s => s.RevertirConsumoLaborAsync(1, (int)TipoActividadEnum.Siembra), Times.Once);
        }
    }
}
