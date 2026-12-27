using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2WhatsAppColaTests : Fase2TestBase
    {
        private const string Telefono = "5491155551234";

        private static string PayloadTexto(string id, string texto)
            => $$"""
            {
              "entry": [{
                "changes": [{
                  "value": {
                    "messages": [{
                      "id": "{{id}}",
                      "from": "{{Telefono}}",
                      "type": "text",
                      "text": { "body": "{{texto}}" }
                    }]
                  }
                }]
              }]
            }
            """;

        private async Task SembrarBaseAsync()
        {
            await SembrarNucleoAsync();
            await AgregarVinculoAsync(1, 1, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task Encolar_ValidaPayloadYEncolaSinProcesarNiEnviarMensajes()
        {
            await SembrarBaseAsync();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);

            var vacio = await service.EncolarWebhookAsync("");
            Assert.False(vacio.Success);
            Assert.Equal("INVALID_PAYLOAD", vacio.ErrorCode);

            var invalido = await service.EncolarWebhookAsync("no-json");
            Assert.False(invalido.Success);
            Assert.Equal("INVALID_PAYLOAD", invalido.ErrorCode);

            var payload = PayloadTexto("q1", "Pulveric\u00e9 el lote 3 con glifosato 2 l/ha");
            var result = await service.EncolarWebhookAsync(payload);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.MensajesRecibidos);
            Assert.Equal(1, result.Data.Encolados);
            Assert.Equal(0, result.Data.Procesados);
            Assert.Equal(0, result.Data.Duplicados);

            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal("q1", fila.ProveedorMessageId);
            Assert.Equal(Telefono, fila.Telefono);
            Assert.Equal(TipoMensajeCaptura.Texto, fila.TipoMensaje);
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Pendiente, fila.Estado);
            Assert.Equal(0, fila.Intentos);
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());
            Assert.Empty(client.Enviados);

            var duplicado = await service.EncolarWebhookAsync(payload);
            Assert.True(duplicado.Success);
            Assert.Equal(0, duplicado.Data!.Encolados);
            Assert.Equal(1, duplicado.Data.Duplicados);
            Assert.Equal(1, await DbContext.MensajesWebhookWhatsApp.CountAsync());
        }

        [Fact]
        public async Task ProcesarPendientes_ProcesaMensajeCreaCapturaYDejaColaProcesada()
        {
            await SembrarBaseAsync();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);
            var payload = PayloadTexto("q2", "Pulveric\u00e9 el lote 3 con glifosato 2 l/ha");

            await service.EncolarWebhookAsync(payload);
            var result = await service.ProcesarPendientesAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.MensajesRecibidos);
            Assert.Equal(1, result.Data.Procesados);
            Assert.Equal(0, result.Data.Errores);

            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, captura.Estado);
            Assert.Equal("q2", captura.ProveedorMessageId);

            var fila = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Procesado, fila.Estado);
            Assert.Equal(1, fila.Intentos);
            Assert.Equal(captura.Id, fila.IdCapturaEntrante);
            Assert.Null(fila.Error);
            Assert.NotNull(fila.FechaFinProcesamiento);
            Assert.Null(fila.FechaInicioProcesamiento);
            Assert.Single(client.Enviados);

            // Ya procesado: una nueva corrida no reprocesa.
            var segunda = await service.ProcesarPendientesAsync();
            Assert.True(segunda.Success);
            Assert.Equal(0, segunda.Data!.MensajesRecibidos);
            Assert.Equal(1, await DbContext.CapturasEntrantes.CountAsync());
        }

        [Fact]
        public async Task ProcesarPendientes_CapturaEnErrorDejaColaErrorYPermiteReintentoDelProveedor()
        {
            await SembrarBaseAsync();
            var extractor = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.Failure("proveedor ca\u00eddo")
            };
            var service = CrearWhatsAppService(extractor: extractor);
            var payload = PayloadTexto("q3", "Pulveric\u00e9 el lote 3 con glifosato 2 l/ha");

            await service.EncolarWebhookAsync(payload);
            var primera = await service.ProcesarPendientesAsync();
            Assert.True(primera.Success);
            Assert.Equal(1, primera.Data!.Errores);
            Assert.Equal(0, primera.Data.Procesados);

            DbContext.ChangeTracker.Clear();
            var filaError = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Error, filaError.Estado);
            Assert.Equal(1, filaError.Intentos);
            Assert.False(string.IsNullOrWhiteSpace(filaError.Error));
            var capturaError = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.Error, capturaError.Estado);

            // El proveedor reintenta el mismo mensaje: la cola en Error se
            // reencola y el procesamiento exitoso reemplaza la captura Error.
            extractor.Handler = req => OperationResult<ResultadoExtraccionIA>.SuccessResult(new ResultadoExtraccionIA
            {
                Borrador = ReglasExtraccionLabor.Extraer(req),
                TokensEntrada = 1,
                TokensSalida = 1,
                CostoEstimadoUsd = 0m,
                Proveedor = "Fake"
            });
            var reintentoEncolado = await service.EncolarWebhookAsync(payload);
            Assert.True(reintentoEncolado.Success);
            Assert.Equal(1, reintentoEncolado.Data!.Encolados);

            var segunda = await service.ProcesarPendientesAsync();
            Assert.True(segunda.Success);
            Assert.Equal(1, segunda.Data!.Procesados);
            DbContext.ChangeTracker.Clear();
            var filaOk = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Procesado, filaOk.Estado);
            Assert.Equal(2, filaOk.Intentos);
            var capturaOk = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, capturaOk.Estado);
        }

        [Fact]
        public async Task Encolar_ErrorEnMaximoDeIntentos_NoSeReencola()
        {
            await SembrarBaseAsync();
            var extractor = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.Failure("proveedor ca\u00eddo")
            };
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
            var service = CrearWhatsAppService(config: config, extractor: extractor);
            var payload = PayloadTexto("q4", "Pulveric\u00e9 el lote 3 con glifosato 2 l/ha");

            await service.EncolarWebhookAsync(payload);
            await service.ProcesarPendientesAsync();
            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Error, fila.Estado);
            Assert.Equal(1, fila.Intentos);

            var reintento = await service.EncolarWebhookAsync(payload);
            Assert.True(reintento.Success);
            Assert.Equal(0, reintento.Data!.Encolados);
            Assert.Equal(1, reintento.Data.Duplicados);
        }

        [Fact]
        public async Task ProcesarPendientes_ExcepcionNoControladaReintentaConBackoffYAlMaximoQuedaError()
        {
            await SembrarBaseAsync();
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
                ("WhatsApp:WebhookMaxIntentos", "2"),
                ("WhatsApp:WebhookBackoffSegundos", "30"),
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "ia-key"));
            var service = CrearWhatsAppService(config: config, extractor: extractor);
            var payload = PayloadTexto("q5", "Pulveric\u00e9 el lote 3 con glifosato 2 l/ha");

            await service.EncolarWebhookAsync(payload);
            var primera = await service.ProcesarPendientesAsync();
            Assert.True(primera.Success);
            Assert.Equal(1, primera.Data!.Errores);

            DbContext.ChangeTracker.Clear();
            var pendiente = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Pendiente, pendiente.Estado);
            Assert.Equal(1, pendiente.Intentos);
            Assert.False(string.IsNullOrWhiteSpace(pendiente.Error));
            Assert.NotNull(pendiente.ProximoIntento);
            Assert.True(pendiente.ProximoIntento > TimeHelper.GetArgentinaTime());

            // Backoff vigente: no se reintenta todavía.
            var duranteBackoff = await service.ProcesarPendientesAsync();
            Assert.True(duranteBackoff.Success);
            Assert.Equal(0, duranteBackoff.Data!.MensajesRecibidos);

            // Simulamos que venció el backoff y se agota el máximo de intentos.
            var fila = await DbContext.MensajesWebhookWhatsApp.SingleAsync();
            fila.ProximoIntento = TimeHelper.GetArgentinaTime().AddSeconds(-1);
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            var segunda = await service.ProcesarPendientesAsync();
            Assert.True(segunda.Success);
            Assert.Equal(1, segunda.Data!.Errores);

            DbContext.ChangeTracker.Clear();
            var error = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Error, error.Estado);
            Assert.Equal(2, error.Intentos);
            Assert.False(string.IsNullOrWhiteSpace(error.Error));
        }

        [Fact]
        public async Task ProcesarPendientes_ProcesandoVencidoSeRecuperaYProcesa()
        {
            await SembrarBaseAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new MensajeWebhookWhatsApp
            {
                Id = 1,
                ProveedorMessageId = "q6",
                Telefono = Telefono,
                TipoMensaje = TipoMensajeCaptura.Texto,
                Texto = "Pulveric\u00e9 el lote 3 con glifosato 2 l/ha",
                Estado = EstadoMensajeWebhookWhatsApp.Procesando,
                Intentos = 1,
                FechaInicioProcesamiento = ahora.AddHours(-1),
                ProximoIntento = null
            });
            DbContext.ChangeTracker.Clear();
            var service = CrearWhatsAppService();

            var result = await service.ProcesarPendientesAsync();

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Procesados);
            DbContext.ChangeTracker.Clear();
            var fila = await DbContext.MensajesWebhookWhatsApp.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoMensajeWebhookWhatsApp.Procesado, fila.Estado);
            Assert.Equal(2, fila.Intentos);
            Assert.Equal(EstadoCaptura.PendienteConfirmacion,
                (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync()).Estado);
        }
    }
}
