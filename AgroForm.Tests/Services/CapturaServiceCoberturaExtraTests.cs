using System.Linq.Expressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;
using EfDbContext = Microsoft.EntityFrameworkCore.DbContext;

namespace AgroForm.Tests.Services
{
    public class CapturaServiceCoberturaExtraTests : Fase2TestBase
    {
        private sealed class QueryThrowingRepository<T> : IGenericRepository<T> where T : class
        {
            private readonly IGenericRepository<T> _inner;
            private readonly Exception _exception;

            public QueryThrowingRepository(IGenericRepository<T> inner, Exception exception)
            {
                _inner = inner;
                _exception = exception;
            }

            public Task<T?> GetAsync(Expression<Func<T, bool>> filtro) => _inner.GetAsync(filtro);
            public Task<List<T>> GetAllAsync(Expression<Func<T, bool>>? filtro = null) => _inner.GetAllAsync(filtro);
            public Task<T> AddAsync(T entidad) => _inner.AddAsync(entidad);
            public Task AddRangeAsync(IEnumerable<T> entidades) => _inner.AddRangeAsync(entidades);
            public Task<bool> UpdateAsync(T entidad) => _inner.UpdateAsync(entidad);
            public Task<bool> UpdateRangeAsync(IEnumerable<T> entidades) => _inner.UpdateRangeAsync(entidades);
            public Task<bool> DeleteAsync(T entidad) => _inner.DeleteAsync(entidad);
            public Task<bool> DeleteRangeAsync(IEnumerable<T> entidades) => _inner.DeleteRangeAsync(entidades);
            public IQueryable<T> Query() => throw _exception;
            public Task<T?> GetByIdAsync(object id) => _inner.GetByIdAsync(id);
            public Task<bool> DeleteByIdAsync(object id) => _inner.DeleteByIdAsync(id);
        }

        private sealed class TestUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<EfDbContext, Exception?>? _saveException;
            private readonly Func<EfDbContext, int?>? _saveResult;
            private readonly Func<Type, Exception?>? _queryException;

            public TestUnitOfWork(
                IUnitOfWork inner,
                Func<EfDbContext, Exception?>? saveException = null,
                Func<EfDbContext, int?>? saveResult = null,
                Func<Type, Exception?>? queryException = null)
            {
                _inner = inner;
                _saveException = saveException;
                _saveResult = saveResult;
                _queryException = queryException;
            }

            public EfDbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                var repo = _inner.Repository<T>();
                if (_queryException == null)
                    return repo;

                var ex = _queryException(typeof(T));
                return ex == null ? repo : new QueryThrowingRepository<T>(repo, ex);
            }

