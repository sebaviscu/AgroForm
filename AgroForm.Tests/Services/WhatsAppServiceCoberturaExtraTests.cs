using System.Linq.Expressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;
using EfDbContext = Microsoft.EntityFrameworkCore.DbContext;

namespace AgroForm.Tests.Services
{
    public class WhatsAppServiceCoberturaExtraTests : Fase2TestBase
    {
        private const string Telefono = "5491155551234";

        private sealed class QueryFaultingRepository<T> : IGenericRepository<T> where T : class
        {
            private readonly IGenericRepository<T> _inner;
            private readonly Func<Type, Exception?> _exceptionFactory;

            public QueryFaultingRepository(IGenericRepository<T> inner, Func<Type, Exception?> exceptionFactory)
            {
                _inner = inner;
                _exceptionFactory = exceptionFactory;
            }

            public Task<T?> GetAsync(Expression<Func<T, bool>> filtro) => _inner.GetAsync(filtro);
            public Task<List<T>> GetAllAsync(Expression<Func<T, bool>>? filtro = null) => _inner.GetAllAsync(filtro);
            public Task<T> AddAsync(T entidad) => _inner.AddAsync(entidad);
            public Task AddRangeAsync(IEnumerable<T> entidades) => _inner.AddRangeAsync(entidades);
            public Task<bool> UpdateAsync(T entidad) => _inner.UpdateAsync(entidad);
            public Task<bool> UpdateRangeAsync(IEnumerable<T> entidades) => _inner.UpdateRangeAsync(entidades);
            public Task<bool> DeleteAsync(T entidad) => _inner.DeleteAsync(entidad);
            public Task<bool> DeleteRangeAsync(IEnumerable<T> entidades) => _inner.DeleteRangeAsync(entidades);

            public IQueryable<T> Query()
            {
                var exception = _exceptionFactory(typeof(T));
                return exception == null ? _inner.Query() : throw exception;
            }

            public Task<T?> GetByIdAsync(object id) => _inner.GetByIdAsync(id);
            public Task<bool> DeleteByIdAsync(object id) => _inner.DeleteByIdAsync(id);
        }

        private sealed class FaultingUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<EfDbContext, Exception?>? _saveException;
            private readonly Func<Type, Exception?>? _queryException;

            public FaultingUnitOfWork(
                IUnitOfWork inner,
                Func<EfDbContext, Exception?>? saveException = null,
                Func<Type, Exception?>? queryException = null)
            {
                _inner = inner;
                _saveException = saveException;
                _queryException = queryException;
            }

            public EfDbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                var repo = _inner.Repository<T>();
                return _queryException == null
                    ? repo
                    : new QueryFaultingRepository<T>(repo, _queryException);
            }

