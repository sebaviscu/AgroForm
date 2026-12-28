using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E de ramas de error/fallback de WhatsAppService:
    /// cola persistente (Encolar/ProcesarPendientes), excepciones del webhook
    /// sincrono y fallbacks de campania/consumo IA.
    /// </summary>
    public class Fase2CoberturaWhatsAppExtraTests : Fase2TestBase
    {
        private const string Telefono = "5491155551234";

        private sealed class UnitOfWorkSaveWrapper : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Func<Task<int>> _save;

            public UnitOfWorkSaveWrapper(IUnitOfWork inner, Func<Task<int>> save)
            {
                _inner = inner;
                _save = save;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => _save();
        }

        private WhatsAppService CrearServicioConUow(IUnitOfWork uow)
            => new(
                uow,
                NullLogger<WhatsAppService>.Instance,
                Contexto,
                TenantAccessor,
                ConfigWhatsAppHabilitado(),
                new FakeWhatsAppCloudClient(),
                new FakeTranscripcion(),
                new FakeExtractor(),
                CrearConsumoServicio());

        private async Task SembrarBaseConVinculoAsync(bool crearCampania = true)
        {
            await SembrarNucleoAsync(crearCampania: crearCampania);
            await AgregarVinculoAsync(1, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task Encolar_EstructuraInvalidaColisionYErrorDeBase()
        {
            var service = CrearWhatsAppService();

            var arreglo = await service.EncolarWebhookAsync("[]");
            Assert.False(arreglo.Success);
            Assert.Equal("INVALID_PAYLOAD", arreglo.ErrorCode);

            var estructura = await service.EncolarWebhookAsync("""{"entry":"x"}""");
            Assert.False(estructura.Success);
            Assert.Equal("INVALID_PAYLOAD", estructura.ErrorCode);
            Assert.Equal("El payload del webhook tiene una estructura inválida.", estructura.ErrorMessage);

            foreach (var mensajeError in new[]
                     {
                         "Violation of UNIQUE KEY UX_MensajesWebhookWhatsApp_ProveedorMessageId",
                         "Cannot insert duplicate key row",
                         "UNIQUE constraint failed: MensajesWebhookWhatsApp.ProveedorMessageId"
                     })
            {
                var wrapper = new UnitOfWorkSaveWrapper(
                    Uow,
                    () => throw new DbUpdateException(
                        "colision", new InvalidOperationException(mensajeError)));
                var servicioColision = CrearServicioConUow(wrapper);

                var colision = await servicioColision.EncolarWebhookAsync(
                    PayloadTexto("dup-" + Guid.NewGuid().ToString("N")[..6], Telefono, "hola"));

                Assert.True(colision.Success, colision.ErrorMessage);
                Assert.Equal(0, colision.Data!.Encolados);
                Assert.Equal(1, colision.Data.Duplicados);
            }

            var wrapperError = new UnitOfWorkSaveWrapper(
                Uow, () => throw new InvalidOperationException("db caida"));
            var servicioError = CrearServicioConUow(wrapperError);
            var error = await servicioError.EncolarWebhookAsync(
                PayloadTexto("err-db", Telefono, "hola"));
            Assert.False(error.Success);
            Assert.Equal("DATABASE_ERROR", error.ErrorCode);
            Assert.Equal("No se pudieron encolar los mensajes del webhook.", error.ErrorMessage);
        }

        [Fact]
        public async Task Encolar_ProcesandoVencidoOConFechaNulaSeReencolaYProcesandoRecienteQuedaDuplicado()
        {
            await SembrarNucleoAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 1,
                ProveedorMessageId = "q-venc-null",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "hola",
                Estado = EstadoMensajeWebhookWhatsApp.Procesando,
                Intentos = 1,
                FechaInicioProcesamiento = null,
                Error = "previo"
            });
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 2,
                ProveedorMessageId = "q-venc-old",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "hola",
                Estado = EstadoMensajeWebhookWhatsApp.Procesando,
                Intentos = 1,
                FechaInicioProcesamiento = ahora.AddHours(-2)
            });
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 3,
                ProveedorMessageId = "q-reciente",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "hola",
                Estado = EstadoMensajeWebhookWhatsApp.Procesando,
                Intentos = 1,
                FechaInicioProcesamiento = ahora
            });
            DbContext.ChangeTracker.Clear();
            var service = CrearWhatsAppService();

            var vencidoNull = await service.EncolarWebhookAsync(PayloadTexto("q-venc-null", Telefono, "hola"));
            Assert.True(vencidoNull.Success, vencidoNull.ErrorMessage);
            Assert.Equal(1, vencidoNull.Data!.Encolados);

            var vencidoOld = await service.EncolarWebhookAsync(PayloadTexto("q-venc-old", Telefono, "hola"));
            Assert.True(vencidoOld.Success, vencidoOld.ErrorMessage);
            Assert.Equal(1, vencidoOld.Data!.Encolados);

            var reciente = await service.EncolarWebhookAsync(PayloadTexto("q-reciente", Telefono, "hola"));
            Assert.True(reciente.Success, reciente.ErrorMessage);
            Assert.Equal(0, reciente.Data!.Encolados);
            Assert.Equal(1, reciente.Data.Duplicados);

            DbContext.ChangeTracker.Clear();
            var fila1 = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync(m => m.Id == 1);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Pendiente, fila1.Estado);
            Assert.Null(fila1.FechaInicioProcesamiento);
            Assert.Null(fila1.Error);
            Assert.NotNull(fila1.ProximoIntento);

            var fila2 = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync(m => m.Id == 2);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Pendiente, fila2.Estado);

            var fila3 = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync(m => m.Id == 3);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Procesando, fila3.Estado);
        }

        [Fact]
        public async Task ProcesarPendientes_MaxIntentosProcesandoConFechaNulaYProximoNulo()
        {
            await SembrarBaseConVinculoAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            var config = CrearConfig(
                ("WhatsApp:Habilitado", "true"),
                ("WhatsApp:PhoneNumberId", "123456"),
                ("WhatsApp:AccessToken", "token-test"),
                ("WhatsApp:AppSecret", "secret-test"),
                ("WhatsApp:VerifyToken", "verify-test"),
                ("WhatsApp:WebhookMaxIntentos", "1"),
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "ia-key"));
            var service = CrearWhatsAppService(config: config);

            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 1,
                ProveedorMessageId = "q-max",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                Intentos = 1,
                ProximoIntento = ahora
            });
            DbContext.ChangeTracker.Clear();

            var max = await service.ProcesarPendientesAsync();
            Assert.True(max.Success, max.ErrorMessage);
            Assert.Equal(1, max.Data!.Errores);
            Assert.Equal(1, max.Data.Omitidos);
            Assert.Equal(0, max.Data.Procesados);

            DbContext.ChangeTracker.Clear();
            var filaMax = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync(m => m.Id == 1);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Error, filaMax.Estado);
            Assert.Contains("máximo de intentos", filaMax.Error);
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());

            // Con maximo 5, ProximoIntento nulo y un Procesando sin fecha se recupera y procesa.
            var configNormal = ConfigWhatsAppHabilitado();
            var serviceNormal = CrearWhatsAppService(config: configNormal);
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 2,
                ProveedorMessageId = "q-proximo-nulo",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                Intentos = 0,
                ProximoIntento = null
            });
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 3,
                ProveedorMessageId = "q-procesando-null",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                Estado = EstadoMensajeWebhookWhatsApp.Procesando,
                Intentos = 0,
                FechaInicioProcesamiento = null
            });
            DbContext.ChangeTracker.Clear();

            var recuperados = await serviceNormal.ProcesarPendientesAsync();
            Assert.True(recuperados.Success, recuperados.ErrorMessage);
            Assert.Equal(2, recuperados.Data!.Procesados);
            DbContext.ChangeTracker.Clear();
            Assert.All(
                await DbContext.MensajesWebhookWhatsApp.AsNoTracking().Where(m => m.Id == 2 || m.Id == 3).ToListAsync(),
                m => Assert.Equal(EstadoMensajeWebhookWhatsApp.Procesado, m.Estado));
        }

        [Fact]
        public async Task ProcesarPendientes_BackoffTopeYCapturaErrorSinMensaje()
        {
            await SembrarBaseConVinculoAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            var extractor = new FakeExtractor
            {
                Handler = _ => throw new InvalidOperationException("fallo inesperado")
            };
            var config = CrearConfig(
                ("WhatsApp:Habilitado", "true"),
                ("WhatsApp:PhoneNumberId", "123456"),
                ("WhatsApp:AccessToken", "token-test"),
                ("WhatsApp:AppSecret", "secret-test"),
                ("WhatsApp:VerifyToken", "verify-test"),
                ("WhatsApp:WebhookMaxIntentos", "10"),
                ("WhatsApp:WebhookBackoffSegundos", "3600"),
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "ia-key"));
            var service = CrearWhatsAppService(config: config, extractor: extractor);
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 1,
                ProveedorMessageId = "q-backoff",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "Pulvericé el lote 3",
                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                Intentos = 6,
                ProximoIntento = ahora
            });
            DbContext.ChangeTracker.Clear();

            var r = await service.ProcesarPendientesAsync();
            Assert.True(r.Success, r.ErrorMessage);
            Assert.Equal(1, r.Data!.Errores);
            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync(m => m.Id == 1);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Pendiente, fila.Estado);
            Assert.Equal(7, fila.Intentos);
            Assert.Equal("No se pudo procesar el mensaje.", fila.Error);
            Assert.NotNull(fila.ProximoIntento);
            Assert.True(fila.ProximoIntento >= ahora.AddSeconds(3500));

            // Captura en Error con Error vacio: la cola usa el mensaje por defecto.
            await AddTestDataAsync(new CapturaEntrante
            {
                Id = 10,
                IdLicencia = 1,
                IdUsuario = 1,
                Canal = CanalCaptura.WhatsApp,
                ProveedorMessageId = "q-cap-error-vacia",
                TipoMensaje = TipoMensajeCaptura.Texto,
                Estado = EstadoCaptura.Error,
                Error = "   "
            });
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 2,
                ProveedorMessageId = "q-cap-error-vacia",
                Telefono = "5491100000000",
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "hola",
                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                Intentos = 0,
                ProximoIntento = ahora
            });
            DbContext.ChangeTracker.Clear();

            var r2 = await service.ProcesarPendientesAsync();
            Assert.True(r2.Success, r2.ErrorMessage);
            Assert.Equal(1, r2.Data!.Errores);
            Assert.Equal(1, r2.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var fila2 = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync(m => m.Id == 2);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Error, fila2.Estado);
            Assert.Equal("No se pudo procesar el mensaje.", fila2.Error);
            Assert.Equal(10, fila2.IdCapturaEntrante);
        }

        [Fact]
        public async Task ProcesarPendientes_CancelacionReintentaYErrorDeBase()
        {
            await SembrarBaseConVinculoAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            using var cts = new CancellationTokenSource();
            var extractor = new FakeExtractor
            {
                Handler = _ =>
                {
                    cts.Cancel();
                    throw new OperationCanceledException();
                }
            };
            var service = CrearWhatsAppService(extractor: extractor);
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 1,
                ProveedorMessageId = "q-cancel",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                Intentos = 0,
                ProximoIntento = ahora
            });
            DbContext.ChangeTracker.Clear();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ProcesarPendientesAsync(cancellationToken: cts.Token));

            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync(m => m.Id == 1);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Pendiente, fila.Estado);
            Assert.Equal(1, fila.Intentos);
            Assert.Contains("cancelado", fila.Error);

            // Un token ya cancelado corta antes de tomar la cola.
            using var cts2 = new CancellationTokenSource();
            cts2.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ProcesarPendientesAsync(cancellationToken: cts2.Token));

            // Error de base: devuelve DATABASE_ERROR controlado.
            DbContext.Dispose();
            var error = await service.ProcesarPendientesAsync();
            Assert.False(error.Success);
            Assert.Equal("DATABASE_ERROR", error.ErrorCode);
        }

        [Fact]
        public async Task ProcesarWebhook_MensajeConExcepcionSeOmiteYLoggea()
        {
            await SembrarBaseConVinculoAsync();
            var extractor = new FakeExtractor
            {
                Handler = _ => throw new InvalidOperationException("fallo inesperado")
            };
            var service = CrearWhatsAppService(extractor: extractor);

            var resultado = await service.ProcesarWebhookAsync(
                PayloadTexto("m-exc", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal(1, resultado.Data!.Omitidos);
            Assert.Equal(0, resultado.Data.Procesados);
        }

        [Fact]
        public async Task ProcesarWebhook_CancelacionSePropaga()
        {
            await SembrarBaseConVinculoAsync();
            using var cts = new CancellationTokenSource();
            var extractor = new FakeExtractor
            {
                Handler = _ => throw new OperationCanceledException()
            };
            var service = CrearWhatsAppService(extractor: extractor);
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ProcesarWebhookAsync(
                    PayloadTexto("m-cancelado", Telefono, "Pulvericé el lote 3"), cts.Token));
        }

        [Fact]
        public async Task ProcesarWebhook_SinCampaniaActivaOConsumoIAFallido_DejaCapturaErrorYResponde()
        {
            // Sin campania activa: falla el catalogo y crea captura Error.
            await SembrarBaseConVinculoAsync(crearCampania: false);
            var client = new FakeWhatsAppCloudClient();
            var extractor = new FakeExtractor();
            var service = new WhatsAppService(
                Uow,
                NullLogger<WhatsAppService>.Instance,
                Contexto,
                TenantAccessor,
                ConfigWhatsAppHabilitado(),
                client,
                new FakeTranscripcion(),
                extractor,
                CrearConsumoServicio());
            var r = await service.ProcesarWebhookAsync(
                PayloadTexto("m-sin-campania", Telefono, "Pulvericé el lote 3"));
            Assert.True(r.Success, r.ErrorMessage);
            Assert.Equal(1, r.Data!.Omitidos);
            Assert.Empty(extractor.Pedidos);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.Error, captura.Estado);
            Assert.Contains("campaña activa", captura.Error, StringComparison.OrdinalIgnoreCase);

            // Consumo IA fallido: la captura queda Error y se avisa al usuario.
            await ClearDatabaseAsync();
            await SembrarBaseConVinculoAsync();
            var consumos = new Mock<IConsumoServicioService>();
            consumos.Setup(c => c.ObtenerConsumoAsync(It.IsAny<string>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoResumenDto>.SuccessResult(new ConsumoResumenDto
                {
                    Servicio = "WhatsApp",
                    Periodo = "202612",
                    Cantidad = 0
                }));
            consumos.Setup(c => c.RegistrarAsync(
                    "WhatsApp", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.SuccessResult(new ConsumoServicio
                {
                    Id = 1,
                    Servicio = "WhatsApp",
                    Cantidad = 1
                }));
            consumos.Setup(c => c.RegistrarAsync(
                    "IA", It.IsAny<int>(), It.IsAny<long>(), It.IsAny<long>(),
                    It.IsAny<decimal>(), It.IsAny<DateTime?>()))
                .ReturnsAsync(OperationResult<ConsumoServicio>.Failure("fallo ia", "DATABASE_ERROR"));
            var client2 = new FakeWhatsAppCloudClient();
            var service2 = new WhatsAppService(
                Uow,
                NullLogger<WhatsAppService>.Instance,
                Contexto,
                TenantAccessor,
                ConfigWhatsAppHabilitado(),
                client2,
                new FakeTranscripcion(),
                new FakeExtractor(),
                consumos.Object);

            var r2 = await service2.ProcesarWebhookAsync(
                PayloadTexto("m-ia-falla", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));
            Assert.True(r2.Success, r2.ErrorMessage);
            Assert.Equal(1, r2.Data!.Omitidos);
            DbContext.ChangeTracker.Clear();
            var captura2 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.Error, captura2.Estado);
            Assert.Contains("consumo de IA", captura2.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Single(client2.Enviados);
        }
    }
}