            public Task<int> SaveAsync()
            {
                if (_saveException != null)
                {
                    var ex = _saveException(_inner.Context);
                    if (ex != null)
                        throw ex;
                }

                if (_saveResult != null)
                {
                    var result = _saveResult(_inner.Context);
                    if (result.HasValue)
                        return Task.FromResult(result.Value);
                }

                return _inner.SaveAsync();
            }
        }

        private sealed class FakeOperacionIdempotenteService : ServiceBase<OperacionIdempotente>, IOperacionIdempotenteService
        {
            public FakeOperacionIdempotenteService(IUnitOfWork uow, IUserContext userContext)
                : base(uow, NullLogger<OperacionIdempotente>.Instance, userContext)
            {
            }

            public Func<Task>? Antes { get; set; }
            public bool YaSincronizada { get; set; }
            public int? IdResultadoFijo { get; set; }
            public bool ForzarIdResultadoNulo { get; set; }
            public string? FalloMensaje { get; set; }
            public string? FalloCodigo { get; set; }

            public OperationResult<string> NormalizarClave(string? clave)
                => OperationResult<string>.SuccessResult(clave ?? string.Empty);

            public Task<OperationResult<OperacionIdempotenteDto?>> BuscarAsync(string clave, string tipo)
                => Task.FromResult(OperationResult<OperacionIdempotenteDto?>.SuccessResult(null));

            public Task<OperationResult<OperacionIdempotenteDto>> RegistrarAsync(
                string clave, string tipo, int? idResultado = null)
                => Task.FromResult(OperationResult<OperacionIdempotenteDto>.Failure("no implementado", "NOT_IMPLEMENTED"));

            public async Task<OperationResult<IdempotenciaResultado<T>>> EjecutarConIdempotenciaAsync<T>(
                string clave,
                string tipo,
                Func<Task<OperationResult<T>>> operacion,
                Func<T, int?>? obtenerIdResultado = null,
                CancellationToken cancellationToken = default)
            {
                if (Antes != null)
                    await Antes();

                if (FalloMensaje != null)
                    return OperationResult<IdempotenciaResultado<T>>.Failure(FalloMensaje, FalloCodigo ?? "ERROR");

                if (YaSincronizada)
                {
                    return OperationResult<IdempotenciaResultado<T>>.SuccessResult(new IdempotenciaResultado<T>
                    {
                        YaSincronizada = true,
                        IdResultado = IdResultadoFijo
                    });
                }

                var resultadoOperacion = await operacion();
                if (!resultadoOperacion.Success)
                    return OperationResult<IdempotenciaResultado<T>>.Failure(
                        resultadoOperacion.ErrorMessage, resultadoOperacion.ErrorCode);

                var idResultado = ForzarIdResultadoNulo
                    ? (int?)null
                    : obtenerIdResultado?.Invoke(resultadoOperacion.Data);

                return OperationResult<IdempotenciaResultado<T>>.SuccessResult(new IdempotenciaResultado<T>
                {
                    Data = resultadoOperacion.Data,
                    IdResultado = idResultado
                });
            }
        }

        private CapturaService CrearServicioConUow(
            IUnitOfWork uow,
            IConsumoServicioService? consumo = null,
            IOperacionIdempotenteService? idempotente = null,
            IActividadService? actividad = null,
            IMonedaService? moneda = null)
        {
            return new CapturaService(
                uow,
                NullLogger<CapturaService>.Instance,
                Contexto,
                consumo ?? CrearConsumoServicio(),
                idempotente ?? GetService<IOperacionIdempotenteService>(),
                actividad ?? GetService<IActividadService>(),
                moneda ?? GetService<IMonedaService>(),
                CrearConfig());
        }

        private static BorradorCapturaDto BorradorGasto(
            decimal costo = 100m,
            bool esDolar = false,
            string tipo = "Otros",
            string? observacion = "Gasto")
        {
            return new BorradorCapturaDto
            {
                Tipo = "Gasto",
                TipoGasto = tipo,
                Costo = costo,
                EsDolar = esDolar,
                Observacion = observacion,
                Fecha = new DateTime(2026, 12, 20)
            };
        }

        // ============================================================
        // Listado, detalle y errores de base
        // ============================================================

        [Fact]
        public async Task ListarYDetalle_UsuarioInexistente_DevuelveNombreNulo()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 77, "w-sin-usuario", texto: "hola");
            DbContext.ChangeTracker.Clear();
            var service = CrearCapturaService();

            // Act
            var listado = await service.ListarAsync();
            var detalle = await service.ObtenerDetalleAsync(1);

            // Assert
            Assert.True(listado.Success);
            var item = Assert.Single(listado.Data!);
            Assert.Null(item.UsuarioNombre);
            Assert.True(detalle.Success);
            Assert.Null(detalle.Data!.UsuarioNombre);
        }

        [Fact]
        public async Task ListarAsync_QueryFalla_DevuelveDatabaseError()
        {
            // Arrange
            var uow = new TestUnitOfWork(
                Uow,
                queryException: t => t == typeof(CapturaEntrante) ? new InvalidOperationException("db") : null);
            var service = CrearServicioConUow(uow);

            // Act
            var result = await service.ListarAsync();

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudieron obtener las capturas.", result.ErrorMessage);
        }

        [Fact]
        public async Task ObtenerDetalleAsync_QueryFalla_DevuelveDatabaseError()
        {
            // Arrange
            var uow = new TestUnitOfWork(
                Uow,
                queryException: t => t == typeof(CapturaEntrante) ? new InvalidOperationException("db") : null);
            var service = CrearServicioConUow(uow);

            // Act
            var result = await service.ObtenerDetalleAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo obtener la captura.", result.ErrorMessage);
        }

        [Fact]
        public async Task ConfirmarAsync_QueryFalla_DevuelveDatabaseError()
        {
            // Arrange
            var uow = new TestUnitOfWork(
                Uow,
                queryException: t => t == typeof(CapturaEntrante) ? new InvalidOperationException("db") : null);
            var service = CrearServicioConUow(uow);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo confirmar la captura.", result.ErrorMessage);
        }

        [Fact]
        public async Task EditarAsync_QueryFalla_DevuelveDatabaseError()
        {
            // Arrange
            var uow = new TestUnitOfWork(
                Uow,
                queryException: t => t == typeof(CapturaEntrante) ? new InvalidOperationException("db") : null);
            var service = CrearServicioConUow(uow);

            // Act
            var result = await service.EditarAsync(1, new BorradorCapturaDto());

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo editar la captura.", result.ErrorMessage);
        }

        [Fact]
        public async Task CancelarAsync_QueryFalla_DevuelveDatabaseError()
        {
            // Arrange
            var uow = new TestUnitOfWork(
                Uow,
                queryException: t => t == typeof(CapturaEntrante) ? new InvalidOperationException("db") : null);
            var service = CrearServicioConUow(uow);

            // Act
            var result = await service.CancelarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo cancelar la captura.", result.ErrorMessage);
        }

        // ============================================================
        // Confirmar gasto: fallos y moneda
        // ============================================================

        [Fact]
        public async Task ConfirmarGasto_CapturaEliminadaEnIdempotencia_DevuelveNotFound()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-g-cap-del", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto)
            {
                Antes = async () =>
                {
                    DbContext.ChangeTracker.Clear();
                    var captura = await DbContext.CapturasEntrantes.FirstOrDefaultAsync(c => c.Id == 1);
                    if (captura != null)
                    {
                        DbContext.CapturasEntrantes.Remove(captura);
                        await DbContext.SaveChangesAsync();
                    }
                    DbContext.ChangeTracker.Clear();
                }
            };
            var service = CrearServicioConUow(Uow, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal(0, await DbContext.Set<Gasto>().CountAsync());
        }

        [Fact]
        public async Task ConfirmarGasto_SaveDevuelveCero_DevuelveSaveFailed()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-g-save0", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var uow = new TestUnitOfWork(
                Uow,
                saveResult: ctx => ctx.ChangeTracker.Entries<Gasto>().Any(e => e.State == EntityState.Added) ? 0 : null);
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto);
            var service = CrearServicioConUow(uow, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, captura.Estado);
        }

        [Fact]
        public async Task ConfirmarGasto_ConsumoWhatsAppFalla_DevuelveErrorYNoConfirma()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-g-consumo-wa", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.RegistrarAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.Failure("sin whatsapp", "WA_ERROR"));
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto);
            var service = CrearServicioConUow(Uow, consumo: consumo.Object, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("WA_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.PendienteConfirmacion,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1)).Estado);
        }

        [Fact]
        public async Task ConfirmarGasto_ConsumoIAFalla_DevuelveErrorYNoConfirma()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-g-consumo-ia", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.RegistrarAsync(
                    "WhatsApp", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.SuccessResult(new ConsumoServicio
                {
                    Id = 1,
                    Servicio = "WhatsApp",
                    Cantidad = 1
                }));
            consumo.Setup(c => c.RegistrarAsync(
                    "IA", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.Failure("sin ia", "IA_ERROR"));
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto);
            var service = CrearServicioConUow(Uow, consumo: consumo.Object, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("IA_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.PendienteConfirmacion,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1)).Estado);
        }

        [Fact]
        public async Task ConfirmarGasto_MonedaNula_UsaTasaUno()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-g-tasa", borrador: BorradorGasto(costo: 100m));
            DbContext.ChangeTracker.Clear();
            var moneda = new Mock<IMonedaService>();
            moneda.Setup(m => m.ObtenerTipoCambioActualAsync()).ReturnsAsync((Moneda)null!);
            var service = CrearCapturaService(moneda: moneda.Object);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var gasto = await DbContext.Gastos.AsNoTracking().SingleAsync(g => g.Id == result.Data);
            Assert.Equal(100m, gasto.CostoARS);
            Assert.Equal(100m, gasto.CostoUSD);
        }

        // ============================================================
        // Confirmar labor: campaña, fallos, moneda y canónicos
        // ============================================================

        [Fact]
        public async Task ConfirmarLabor_CampaniaPlanificada_CambiaAEnCurso()
        {
            // Arrange
            await SembrarNucleoAsync();
            var campania = await DbContext.Campanias.FirstAsync(c => c.Id == 1);
            campania.EstadosCampania = EstadosCamapaña.Planificada;
            await DbContext.SaveChangesAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-l-planificada", borrador: BorradorPulverizacion());
            DbContext.ChangeTracker.Clear();
            var service = CrearCapturaService();

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var actualizada = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadosCamapaña.EnCurso, actualizada.EstadosCampania);
        }

        [Fact]
        public async Task ConfirmarLabor_CapturaEliminadaEnIdempotencia_DevuelveNotFound()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-l-cap-del", borrador: BorradorPulverizacion());
            DbContext.ChangeTracker.Clear();
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto)
            {
                Antes = async () =>
                {
                    DbContext.ChangeTracker.Clear();
                    var captura = await DbContext.CapturasEntrantes.FirstOrDefaultAsync(c => c.Id == 1);
                    if (captura != null)
                    {
                        DbContext.CapturasEntrantes.Remove(captura);
                        await DbContext.SaveChangesAsync();
                    }
                    DbContext.ChangeTracker.Clear();
                }
            };
            var service = CrearServicioConUow(Uow, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarLabor_CampaniaEliminadaEnIdempotencia_DevuelveNotFound()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-l-camp-del", borrador: BorradorPulverizacion());
            DbContext.ChangeTracker.Clear();
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto)
            {
                Antes = async () =>
                {
                    DbContext.ChangeTracker.Clear();
                    var campania = await DbContext.Campanias.FirstOrDefaultAsync(c => c.Id == 1);
                    if (campania != null)
                    {
                        DbContext.Campanias.Remove(campania);
                        await DbContext.SaveChangesAsync();
                    }
                    DbContext.ChangeTracker.Clear();
                }
            };
            var service = CrearServicioConUow(Uow, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ConfirmarLabor_SaveActividadFalla_DevuelveErrorYNoConfirma()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-l-act-falla", borrador: BorradorPulverizacion());
            DbContext.ChangeTracker.Clear();
            var actividad = new Mock<IActividadService>();
            actividad.Setup(a => a.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("no se pudo guardar", "ACTIVIDAD_ERROR"));
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto);
            var service = CrearServicioConUow(Uow, idempotente: idempotente, actividad: actividad.Object);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("ACTIVIDAD_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.PendienteConfirmacion,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1)).Estado);
        }

        [Fact]
        public async Task ConfirmarLabor_ConsumoConfirmacionFalla_DevuelveErrorYNoConfirma()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-l-consumo-falla", borrador: BorradorPulverizacion());
            DbContext.ChangeTracker.Clear();
            var actividad = new Mock<IActividadService>();
            actividad.Setup(a => a.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.RegistrarAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.Failure("sin consumo", "CONSUMO_ERROR"));
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto);
            var service = CrearServicioConUow(
                Uow, consumo: consumo.Object, idempotente: idempotente, actividad: actividad.Object);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("CONSUMO_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.PendienteConfirmacion,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1)).Estado);
        }

        [Fact]
        public async Task ConfirmarLabor_MonedaNula_UsaTasaUno()
        {
            // Arrange
            await SembrarNucleoAsync();
            var borrador = BorradorPulverizacion();
            borrador.Costo = 100m;
            await AgregarCapturaAsync(1, 1, 1, "w-l-tasa", borrador: borrador);
            DbContext.ChangeTracker.Clear();
            var moneda = new Mock<IMonedaService>();
            moneda.Setup(m => m.ObtenerTipoCambioActualAsync()).ReturnsAsync((Moneda)null!);
            var service = CrearCapturaService(moneda: moneda.Object);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync(p => p.Id == result.Data);
            Assert.Equal(100m, labor.CostoARS);
            Assert.Equal(100m, labor.CostoUSD);
        }

        [Fact]
        public async Task ConfirmarLabor_DolarYObservacionNula_PersisteCostoYVacio()
        {
            // Arrange
            await SembrarNucleoAsync();
            var borrador = BorradorPulverizacion();
            borrador.EsDolar = true;
            borrador.Costo = 50m;
            borrador.Observacion = null;
            await AgregarCapturaAsync(1, 1, 1, "w-l-dolar", borrador: borrador);
            DbContext.ChangeTracker.Clear();
            var service = CrearCapturaService();

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var labor = await DbContext.Pulverizaciones.AsNoTracking().SingleAsync(p => p.Id == result.Data);
            Assert.Equal((int)Monedas.DolarOficial, labor.IdMoneda);
            Assert.Equal(50m, labor.CostoUSD);
            Assert.Equal(50000m, labor.CostoARS);
            Assert.Equal(string.Empty, labor.Observacion);
        }

        [Fact]
        public async Task ConfirmarSiembra_SinSuperficieNiDensidad_UsaCanonicosNulos()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-s-canonicos", borrador: new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Siembra",
                Lote = "Lote 3",
                Cultivo = "Soja",
                Observacion = "Siembra sin superficie"
            });
            DbContext.ChangeTracker.Clear();
            var service = CrearCapturaService();

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var siembra = await DbContext.Siembras.AsNoTracking().SingleAsync(s => s.Id == result.Data);
            Assert.Null(siembra.SuperficieHa);
            Assert.Null(siembra.DensidadSemillaKgHa);
        }

        [Fact]
        public async Task ConfirmarFertilizacion_UnidadFactorCero_DejaCanonicoNulo()
        {
            // Arrange
            await SembrarNucleoAsync();
            using (TenantAccessor.BeginSystemScope("factor cero"))
            {
                var unidad = await DbContext.UnidadesMedida.FirstAsync(u => u.Id == 1);
                unidad.FactorConversion = 0m;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            await AgregarCapturaAsync(1, 1, 1, "w-f-factor", borrador: new BorradorCapturaDto
            {
                Tipo = "Labor",
                TipoLabor = "Fertilizacion",
                Lote = "Lote 3",
                Producto = "Urea",
                Dosis = 100m,
                Cantidad = 500m,
                Unidad = "kg/ha",
                Observacion = "Fertilización con unidad inválida"
            });
            DbContext.ChangeTracker.Clear();
            var service = CrearCapturaService();

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var fert = await DbContext.Fertilizaciones.AsNoTracking().SingleAsync(f => f.Id == result.Data);
            Assert.Null(fert.DosisKgHa);
        }

        // ============================================================
        // Idempotencia en el resultado de confirmación
        // ============================================================

        [Fact]
        public async Task Confirmar_SincronizadaConIdResultado_ActualizaCapturaSinCrearEntidad()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-idem-sync", borrador: BorradorGasto());
            await AddTestDataAsync(new OperacionIdempotente
            {
                Id = 1,
                IdLicencia = 1,
                ClaveIdempotencia = "captura:1:confirmar",
                Tipo = TiposOperacionIdempotente.Gasto,
                IdResultado = 77,
                Fecha = TimeHelper.GetArgentinaTime()
            });
            DbContext.ChangeTracker.Clear();
            var service = CrearCapturaService();

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(77, result.Data);
            Assert.Equal(0, await DbContext.Set<Gasto>().CountAsync());
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadoCaptura.Confirmada, captura.Estado);
            Assert.Equal(77, captura.IdOperacionResultado);
            Assert.Null(captura.Error);
        }

        [Fact]
        public async Task Confirmar_SincronizadaSinIdResultado_DevuelveCeroYNoActualizaCaptura()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-idem-cero", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto)
            {
                YaSincronizada = true,
                IdResultadoFijo = null
            };
            var service = CrearServicioConUow(Uow, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(0, result.Data);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, captura.Estado);
        }

        [Fact]
        public async Task Confirmar_SincronizadaConCapturaCanceladaOConfirmadaOEliminada_NoSobrescribe()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-idem-cancel", borrador: BorradorGasto());
            await AgregarCapturaAsync(2, 1, 1, "w-idem-confirm", borrador: BorradorGasto());
            await AgregarCapturaAsync(3, 1, 1, "w-idem-delete", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto)
            {
                YaSincronizada = true,
                IdResultadoFijo = 88
            };
            var service = CrearServicioConUow(Uow, idempotente: idempotente);

            // Act: captura cancelada
            idempotente.Antes = async () =>
            {
                DbContext.ChangeTracker.Clear();
                var captura = await DbContext.CapturasEntrantes.FirstAsync(c => c.Id == 1);
                captura.Estado = EstadoCaptura.Cancelada;
                await DbContext.SaveChangesAsync();
            };
            var rCancelada = await service.ConfirmarAsync(1);

            // Act: captura confirmada
            idempotente.Antes = async () =>
            {
                DbContext.ChangeTracker.Clear();
                var captura = await DbContext.CapturasEntrantes.FirstAsync(c => c.Id == 2);
                captura.Estado = EstadoCaptura.Confirmada;
                await DbContext.SaveChangesAsync();
            };
            var rConfirmada = await service.ConfirmarAsync(2);

            // Act: captura eliminada
            idempotente.Antes = async () =>
            {
                DbContext.ChangeTracker.Clear();
                var captura = await DbContext.CapturasEntrantes.FirstOrDefaultAsync(c => c.Id == 3);
                if (captura != null)
                {
                    DbContext.CapturasEntrantes.Remove(captura);
                    await DbContext.SaveChangesAsync();
                }
            };
            var rEliminada = await service.ConfirmarAsync(3);

            // Assert
            Assert.True(rCancelada.Success);
            Assert.Equal(88, rCancelada.Data);
            Assert.True(rConfirmada.Success);
            Assert.Equal(88, rConfirmada.Data);
            Assert.True(rEliminada.Success);
            Assert.Equal(88, rEliminada.Data);

            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.Cancelada,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1)).Estado);
            Assert.Equal(EstadoCaptura.Confirmada,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 2)).Estado);
            Assert.Null(await DbContext.CapturasEntrantes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 3));
        }

        [Fact]
        public async Task Confirmar_ResultadoSinIdResultado_UsaDataDeLaOperacion()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-idem-data", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto)
            {
                ForzarIdResultadoNulo = true
            };
            var service = CrearServicioConUow(Uow, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var gasto = await DbContext.Gastos.AsNoTracking().SingleAsync();
            Assert.Equal(gasto.Id, result.Data);
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadoCaptura.Confirmada, captura.Estado);
        }

        [Fact]
        public async Task Confirmar_ResultadoIdempotenteFallido_DevuelveError()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "w-idem-fail", borrador: BorradorGasto());
            DbContext.ChangeTracker.Clear();
            var idempotente = new FakeOperacionIdempotenteService(Uow, Contexto)
            {
                FalloMensaje = "fallo idempotencia",
                FalloCodigo = "IDEMP_ERROR"
            };
            var service = CrearServicioConUow(Uow, idempotente: idempotente);

            // Act
            var result = await service.ConfirmarAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("IDEMP_ERROR", result.ErrorCode);
            Assert.Equal("fallo idempotencia", result.ErrorMessage);
        }
    }
}