            public Task<int> SaveAsync()
            {
                if (_saveException != null)
                {
                    var exception = _saveException(_inner.Context);
                    if (exception != null)
                        throw exception;
                }

                return _inner.SaveAsync();
            }
        }

        private sealed class NullMessageException : Exception
        {
            public override string Message => null!;
        }

        private WhatsAppService CrearServicio(
            IConfiguration? config = null,
            IWhatsAppCloudClient? client = null,
            ITranscripcionAudioService? transcripcion = null,
            IExtraccionLaborIAService? extractor = null,
            IConsumoServicioService? consumo = null,
            IUserContext? userContext = null,
            IMemoryCache? memoryCache = null,
            IUnitOfWork? uow = null)
        {
            var contexto = userContext ?? Contexto;
            return new WhatsAppService(
                uow ?? Uow,
                NullLogger<WhatsAppService>.Instance,
                contexto,
                TenantAccessor,
                config ?? ConfigWhatsAppHabilitado(),
                client ?? new FakeWhatsAppCloudClient(),
                transcripcion ?? new FakeTranscripcion(),
                extractor ?? new FakeExtractor(),
                consumo ?? CrearConsumoServicio(contexto),
                memoryCache);
        }

        private async Task SembrarBaseConVinculoAsync(
            bool crearCampania = true,
            int? cupoWhatsApp = 30,
            int? cupoIA = 30,
            bool permiteWhatsApp = true,
            bool permiteIA = true)
        {
            await SembrarNucleoAsync(
                permiteWhatsApp: permiteWhatsApp,
                permiteIA: permiteIA,
                cupoWhatsApp: cupoWhatsApp,
                cupoIA: cupoIA,
                crearCampania: crearCampania);
            await AgregarVinculoAsync(1, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
        }

        private static OperationResult<ResultadoTranscripcion> TranscripcionFallidaConUso()
        {
            var resultado = OperationResult<ResultadoTranscripcion>.Failure("fallo transcripcion", "IA_ERROR");
            resultado.Data = new ResultadoTranscripcion
            {
                TokensEntrada = 5,
                TokensSalida = 3,
                CostoEstimadoUsd = 0.01m
            };
            return resultado;
        }

        private static BorradorCapturaDto BorradorValidoSinObservacion() => new()
        {
            Tipo = "Labor",
            TipoLabor = "Pulverizacion",
            Lote = "Lote 3",
            Producto = "Glifosato",
            Dosis = 2m,
            Unidad = "l/ha",
            Observacion = null
        };

        // ============================================================
        // Vinculación: generación, verificación y baja
        // ============================================================

        [Fact]
        public async Task GenerarCodigoAsync_LicenciaInexistenteOInactiva_DevuelveErrores()
        {
            // Arrange: licencia inexistente
            var usuarioSinLicencia = new FakeUserContext { IdLicencia = 77 };
            var servicioSinLicencia = CrearServicio(userContext: usuarioSinLicencia);

            // Act
            var sinLicencia = await servicioSinLicencia.GenerarCodigoAsync(Telefono);

            // Assert
            Assert.False(sinLicencia.Success);
            Assert.Equal("NO_LICENSE", sinLicencia.ErrorCode);
            Assert.Equal("No se encontró la licencia activa.", sinLicencia.ErrorMessage);

            // Arrange: licencia inactiva
            await SembrarNucleoAsync();
            using (TenantAccessor.BeginSystemScope("inactivar licencia"))
            {
                var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == 1);
                licencia.Activo = false;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio(client: new FakeWhatsAppCloudClient());

            // Act
            var inactiva = await servicio.GenerarCodigoAsync(Telefono);

            // Assert
            Assert.False(inactiva.Success);
            Assert.Equal("PLAN_NOT_ALLOWED", inactiva.ErrorCode);
            Assert.Equal("La licencia no está activa.", inactiva.ErrorMessage);
        }

        [Fact]
        public async Task GenerarCodigoAsync_RateLimitPorVentana_DevuelveRateLimited()
        {
            // Arrange
            await SembrarNucleoAsync();
            var client = new FakeWhatsAppCloudClient();
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var servicio = CrearServicio(client: client, memoryCache: cache);

            // Act + Assert: 5 códigos permitidos en la ventana
            for (var i = 0; i < 5; i++)
            {
                var ok = await servicio.GenerarCodigoAsync(Telefono);
                Assert.True(ok.Success, ok.ErrorMessage);
            }

            var limitado = await servicio.GenerarCodigoAsync(Telefono);

            Assert.False(limitado.Success);
            Assert.Equal("RATE_LIMITED", limitado.ErrorCode);
            Assert.Equal(5, client.Enviados.Count);
        }

        [Theory]
        [InlineData("UX_VinculosWhatsApp_Telefono")]
        [InlineData("duplicate key row")]
        [InlineData("UNIQUE constraint failed")]
        public async Task GenerarCodigoAsync_ColisionTelefono_DevuelvePhoneInUse(string mensaje)
        {
            // Arrange
            await SembrarNucleoAsync();
            var uow = new FaultingUnitOfWork(
                Uow,
                saveException: ctx => ctx.ChangeTracker.Entries<VinculoWhatsApp>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("colision", new InvalidOperationException(mensaje))
                    : null);
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.GenerarCodigoAsync(Telefono);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("PHONE_IN_USE", result.ErrorCode);
            Assert.Equal("El teléfono ya tiene un vínculo activo.", result.ErrorMessage);
        }

        [Fact]
        public async Task GenerarCodigoAsync_DbUpdateSinInnerYErroresGenericos_DevuelvenDatabaseError()
        {
            // Arrange: DbUpdateException con el mensaje en la excepción externa (colisión)
            await SembrarNucleoAsync();
            var uowSinInner = new FaultingUnitOfWork(
                Uow,
                saveException: ctx => ctx.ChangeTracker.Entries<VinculoWhatsApp>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("Cannot insert duplicate key row")
                    : null);
            var servicioSinInner = CrearServicio(uow: uowSinInner);

            // Act
            var colision = await servicioSinInner.GenerarCodigoAsync(Telefono);

            // Assert
            Assert.False(colision.Success);
            Assert.Equal("PHONE_IN_USE", colision.ErrorCode);

            // Arrange: DbUpdateException no relacionada a colisión
            DbContext.ChangeTracker.Clear();
            var uowNoColision = new FaultingUnitOfWork(
                Uow,
                saveException: ctx => ctx.ChangeTracker.Entries<VinculoWhatsApp>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("otro error", new InvalidOperationException("otro"))
                    : null);
            var servicioNoColision = CrearServicio(uow: uowNoColision);

            // Act
            var noColision = await servicioNoColision.GenerarCodigoAsync(Telefono);

            // Assert
            Assert.False(noColision.Success);
            Assert.Equal("DATABASE_ERROR", noColision.ErrorCode);
            Assert.Equal("No se pudo generar el código de verificación.", noColision.ErrorMessage);
        }

        [Fact]
        public async Task VerificarCodigoAsync_HashYExpiracionInvalidos_DevuelveErrores()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(60, 1, 1, "5491155550001", EstadoVinculoWhatsApp.Pendiente,
                hash: WhatsAppService.HashCodigo("COD12345"), expira: null);
            await AgregarVinculoAsync(61, 1, 1, "5491155550002", EstadoVinculoWhatsApp.Pendiente,
                hash: "   ", expira: TimeHelper.GetArgentinaTime().AddMinutes(5));
            await AgregarVinculoAsync(62, 1, 1, "5491155550003", EstadoVinculoWhatsApp.Pendiente,
                hash: "corto", expira: TimeHelper.GetArgentinaTime().AddMinutes(5));
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();

            // Act
            var expirado = await servicio.VerificarCodigoAsync("5491155550001", "COD12345");
            var hashVacio = await servicio.VerificarCodigoAsync("5491155550002", "COD12345");
            var hashLongitudDistinta = await servicio.VerificarCodigoAsync("5491155550003", "COD12345");

            // Assert
            Assert.Equal("CODE_EXPIRED", expirado.ErrorCode);
            Assert.Equal("INVALID_CODE", hashVacio.ErrorCode);
            Assert.Equal("INVALID_CODE", hashLongitudDistinta.ErrorCode);
        }

        [Fact]
        public async Task VerificarCodigoAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(70, 1, 1, "5491155550004", EstadoVinculoWhatsApp.Pendiente,
                hash: WhatsAppService.HashCodigo("ABC12345"),
                expira: TimeHelper.GetArgentinaTime().AddMinutes(5));
            DbContext.ChangeTracker.Clear();
            var uow = new FaultingUnitOfWork(Uow, saveException: _ => new InvalidOperationException("db caida"));
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.VerificarCodigoAsync("5491155550004", "ABC12345");

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo verificar el código.", result.ErrorMessage);
        }

        [Fact]
        public async Task DesvincularAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            var uow = new FaultingUnitOfWork(Uow, saveException: _ => new InvalidOperationException("db caida"));
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.DesvincularAsync(null, Telefono);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo desvincular el teléfono.", result.ErrorMessage);
        }

        [Fact]
        public async Task ObtenerEstadoAsync_VinculoPendienteYErrorDeBase()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(50, 1, 1, Telefono, EstadoVinculoWhatsApp.Pendiente);
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();

            // Act
            var estado = await servicio.ObtenerEstadoAsync();

            // Assert
            Assert.True(estado.Success, estado.ErrorMessage);
            Assert.False(estado.Data!.Vinculado);
            Assert.Equal("Pendiente", estado.Data.Estado);
            Assert.True(estado.Data.Activo);

            // Arrange: error de base
            var uow = new FaultingUnitOfWork(
                Uow,
                queryException: t => t == typeof(Licencia) ? new InvalidOperationException("db caida") : null);
            var servicioError = CrearServicio(uow: uow);

            // Act
            var error = await servicioError.ObtenerEstadoAsync();

            // Assert
            Assert.False(error.Success);
            Assert.Equal("DATABASE_ERROR", error.ErrorCode);
            Assert.Equal("No se pudo obtener el estado de WhatsApp.", error.ErrorMessage);
        }

        // ============================================================
        // Webhook: extracción, validaciones y colisiones
        // ============================================================

        [Fact]
        public async Task ProcesarWebhookAsync_FromInvalidoYEstructuraDeEntries_SeOmiten()
        {
            // Arrange
            await SembrarNucleoAsync();
            var client = new FakeWhatsAppCloudClient();
            var servicio = CrearServicio(client: client);

            // Act
            var desdeInvalido = await servicio.ProcesarWebhookAsync(PayloadTexto("inv-1", "123", "hola"));
            var sinEntries = await servicio.ProcesarWebhookAsync(
                """{"entry":["no-objeto",{"sin":"changes"},{"changes":"no-array"}]}""");

            // Assert
            Assert.True(desdeInvalido.Success);
            Assert.Equal(1, desdeInvalido.Data!.MensajesRecibidos);
            Assert.Equal(1, desdeInvalido.Data.Omitidos);
            Assert.Empty(client.Enviados);
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());

            Assert.True(sinEntries.Success);
            Assert.Equal(0, sinEntries.Data!.MensajesRecibidos);
        }

        [Fact]
        public async Task EncolarWebhookAsync_MensajesSinContenido_ExtraeConCamposNulos()
        {
            // Arrange
            var servicio = CrearServicio();
            const string payload = """
            {
              "entry": [{
                "changes": [{
                  "value": {
                    "messages": [
                      { "id": "t1", "from": "5491155551234", "type": "text" },
                      { "id": "t2", "from": "5491155551234", "type": "text", "text": "no-objeto" },
                      { "id": "a1", "from": "5491155551234", "type": "audio" },
                      { "id": "a2", "from": "5491155551234", "type": "audio", "audio": "no-objeto" },
                      { "id": "i1", "from": "5491155551234", "type": "image" },
                      { "id": "i2", "from": "5491155551234", "type": "image", "image": "no-objeto" }
                    ]
                  }
                }]
              }]
            }
            """;

            // Act
            var result = await servicio.EncolarWebhookAsync(payload);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(6, result.Data!.MensajesRecibidos);
            Assert.Equal(6, result.Data.Encolados);
            DbContext.ChangeTracker.Clear();
            var filas = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
            Assert.Equal(6, filas.Count);
            Assert.All(filas, f => Assert.Null(f.Texto));
            Assert.All(filas, f => Assert.Null(f.MediaId));
            Assert.Equal(2, filas.Count(f => f.TipoMensaje == TipoMensajeCaptura.Texto));
            Assert.Equal(2, filas.Count(f => f.TipoMensaje == TipoMensajeCaptura.Audio));
            Assert.Equal(2, filas.Count(f => f.TipoMensaje == TipoMensajeCaptura.Imagen));
        }

        [Fact]
        public async Task ProcesarWebhookAsync_VinculoSinLicenciaOLicenciaInexistente_SeOmite()
        {
            // Arrange: vínculo sin licencia
            await SembrarNucleoAsync();
            using (TenantAccessor.BeginSystemScope("seed vinculo sin licencia"))
            {
                DbContext.VinculosWhatsApp.Add(new VinculoWhatsApp
                {
                    Id = 10,
                    IdLicencia = null,
                    IdUsuario = 1,
                    TelefonoNormalizado = "5491100011111",
                    Estado = EstadoVinculoWhatsApp.Verificado,
                    Activo = true
                });
                await DbContext.SaveChangesAsync();
            }
            // Vínculo de licencia inexistente
            await AgregarVinculoAsync(11, 5, 99, "5491100022222", EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var client = new FakeWhatsAppCloudClient();
            var servicio = CrearServicio(client: client);

            // Act
            var sinLicencia = await servicio.ProcesarWebhookAsync(
                PayloadTexto("sin-lic", "5491100011111", "hola"));
            var licenciaInexistente = await servicio.ProcesarWebhookAsync(
                PayloadTexto("lic-inexistente", "5491100022222", "hola"));

            // Assert
            Assert.Equal(1, sinLicencia.Data!.Omitidos);
            Assert.Equal(1, licenciaInexistente.Data!.Omitidos);
            Assert.Empty(client.Enviados);
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());
        }

        [Fact]
        public async Task ProcesarWebhookAsync_LicenciaInactiva_CreaCapturaErrorYResponde()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            using (TenantAccessor.BeginSystemScope("inactivar licencia"))
            {
                var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == 1);
                licencia.Activo = false;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            var client = new FakeWhatsAppCloudClient();
            var servicio = CrearServicio(client: client);

            // Act
            var result = await servicio.ProcesarWebhookAsync(PayloadTexto("inactiva-1", Telefono, "hola"));

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.Error, captura.Estado);
            Assert.Contains("cuenta no está activa", captura.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("Tu cuenta no está activa", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(0, await DbContext.ConsumosServicio.CountAsync());
        }

        [Fact]
        public async Task ProcesarWebhookAsync_CrearCapturaErrorConColision_RespondeSinRomper()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            using (TenantAccessor.BeginSystemScope("inactivar licencia"))
            {
                var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == 1);
                licencia.Activo = false;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            var client = new FakeWhatsAppCloudClient();
            var uow = new FaultingUnitOfWork(
                Uow,
                saveException: ctx => ctx.ChangeTracker.Entries<CapturaEntrante>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("colision", new InvalidOperationException("duplicate key"))
                    : null);
            var servicio = CrearServicio(uow: uow, client: client);

            // Act
            var result = await servicio.ProcesarWebhookAsync(PayloadTexto("error-colision", Telefono, "hola"));

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Omitidos);
            Assert.Contains(client.Enviados, e =>
                e.Mensaje.Contains("Tu cuenta no está activa", StringComparison.OrdinalIgnoreCase));
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());
        }

        [Theory]
        [InlineData("UX_CapturasEntrantes_ProveedorMessageId", true)]
        [InlineData("duplicate key row", true)]
        [InlineData("UNIQUE constraint failed", true)]
        [InlineData("otro error", false)]
        public async Task ProcesarWebhookAsync_ColisionCaptura_DevuelveDuplicadoOSeOmite(
            string mensaje, bool esColision)
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            var uow = new FaultingUnitOfWork(
                Uow,
                saveException: ctx => ctx.ChangeTracker.Entries<CapturaEntrante>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("colision", new InvalidOperationException(mensaje))
                    : null);
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.ProcesarWebhookAsync(
                PayloadTexto("colision-cap", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            // Assert
            Assert.True(result.Success);
            if (esColision)
            {
                Assert.Equal(1, result.Data!.Duplicados);
                Assert.Equal(0, result.Data.Omitidos);
            }
            else
            {
                Assert.Equal(0, result.Data!.Duplicados);
                Assert.Equal(1, result.Data.Omitidos);
            }
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());
        }

        // ============================================================
        // Procesamiento de mensajes: consumos, audio, borrador y fallback
        // ============================================================

        [Fact]
        public async Task ProcesarWebhookAsync_ConsumoWhatsAppFalla_MarcaErrorYResponde()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            var client = new FakeWhatsAppCloudClient();
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.ObtenerConsumoAsync(It.IsAny<string>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoResumenDto>.SuccessResult(new ConsumoResumenDto { Cantidad = 0 }));
            consumo.Setup(c => c.RegistrarAsync(
                    "WhatsApp", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.Failure("fallo wa", "WA_ERROR"));
            var servicio = CrearServicio(client: client, consumo: consumo.Object);

            // Act
            var result = await servicio.ProcesarWebhookAsync(
                PayloadTexto("wa-consumo-falla", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.Error, captura.Estado);
            Assert.Contains("consumo de WhatsApp", captura.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("No se pudo procesar el mensaje", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(0, await DbContext.ConsumosServicio.CountAsync());
        }

        [Fact]
        public async Task ProcesarWebhookAsync_AudioConRegistroConsumoIAFallido_MarcaErrorYResponde()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            var client = new FakeWhatsAppCloudClient();
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.ObtenerConsumoAsync(It.IsAny<string>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoResumenDto>.SuccessResult(new ConsumoResumenDto { Cantidad = 0 }));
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
                .ReturnsAsync(OperationResult<ConsumoServicio>.Failure("fallo ia", "IA_ERROR"));

            // Caso 1: transcripción fallida con uso -> falla registro IA
            var transcripcionFalla = new FakeTranscripcion { Resultado = TranscripcionFallidaConUso() };
            var servicioFallaTranscripcion = CrearServicio(
                client: client, transcripcion: transcripcionFalla, consumo: consumo.Object);
            var r1 = await servicioFallaTranscripcion.ProcesarWebhookAsync(
                PayloadAudio("audio-ia-fail-1", Telefono, "media-1"));

            // Caso 2: transcripción exitosa -> falla registro IA
            var servicioOkTranscripcion = CrearServicio(
                client: client, transcripcion: new FakeTranscripcion(), consumo: consumo.Object);
            var r2 = await servicioOkTranscripcion.ProcesarWebhookAsync(
                PayloadAudio("audio-ia-fail-2", Telefono, "media-2"));

            // Assert
            Assert.Equal(1, r1.Data!.Omitidos);
            Assert.Equal(1, r2.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var c1 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "audio-ia-fail-1");
            var c2 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "audio-ia-fail-2");
            Assert.Equal(EstadoCaptura.Error, c1.Estado);
            Assert.Contains("consumo de IA", c1.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(EstadoCaptura.Error, c2.Estado);
            Assert.Contains("consumo de IA", c2.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("No se pudo procesar el mensaje", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task ProcesarWebhookAsync_BorradorSinObservacionYExtraccionNula_UsanTexto()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            var client = new FakeWhatsAppCloudClient();
            var extractorSinObs = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.SuccessResult(new ResultadoExtraccionIA
                {
                    Borrador = BorradorValidoSinObservacion(),
                    TokensEntrada = 10,
                    TokensSalida = 5,
                    CostoEstimadoUsd = 0.01m,
                    Proveedor = "Fake"
                })
            };
            var servicio = CrearServicio(client: client, extractor: extractorSinObs);

            // Act
            var r1 = await servicio.ProcesarWebhookAsync(
                PayloadTexto("obs-1", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            // Assert
            Assert.Equal(1, r1.Data!.Procesados);
            DbContext.ChangeTracker.Clear();
            var c1 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "obs-1");
            var d1 = CapturaBorradorJson.Deserializar(c1.BorradorJson);
            Assert.NotNull(d1);
            Assert.Equal("Pulvericé el lote 3 con glifosato 2 l/ha", d1!.Observacion);

            // Arrange: extractor exitoso con Borrador nulo
            var extractorSinBorrador = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.SuccessResult(new ResultadoExtraccionIA
                {
                    Borrador = null!,
                    TokensEntrada = 1,
                    TokensSalida = 1,
                    CostoEstimadoUsd = 0.01m,
                    Proveedor = "Fake"
                })
            };
            var servicioSinBorrador = CrearServicio(extractor: extractorSinBorrador);

            // Act
            var r2 = await servicioSinBorrador.ProcesarWebhookAsync(PayloadTexto("null-borrador", Telefono, "hola"));

            // Assert
            Assert.Equal(1, r2.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var c2 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "null-borrador");
            Assert.Equal(EstadoCaptura.Error, c2.Estado);
            var d2 = CapturaBorradorJson.Deserializar(c2.BorradorJson);
            Assert.NotNull(d2);
            Assert.Equal("hola", d2!.Observacion);
        }

        [Fact]
        public async Task ProcesarWebhookAsync_ConsumoLimpiaTracker_ActualizaCapturaDesprendida()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            var client = new FakeWhatsAppCloudClient();
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.ObtenerConsumoAsync(It.IsAny<string>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoResumenDto>.Failure("sin lectura", "DB_ERROR"));
            consumo.Setup(c => c.RegistrarAsync(
                    "WhatsApp", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .Callback(() => DbContext.ChangeTracker.Clear())
                .ReturnsAsync(OperationResult<ConsumoServicio>.SuccessResult(new ConsumoServicio
                {
                    Id = 1,
                    Servicio = "WhatsApp",
                    Cantidad = 1
                }));
            consumo.Setup(c => c.RegistrarAsync(
                    "IA", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.SuccessResult(new ConsumoServicio
                {
                    Id = 2,
                    Servicio = "IA",
                    Cantidad = 1
                }));
            var servicio = CrearServicio(client: client, consumo: consumo.Object);

            // Act
            var result = await servicio.ProcesarWebhookAsync(
                PayloadTexto("detached-1", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Procesados);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "detached-1");
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, captura.Estado);
            Assert.False(string.IsNullOrWhiteSpace(captura.BorradorJson));
            Assert.Null(captura.Error);
        }

        // ============================================================
        // Reintento de extracción
        // ============================================================

        [Fact]
        public async Task ReintentarExtraccionAsync_LicenciaInexistenteOInactiva_DevuelvePlanNotAllowed()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "r-lic", EstadoCaptura.Error, texto: "Pulvericé el lote 3 con glifosato 2 l/ha");
            DbContext.ChangeTracker.Clear();
            var servicioSinLicencia = CrearServicio(userContext: new FakeUserContext { IdLicencia = 77 });

            // Act
            var sinLicencia = await servicioSinLicencia.ReintentarExtraccionAsync(1);

            // Assert
            Assert.False(sinLicencia.Success);
            Assert.Equal("PLAN_NOT_ALLOWED", sinLicencia.ErrorCode);
            Assert.Equal("La licencia no está activa.", sinLicencia.ErrorMessage);

            using (TenantAccessor.BeginSystemScope("inactivar licencia"))
            {
                var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == 1);
                licencia.Activo = false;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            var servicio = CrearServicio();

            // Act
            var inactiva = await servicio.ReintentarExtraccionAsync(1);

            // Assert
            Assert.False(inactiva.Success);
            Assert.Equal("PLAN_NOT_ALLOWED", inactiva.ErrorCode);
            Assert.Equal("La licencia no está activa.", inactiva.ErrorMessage);
        }

        [Fact]
        public async Task ReintentarExtraccionAsync_SinPlanIAOCupoAgotado_DevuelveError()
        {
            // Arrange: plan no permite IA
            await SembrarNucleoAsync(permiteIA: false);
            await AgregarCapturaAsync(1, 1, 1, "r-noia", EstadoCaptura.Error, texto: "Pulvericé el lote 3 con glifosato 2 l/ha");
            DbContext.ChangeTracker.Clear();
            var servicioSinIa = CrearServicio();

            // Act
            var sinIa = await servicioSinIa.ReintentarExtraccionAsync(1);

            // Assert
            Assert.False(sinIa.Success);
            Assert.Equal("PLAN_NOT_ALLOWED", sinIa.ErrorCode);
            Assert.Equal("Tu plan no incluye asistencia de IA.", sinIa.ErrorMessage);

            // Arrange: cupo IA agotado
            await ClearDatabaseAsync();
            await SembrarNucleoAsync(cupoIA: 1);
            await AgregarCapturaAsync(2, 1, 1, "r-cupo", EstadoCaptura.Error, texto: "Pulvericé el lote 3 con glifosato 2 l/ha");
            await AddTestDataAsync(new ConsumoServicio
            {
                Id = 1,
                IdLicencia = 1,
                Servicio = "IA",
                Periodo = ConsumoServicioService.ObtenerPeriodo(TimeHelper.GetArgentinaTime()),
                Cantidad = 1
            });
            DbContext.ChangeTracker.Clear();
            var servicioCupo = CrearServicio();

            // Act
            var cupo = await servicioCupo.ReintentarExtraccionAsync(2);

            // Assert
            Assert.False(cupo.Success);
            Assert.Equal("CUPO_AGOTADO", cupo.ErrorCode);
            Assert.Equal("Cupo mensual de IA agotado.", cupo.ErrorMessage);
        }

        [Fact]
        public async Task ReintentarExtraccionAsync_RegistroConsumoIAFalla_DevuelveDatabaseError()
        {
            // Arrange
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "r-cons-falla", EstadoCaptura.Error,
                texto: "Pulvericé el lote 3 con glifosato 2 l/ha");
            DbContext.ChangeTracker.Clear();
            var consumo = new Mock<IConsumoServicioService>();
            consumo.Setup(c => c.ObtenerConsumoAsync("IA", It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoResumenDto>.SuccessResult(new ConsumoResumenDto
                {
                    Servicio = "IA",
                    Cantidad = 0
                }));
            consumo.Setup(c => c.RegistrarAsync(
                    "IA", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.Failure("fallo ia", "IA_ERROR"));
            var servicio = CrearServicio(consumo: consumo.Object);

            // Act
            var result = await servicio.ReintentarExtraccionAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo registrar el consumo de IA.", result.ErrorMessage);
        }

        [Fact]
        public async Task ReintentarExtraccionAsync_BorradorSinObservacion_UsaTextoOrigen()
        {
            // Arrange
            await SembrarNucleoAsync();
            const string texto = "Pulvericé el lote 3 con glifosato 2 l/ha";
            await AgregarCapturaAsync(1, 1, 1, "r-obs", EstadoCaptura.Error, texto: texto);
            DbContext.ChangeTracker.Clear();
            var extractor = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.SuccessResult(new ResultadoExtraccionIA
                {
                    Borrador = BorradorValidoSinObservacion(),
                    TokensEntrada = 5,
                    TokensSalida = 2,
                    CostoEstimadoUsd = 0.01m,
                    Proveedor = "Fake"
                })
            };
            var servicio = CrearServicio(extractor: extractor);

            // Act
            var result = await servicio.ReintentarExtraccionAsync(1);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data!.Borrador);
            Assert.Equal(texto, result.Data.Borrador!.Observacion);
        }

        [Fact]
        public async Task ReintentarExtraccionAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            var uow = new FaultingUnitOfWork(
                Uow,
                queryException: t => t == typeof(CapturaEntrante) ? new InvalidOperationException("db caida") : null);
            var servicio = CrearServicio(uow: uow);

            // Act
            var result = await servicio.ReintentarExtraccionAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo reintentar la extracción.", result.ErrorMessage);
        }

        // ============================================================
        // Cola persistente
        // ============================================================

        [Fact]
        public async Task ProcesarPendientesAsync_DuplicadoYOmision_MarcanColaProcesada()
        {
            // Arrange
            await SembrarBaseConVinculoAsync();
            await AgregarCapturaAsync(10, 1, 1, "q-dup", EstadoCaptura.PendienteConfirmacion,
                texto: "Pulvericé el lote 3 con glifosato 2 l/ha", borrador: BorradorPulverizacion());
            var ahora = TimeHelper.GetArgentinaTime().AddSeconds(-1);
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 1,
                ProveedorMessageId = "q-dup",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                Intentos = 0,
                ProximoIntento = ahora
            });
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 2,
                ProveedorMessageId = "q-om",
                Telefono = "5491100000000",
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "hola",
                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                Intentos = 0,
                ProximoIntento = ahora
            });
            DbContext.ChangeTracker.Clear();
            var client = new FakeWhatsAppCloudClient();
            var servicio = CrearServicio(client: client);

            // Act
            var result = await servicio.ProcesarPendientesAsync();

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.MensajesRecibidos);
            Assert.Equal(0, result.Data.Procesados);
            Assert.Equal(1, result.Data.Duplicados);
            Assert.Equal(1, result.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var filas = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
            Assert.All(filas, f => Assert.Equal(EstadoMensajeWebhookWhatsApp.Procesado, f.Estado));
            Assert.All(filas, f => Assert.Equal(1, f.Intentos));
            Assert.Equal(10, filas.Single(f => f.Id == 1).IdCapturaEntrante);
            Assert.Null(filas.Single(f => f.Id == 2).IdCapturaEntrante);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("No encontramos tu número", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task EncolarWebhookAsync_DbUpdateSinInnerYNoColision_Comportamiento()
        {
            // Arrange: colisión con mensaje en excepción externa
            var uowColision = new FaultingUnitOfWork(
                Uow,
                saveException: ctx => ctx.ChangeTracker.Entries<MensajeWebhookWhatsApp>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("Cannot insert duplicate key row")
                    : null);
            var servicioColision = CrearServicio(uow: uowColision);

            // Act
            var colision = await servicioColision.EncolarWebhookAsync(PayloadTexto("q-col-sin-inner", Telefono, "hola"));

            // Assert
            Assert.True(colision.Success);
            Assert.Equal(0, colision.Data!.Encolados);
            Assert.Equal(1, colision.Data.Duplicados);

            // Arrange: DbUpdateException que no es colisión
            DbContext.ChangeTracker.Clear();
            var uowNoColision = new FaultingUnitOfWork(
                Uow,
                saveException: ctx => ctx.ChangeTracker.Entries<MensajeWebhookWhatsApp>()
                    .Any(e => e.State == EntityState.Added)
                    ? new DbUpdateException("otro", new InvalidOperationException("otro"))
                    : null);
            var servicioNoColision = CrearServicio(uow: uowNoColision);

            // Act
            var noColision = await servicioNoColision.EncolarWebhookAsync(PayloadTexto("q-no-col", Telefono, "hola"));

            // Assert
            Assert.False(noColision.Success);
            Assert.Equal("DATABASE_ERROR", noColision.ErrorCode);
            Assert.Equal("No se pudieron encolar los mensajes del webhook.", noColision.ErrorMessage);
        }

        // ============================================================
        // Respuestas, cupos y configuración
        // ============================================================

        [Fact]
        public async Task ProcesarWebhookAsync_ResponderFallaOExcepcion_NoRompeElProcesamiento()
        {
            // Arrange: envío rechazado por el cliente
            await SembrarNucleoAsync();
            var clientFalla = new FakeWhatsAppCloudClient
            {
                EnvioResultado = OperationResult.Failure("sin envio", "HTTP_ERROR")
            };
            var servicioFalla = CrearServicio(client: clientFalla);

            // Act
            var r1 = await servicioFalla.ProcesarWebhookAsync(PayloadTexto("reply-fail-1", Telefono, "hola"));

            // Assert
            Assert.True(r1.Success);
            Assert.Equal(1, r1.Data!.Omitidos);

            // Arrange: excepción al responder
            var clientMock = new Mock<IWhatsAppCloudClient>();
            clientMock.Setup(c => c.EnviarTextoAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("red caida"));
            var servicioExcepcion = CrearServicio(client: clientMock.Object);

            // Act
            var r2 = await servicioExcepcion.ProcesarWebhookAsync(PayloadTexto("reply-fail-2", Telefono, "hola"));

            // Assert
            Assert.True(r2.Success);
            Assert.Equal(1, r2.Data!.Omitidos);
        }

        [Fact]
        public async Task ProcesarWebhookAsync_PublicBaseUrlConfigurada_UsaUrlEnRespuestas()
        {
            // Arrange
            await SembrarNucleoAsync(permiteWhatsApp: false);
            await AgregarVinculoAsync(1, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var config = CrearConfig(
                ("WhatsApp:Habilitado", "true"),
                ("WhatsApp:PhoneNumberId", "123456"),
                ("WhatsApp:AccessToken", "token-test"),
                ("WhatsApp:AppSecret", "secret-test"),
                ("WhatsApp:VerifyToken", "verify-test"),
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "ia-key"),
                ("App:PublicBaseUrl", "https://app.test/"));
            var client = new FakeWhatsAppCloudClient();
            var servicio = CrearServicio(config: config, client: client);

            // Act
            var result = await servicio.ProcesarWebhookAsync(PayloadTexto("url-base", Telefono, "hola"));

            // Assert
            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.Omitidos);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("https://app.test/Captura/Index"));
        }

        [Fact]
        public async Task ProcesarWebhookAsync_CuposCeroYLimiteNulo_Comportamiento()
        {
            // Caso cupo WhatsApp 0
            await SembrarNucleoAsync(cupoWhatsApp: 0, cupoIA: 10);
            await AgregarVinculoAsync(1, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var cliente = new FakeWhatsAppCloudClient();
            var servicioWaCero = CrearServicio(client: cliente);

            var rWaCero = await servicioWaCero.ProcesarWebhookAsync(PayloadTexto("cupo-wa-0", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            Assert.Equal(1, rWaCero.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var capWa = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "cupo-wa-0");
            Assert.Contains("cupo mensual de WhatsApp", capWa.Error, StringComparison.OrdinalIgnoreCase);

            // Caso cupo IA 0
            await ClearDatabaseAsync();
            await SembrarNucleoAsync(cupoWhatsApp: 10, cupoIA: 0);
            await AgregarVinculoAsync(2, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var servicioIaCero = CrearServicio(client: cliente);

            var rIaCero = await servicioIaCero.ProcesarWebhookAsync(PayloadTexto("cupo-ia-0", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            Assert.Equal(1, rIaCero.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var capIa = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "cupo-ia-0");
            Assert.Contains("cupo mensual de IA", capIa.Error, StringComparison.OrdinalIgnoreCase);

            // Caso cupo sin límite (null)
            await ClearDatabaseAsync();
            await SembrarNucleoAsync(cupoWhatsApp: null, cupoIA: null);
            await AgregarVinculoAsync(3, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var servicioSinLimite = CrearServicio(client: new FakeWhatsAppCloudClient());

            var rSinLimite = await servicioSinLimite.ProcesarWebhookAsync(PayloadTexto("cupo-null", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            Assert.Equal(1, rSinLimite.Data!.Procesados);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.PendienteConfirmacion,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "cupo-null")).Estado);
        }

        [Fact]
        public async Task Constructor_ConfiguracionNula_UsaValoresPorDefecto()
        {
            // Arrange
            await SembrarNucleoAsync();
            DbContext.ChangeTracker.Clear();
            var servicio = new WhatsAppService(
                Uow,
                NullLogger<WhatsAppService>.Instance,
                Contexto,
                TenantAccessor,
                null!,
                new FakeWhatsAppCloudClient(),
                new FakeTranscripcion(),
                new FakeExtractor(),
                CrearConsumoServicio());

            // Act
            var estado = await servicio.ObtenerEstadoAsync();

            // Assert
            Assert.True(estado.Success, estado.ErrorMessage);
            Assert.False(estado.Data!.Configurado);
        }
    }
}
