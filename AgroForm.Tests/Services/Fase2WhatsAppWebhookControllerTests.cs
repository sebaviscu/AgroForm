using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2WhatsAppWebhookControllerTests : Fase2TestBase
    {
        private const string Telefono = "5491155551234";

        // ============================================================
        // WhatsAppService.ProcesarWebhookAsync
        // ============================================================

        private async Task SembrarVinculoVerificadoAsync(int id = 1, int licencia = 1, int usuario = 1, string? telefono = null)
        {
            await AgregarVinculoAsync(id, licencia, usuario, telefono ?? Telefono, EstadoVinculoWhatsApp.Verificado);
        }

        [Fact]
        public async Task Webhook_TextoCompleto_CreaCapturaPendienteConsumosYRespondeSinCrearEntidad()
        {
            await SembrarNucleoAsync();
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();

            var client = new FakeWhatsAppCloudClient();
            var extractor = new FakeExtractor();
            var service = CrearWhatsAppService(client: client, extractor: extractor);
            var payload = PayloadTexto("m1", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha");

            var result = await service.ProcesarWebhookAsync(payload);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data.MensajesRecibidos);
            Assert.Equal(1, result.Data.Procesados);
            Assert.Equal(0, result.Data.Duplicados);
            Assert.Equal(0, result.Data.Omitidos);

            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(1, captura.IdLicencia);
            Assert.Equal(1, captura.IdUsuario);
            Assert.Equal(CanalCaptura.WhatsApp, captura.Canal);
            Assert.Equal("m1", captura.ProveedorMessageId);
            Assert.Equal(TipoMensajeCaptura.Texto, captura.TipoMensaje);
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, captura.Estado);
            Assert.NotNull(captura.FechaExpira);
            Assert.True(captura.FechaExpira > TimeHelper.GetArgentinaTime());
            Assert.Null(captura.Error);
            var draft = CapturaBorradorJson.Deserializar(captura.BorradorJson);
            Assert.NotNull(draft);
            Assert.Equal("Pulverizacion", draft!.TipoLabor);
            Assert.Equal(1, draft.IdLote);
            Assert.Equal(1, draft.IdProductoAgroquimico);
            Assert.Equal(2m, draft.Dosis);
            Assert.True(draft.ConsumoRegistrado);
            Assert.False(string.IsNullOrWhiteSpace(draft.Resumen));

            Assert.Equal(0, await DbContext.Pulverizaciones.CountAsync());
            var consumos = await DbContext.ConsumosServicio.AsNoTracking().ToListAsync();
            Assert.Equal(2, consumos.Count);
            var whatsApp = consumos.Single(c => c.Servicio == "WhatsApp");
            Assert.Equal(1, whatsApp.Cantidad);
            var ia = consumos.Single(c => c.Servicio == "IA");
            Assert.Equal(1, ia.Cantidad);
            Assert.Equal(20, ia.TokensEntrada);
            Assert.Equal(10, ia.TokensSalida);
            Assert.Equal(0.02m, ia.CostoEstimadoUsd);

            var enviado = Assert.Single(client.Enviados);
            Assert.Equal(Telefono, enviado.Telefono);
            Assert.Contains("Confirmá", enviado.Mensaje, StringComparison.OrdinalIgnoreCase);

            // Reintento del webhook: dedupe idempotente, sin más capturas ni consumos.
            var duplicado = await service.ProcesarWebhookAsync(payload);
            Assert.True(duplicado.Success);
            Assert.Equal(1, duplicado.Data.Duplicados);
            Assert.Equal(0, duplicado.Data.Procesados);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.CapturasEntrantes.CountAsync());
            Assert.Equal(2, await DbContext.ConsumosServicio.CountAsync());
            Assert.Single(client.Enviados);
        }

        [Fact]
        public async Task Webhook_SinVinculoPendienteODuplicadoEntreLicencias_NoProcesa()
        {
            await SembrarNucleoAsync();
            DbContext.ChangeTracker.Clear();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);

            var sinVinculo = await service.ProcesarWebhookAsync(PayloadTexto("m1", Telefono, "hola"));
            Assert.True(sinVinculo.Success);
            Assert.Equal(1, sinVinculo.Data.Omitidos);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("No encontramos tu número", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());

            await AgregarVinculoAsync(2, 1, 1, Telefono, EstadoVinculoWhatsApp.Pendiente);
            DbContext.ChangeTracker.Clear();
            var pendiente = await service.ProcesarWebhookAsync(PayloadTexto("m2", Telefono, "hola"));
            Assert.Equal(1, pendiente.Data.Omitidos);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("pendiente de verificación", StringComparison.OrdinalIgnoreCase));

            await AgregarVinculoAsync(3, 2, 1, Telefono, EstadoVinculoWhatsApp.Verificado);
            DbContext.ChangeTracker.Clear();
            var multiples = await service.ProcesarWebhookAsync(PayloadTexto("m3", Telefono, "hola"));
            Assert.Equal(1, multiples.Data.Omitidos);
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("más de un vínculo", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(0, await DbContext.CapturasEntrantes.CountAsync());
        }

        [Fact]
        public async Task Webhook_PlanNoPermiteOCupoAgotado_RegistraErrorSinConsumirIA()
        {
            await SembrarNucleoAsync(permiteWhatsApp: false);
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();
            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);

            var noWhatsApp = await service.ProcesarWebhookAsync(PayloadTexto("m1", Telefono, "hola"));
            Assert.Equal(1, noWhatsApp.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoCaptura.Error, captura.Estado);
            Assert.Contains("WhatsApp", captura.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.ConsumosServicio.CountAsync());
            Assert.Contains(client.Enviados, e => e.Mensaje.Contains("/Captura/Index"));

            // Plan no permite IA.
            await ClearDatabaseAsync();
            await SembrarNucleoAsync(permiteIA: false);
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();
            var noIA = await CrearWhatsAppService(client: client).ProcesarWebhookAsync(PayloadTexto("m2", Telefono, "hola"));
            Assert.Equal(1, noIA.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(EstadoCaptura.Error, (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync()).Estado);
            Assert.Equal(0, await DbContext.ConsumosServicio.CountAsync());

            // Cupo WhatsApp agotado (cupo = 1; primer mensaje consume, segundo bloquea).
            await ClearDatabaseAsync();
            await SembrarNucleoAsync(cupoWhatsApp: 1, cupoIA: 10);
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();
            var serviceCupo = CrearWhatsAppService(client: client);
            var primero = await serviceCupo.ProcesarWebhookAsync(PayloadTexto("m3", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));
            Assert.Equal(1, primero.Data.Procesados);
            var segundo = await serviceCupo.ProcesarWebhookAsync(PayloadTexto("m4", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));
            Assert.Equal(1, segundo.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var bloqueada = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "m4");
            Assert.Equal(EstadoCaptura.Error, bloqueada.Estado);
            Assert.Contains("cupo mensual de WhatsApp", bloqueada.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await DbContext.ConsumosServicio.CountAsync(c => c.Servicio == "WhatsApp"));
            Assert.Equal(1, await DbContext.ConsumosServicio.CountAsync(c => c.Servicio == "IA"));

            // Cupo IA agotado: primer mensaje consume IA, segundo queda bloqueado antes de IA.
            await ClearDatabaseAsync();
            await SembrarNucleoAsync(cupoWhatsApp: 10, cupoIA: 1);
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();
            var serviceCupoIA = CrearWhatsAppService(client: client);
            Assert.Equal(1, (await serviceCupoIA.ProcesarWebhookAsync(PayloadTexto("m5", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"))).Data.Procesados);
            var bloqueoIA = await serviceCupoIA.ProcesarWebhookAsync(PayloadTexto("m6", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));
            Assert.Equal(1, bloqueoIA.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var capturaIA = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "m6");
            Assert.Contains("cupo mensual de IA", capturaIA.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await DbContext.ConsumosServicio.CountAsync(c => c.Servicio == "IA"));
        }

        [Fact]
        public async Task Webhook_AudioExitosoYFallosDeDescargaOTranscripcion()
        {
            await SembrarNucleoAsync();
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();

            var client = new FakeWhatsAppCloudClient();
            var transcripcion = new FakeTranscripcion();
            var extractor = new FakeExtractor();
            var service = CrearWhatsAppService(client: client, transcripcion: transcripcion, extractor: extractor);

            var ok = await service.ProcesarWebhookAsync(PayloadAudio("a1", Telefono, "media-audio"));
            Assert.True(ok.Success);
            Assert.Equal(1, ok.Data.Procesados);
            Assert.Equal(1, transcripcion.Llamadas);
            Assert.Equal("audio/ogg", transcripcion.UltimoContentType);
            Assert.Single(client.Descargas);
            DbContext.ChangeTracker.Clear();
            var captura = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "a1");
            Assert.Equal(TipoMensajeCaptura.Audio, captura.TipoMensaje);
            Assert.Equal("Pulvericé el lote 3 con glifosato 2 l/ha", captura.Transcripcion);
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, captura.Estado);
            var ia = await DbContext.ConsumosServicio.AsNoTracking().SingleAsync(c => c.Servicio == "IA");
            Assert.Equal(31, ia.TokensEntrada);
            Assert.Equal(17, ia.TokensSalida);
            Assert.Equal(0.03m, ia.CostoEstimadoUsd);

            // Audio sin media id.
            var sinMedia = await CrearWhatsAppService(client: new FakeWhatsAppCloudClient()).ProcesarWebhookAsync(PayloadAudio("a2", Telefono, ""));
            Assert.Equal(1, sinMedia.Data.Omitidos);
            // Descarga fallida.
            var clienteFalla = new FakeWhatsAppCloudClient
            {
                DescargaResultado = OperationResult<WhatsAppMediaDescarga>.Failure("x", "WHATSAPP_HTTP_ERROR")
            };
            Assert.Equal(1, (await CrearWhatsAppService(client: clienteFalla).ProcesarWebhookAsync(PayloadAudio("a3", Telefono, "m"))).Data.Omitidos);
            // Transcripción fallida.
            var transFalla = new FakeTranscripcion { Resultado = OperationResult<ResultadoTranscripcion>.Failure("x", "IA_ERROR") };
            Assert.Equal(1, (await CrearWhatsAppService(client: new FakeWhatsAppCloudClient(), transcripcion: transFalla)
                .ProcesarWebhookAsync(PayloadAudio("a4", Telefono, "m"))).Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var errores = await DbContext.CapturasEntrantes.AsNoTracking().Where(c => c.Estado == EstadoCaptura.Error).ToListAsync();
            Assert.Equal(3, errores.Count);
        }

        [Fact]
        public async Task Webhook_ImagenYMensajeVacio_Flujos()
        {
            await SembrarNucleoAsync();
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();

            var client = new FakeWhatsAppCloudClient();
            var extractor = new FakeExtractor();
            var service = CrearWhatsAppService(client: client, extractor: extractor);

            var conCaption = await service.ProcesarWebhookAsync(
                PayloadImagen("i1", Telefono, "media-img", "Pulvericé el lote 3 con glifosato 2 l/ha"));
            Assert.Equal(1, conCaption.Data.Procesados);
            Assert.Single(client.Descargas);
            Assert.NotNull(extractor.Pedidos[0].Imagen);
            Assert.Equal("image/jpeg", extractor.Pedidos[0].ImagenContentType);

            // Imagen sin caption: fallback por reglas pide aclaración (sin texto).
            var sinCaption = await CrearWhatsAppService(client: new FakeWhatsAppCloudClient())
                .ProcesarWebhookAsync(PayloadImagen("i2", Telefono, "media-img", null));
            Assert.Equal(1, sinCaption.Data.Omitidos);

            // Imagen sin media id y descarga fallida.
            Assert.Equal(1, (await CrearWhatsAppService(client: new FakeWhatsAppCloudClient())
                .ProcesarWebhookAsync(PayloadImagen("i3", Telefono, "", "texto"))).Data.Omitidos);
            var clienteFalla = new FakeWhatsAppCloudClient
            {
                DescargaResultado = OperationResult<WhatsAppMediaDescarga>.Failure("x", "MEDIA_TOO_LARGE")
            };
            Assert.Equal(1, (await CrearWhatsAppService(client: clienteFalla)
                .ProcesarWebhookAsync(PayloadImagen("i4", Telefono, "m", "texto"))).Data.Omitidos);

            // Texto vacío.
            Assert.Equal(1, (await CrearWhatsAppService(client: new FakeWhatsAppCloudClient())
                .ProcesarWebhookAsync(PayloadTexto("t0", Telefono, "   "))).Data.Omitidos);

            // Extractor con error.
            var extractorFalla = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.Failure("fallo", "IA_ERROR")
            };
            var rFalla = await CrearWhatsAppService(client: new FakeWhatsAppCloudClient(), extractor: extractorFalla)
                .ProcesarWebhookAsync(PayloadTexto("t1", Telefono, "Pulvericé el lote 3 con glifosato 2 l/ha"));
            Assert.Equal(1, rFalla.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var falla = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "t1");
            Assert.Equal(EstadoCaptura.Error, falla.Estado);
            Assert.Contains("No se pudo interpretar", falla.Error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Webhook_AclaracionesAcotadasYFallbackAlMaximoDeTurnos()
        {
            await SembrarNucleoAsync();
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();

            var client = new FakeWhatsAppCloudClient();
            var service = CrearWhatsAppService(client: client);

            var r1 = await service.ProcesarWebhookAsync(PayloadTexto("c1", Telefono, "pulvericé"));
            Assert.Equal(1, r1.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var c1 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "c1");
            Assert.Equal(EstadoCaptura.Error, c1.Estado);
            var d1 = CapturaBorradorJson.Deserializar(c1.BorradorJson);
            Assert.NotNull(d1);
            Assert.Equal(1, d1!.TurnosAclaracion);
            Assert.False(string.IsNullOrWhiteSpace(d1.PreguntaAclaracion));
            Assert.Contains("Necesito", client.Enviados.Last().Mensaje, StringComparison.OrdinalIgnoreCase);

            var r2 = await service.ProcesarWebhookAsync(PayloadTexto("c2", Telefono, "lote 3"));
            Assert.Equal(1, r2.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var c2 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "c2");
            var d2 = CapturaBorradorJson.Deserializar(c2.BorradorJson);
            Assert.Equal(2, d2!.TurnosAclaracion);
            Assert.Equal(EstadoCaptura.Cancelada, (await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == c1.Id)).Estado);

            var r3 = await service.ProcesarWebhookAsync(PayloadTexto("c3", Telefono, "con glifosato 2 l/ha"));
            Assert.Equal(1, r3.Data.Procesados);
            DbContext.ChangeTracker.Clear();
            var c3 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "c3");
            Assert.Equal(EstadoCaptura.PendienteConfirmacion, c3.Estado);
            var d3 = CapturaBorradorJson.Deserializar(c3.BorradorJson);
            Assert.Equal(3, d3!.TurnosAclaracion);
            Assert.Equal(1, d3.IdLote);
            Assert.Equal(1, d3.IdProductoAgroquimico);

            // Tercer turno todavía incompleto -> fallback al link web, sin más preguntas.
            await ClearDatabaseAsync();
            await SembrarNucleoAsync();
            await SembrarVinculoVerificadoAsync();
            DbContext.ChangeTracker.Clear();
            var serviceMax = CrearWhatsAppService(client: client);
            await serviceMax.ProcesarWebhookAsync(PayloadTexto("x1", Telefono, "pulvericé"));
            await serviceMax.ProcesarWebhookAsync(PayloadTexto("x2", Telefono, "lote 3"));
            var x3 = await serviceMax.ProcesarWebhookAsync(PayloadTexto("x3", Telefono, "sin producto"));
            Assert.Equal(1, x3.Data.Omitidos);
            DbContext.ChangeTracker.Clear();
            var cx3 = await DbContext.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.ProveedorMessageId == "x3");
            Assert.Contains("después de varios intentos", cx3.Error, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("(o cargalo", client.Enviados.Last().Mensaje, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Webhook_PayloadsInvalidosYEstructurasVacias()
        {
            await SembrarNucleoAsync();
            var service = CrearWhatsAppService();

            Assert.Equal("INVALID_PAYLOAD", (await service.ProcesarWebhookAsync("")).ErrorCode);
            Assert.Equal("INVALID_PAYLOAD", (await service.ProcesarWebhookAsync("   ")).ErrorCode);
            Assert.Equal("INVALID_PAYLOAD", (await service.ProcesarWebhookAsync("no-json")).ErrorCode);
            Assert.Equal("INVALID_PAYLOAD", (await service.ProcesarWebhookAsync("[]")).ErrorCode);
            Assert.Equal("INVALID_PAYLOAD", (await service.ProcesarWebhookAsync("{\"entry\":\"x\"}")).ErrorCode);

            var vacio = await service.ProcesarWebhookAsync("{}");
            Assert.True(vacio.Success);
            Assert.Equal(0, vacio.Data.MensajesRecibidos);

            var raro = await service.ProcesarWebhookAsync("""
                {"entry":[{"changes":[{"value":{"messages":[
                  {"id":"ok","from":"5491155551234","type":"unsupported"},
                  {"from":"5491155551234","type":"text","text":{"body":"x"}},
                  {"id":"sinfrom","type":"text"},
                  {"id":"sintipo","from":"5491155551234"},
                  "no-objeto"
                ]}},{"value":"x"},{"value":{"messages":"x"}},{"otro":1}]}]}
                """);
            Assert.True(raro.Success);
            Assert.Equal(0, raro.Data.MensajesRecibidos);
        }

        [Fact]
        public async Task ReintentarExtraccion_ExitosoYEstadosInvalidos()
        {
            await SembrarNucleoAsync();
            await AgregarCapturaAsync(1, 1, 1, "r1", EstadoCaptura.Error, texto: "Pulvericé el lote 3 con glifosato 2 l/ha", error: "IA caída");
            await AgregarCapturaAsync(2, 1, 1, "r2", EstadoCaptura.Confirmada);
            await AgregarCapturaAsync(3, 1, 1, "r3", EstadoCaptura.Cancelada);
            await AgregarCapturaAsync(4, 1, 1, "r4", EstadoCaptura.Expirada);
            await AgregarCapturaAsync(5, 1, 1, "r5", EstadoCaptura.PendienteConfirmacion, borrador: BorradorPulverizacion());
            await AgregarCapturaAsync(6, 1, 1, "r6", EstadoCaptura.Error, texto: null);
            await AgregarCapturaAsync(7, 1, 1, "r7", EstadoCaptura.Error, texto: "hola");
            await AgregarCapturaAsync(8, 1, 1, "r8", EstadoCaptura.Error, texto: "Pulvericé el lote 3 con glifosato 2 l/ha", tipo: TipoMensajeCaptura.Audio);
            await AgregarCapturaAsync(9, 1, 1, "r9", EstadoCaptura.Error, texto: "Pulvericé el lote 3 con glifosato 2 l/ha");
            DbContext.ChangeTracker.Clear();
            // Captura de audio: el texto fuente es la transcripción.
            var cap8 = await DbContext.CapturasEntrantes.SingleAsync(c => c.Id == 8);
            cap8.Transcripcion = "Pulvericé el lote 3 con glifosato 2 l/ha";
            cap8.Texto = null;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();

            var extractor = new FakeExtractor();
            var service = CrearWhatsAppService(extractor: extractor);

            var ok = await service.ReintentarExtraccionAsync(1);
            Assert.True(ok.Success, ok.ErrorMessage);
            Assert.Equal("PendienteConfirmacion", ok.Data!.Estado);
            Assert.NotNull(ok.Data.Borrador);
            Assert.Equal(1, ok.Data.Borrador!.IdLote);
            Assert.True(ok.Data.FechaExpira > TimeHelper.GetArgentinaTime());
            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.ConsumosServicio.CountAsync(c => c.Servicio == "IA"));

            var audio = await service.ReintentarExtraccionAsync(8);
            Assert.True(audio.Success, audio.ErrorMessage);
            Assert.NotNull(extractor.Pedidos.Last().Texto);
            Assert.Contains("glifosato", extractor.Pedidos.Last().Texto!, StringComparison.OrdinalIgnoreCase);

            Assert.Equal("NOT_FOUND", (await service.ReintentarExtraccionAsync(999)).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.ReintentarExtraccionAsync(2)).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.ReintentarExtraccionAsync(3)).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.ReintentarExtraccionAsync(4)).ErrorCode);
            Assert.Equal("INVALID_STATE", (await service.ReintentarExtraccionAsync(5)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ReintentarExtraccionAsync(6)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ReintentarExtraccionAsync(7)).ErrorCode);

            var sinLicencia = new FakeUserContext { IdLicencia = null };
            Assert.Equal("NO_LICENSE", (await CrearWhatsAppService(userContext: sinLicencia).ReintentarExtraccionAsync(1)).ErrorCode);

            var extractorFalla = new FakeExtractor
            {
                Handler = _ => OperationResult<ResultadoExtraccionIA>.Failure("x", "IA_ERROR")
            };
            Assert.Equal("EXTRACTION_ERROR",
                (await CrearWhatsAppService(extractor: extractorFalla).ReintentarExtraccionAsync(9)).ErrorCode);
        }

        [Fact]
        public async Task ReintentarExtraccion_SinCampaniaFalla()
        {
            await SembrarNucleoAsync(campaniaEnCurso: false);
            await AgregarCapturaAsync(1, 1, 1, "r-sc", EstadoCaptura.Error, texto: "Pulvericé el lote 3 con glifosato 2 l/ha");
            DbContext.ChangeTracker.Clear();
            var result = await CrearWhatsAppService().ReintentarExtraccionAsync(1);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
        }

        // ============================================================
        // WhatsAppWebhookController
        // ============================================================

        private static byte[] FirmarBody(string body, string secret)
            => HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body));

        private WhatsAppWebhookController CrearWebhook(
            Mock<IWhatsAppService>? service = null,
            string? secret = "secret-test",
            bool habilitado = true,
            int maxMensajes = 60,
            string? verifyToken = "verify-test",
            string body = "{}",
            string? signature = null,
            string? ip = "10.0.0.1",
            IMemoryCache? cache = null)
        {
            var settings = new Dictionary<string, string?>
            {
                ["WhatsApp:Habilitado"] = habilitado ? "true" : "false",
                ["WhatsApp:AppSecret"] = secret,
                ["WhatsApp:VerifyToken"] = verifyToken,
                ["WhatsApp:MaxMensajesPorMinuto"] = maxMensajes.ToString()
            };
            var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var controller = new WhatsAppWebhookController(
                Mock.Of<ILogger<WhatsAppWebhookController>>(),
                (service ?? new Mock<IWhatsAppService>()).Object,
                config,
                cache ?? new MemoryCache(new MemoryCacheOptions()));

            var http = new DefaultHttpContext();
            http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
            http.Request.Headers["X-Hub-Signature-256"] = signature
                ?? ("sha256=" + Convert.ToHexString(FirmarBody(body, secret ?? "x")).ToLowerInvariant());
            if (ip != null)
                http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(ip);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = http,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(WhatsAppWebhookController),
                    ActionName = nameof(WhatsAppWebhookController.Recibir)
                }
            };
            return controller;
        }

        private static int StatusDe(IActionResult result)
            => result switch
            {
                ObjectResult o => o.StatusCode ?? 0,
                StatusCodeResult s => s.StatusCode,
                _ => 0
            };

        [Fact]
        public void WebhookController_TieneAtributosDeSeguridadYRuta()
        {
            var tipo = typeof(WhatsAppWebhookController);
            Assert.NotNull(tipo.GetCustomAttribute<ApiControllerAttribute>());
            Assert.NotNull(tipo.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Equal("api/whatsapp/webhook", tipo.GetCustomAttribute<RouteAttribute>()!.Template);
            var post = tipo.GetMethod(nameof(WhatsAppWebhookController.Recibir));
            Assert.NotNull(post!.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(post.GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>());
            var get = tipo.GetMethod(nameof(WhatsAppWebhookController.Verificar));
            Assert.NotNull(get!.GetCustomAttribute<HttpGetAttribute>());
        }

        [Fact]
        public void WebhookController_GetChallenge_ValidaTokenYDevuelveChallenge()
        {
            var controller = CrearWebhook();

            var ok = controller.Verificar("subscribe", "verify-test", "reto-123");
            var content = Assert.IsType<ContentResult>(ok);
            Assert.Equal("reto-123", content.Content);
            Assert.Equal("text/plain", content.ContentType);

            Assert.Equal(403, StatusDe(controller.Verificar("subscribe", "otro", "reto-123")));
            Assert.Equal(403, StatusDe(controller.Verificar("unsubscribe", "verify-test", "reto-123")));
            Assert.IsType<BadRequestObjectResult>(controller.Verificar("subscribe", "verify-test", " "));

            var sinTokenConfig = CrearWebhook(verifyToken: "");
            Assert.Equal(403, StatusDe(sinTokenConfig.Verificar("subscribe", "verify-test", "reto")));
        }

        [Fact]
        public async Task WebhookController_Post_ValidacionesDeConfiguracionFirmaYRateLimit()
        {
            var body = "{\"entry\":[]}";
            var service = new Mock<IWhatsAppService>();
            var resultadoEsperado = new ResultadoWebhookDto();
            service.Setup(s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.SuccessResult(resultadoEsperado));

            var deshabilitado = CrearWebhook(service, habilitado: false, body: body);
            Assert.Equal(503, StatusDe(await deshabilitado.Recibir(CancellationToken.None)));

            var sinSecret = CrearWebhook(service, secret: "", body: body);
            Assert.Equal(500, StatusDe(await sinSecret.Recibir(CancellationToken.None)));

            var vacio = CrearWebhook(service, body: "");
            Assert.IsType<BadRequestObjectResult>(await vacio.Recibir(CancellationToken.None));

            var firmaMala = CrearWebhook(service, body: body, signature: "sha256=deadbeef");
            Assert.Equal(403, StatusDe(await firmaMala.Recibir(CancellationToken.None)));

            var sinFirma = CrearWebhook(service, body: body);
            sinFirma.Request.Headers.Remove("X-Hub-Signature-256");
            Assert.Equal(403, StatusDe(await sinFirma.Recibir(CancellationToken.None)));

            service.Verify(s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

            // Rate limit por IP con el mismo cache.
            var cache = new MemoryCache(new MemoryCacheOptions());
            var limitado = CrearWebhook(service, body: body, maxMensajes: 1, cache: cache);
            var ok = Assert.IsType<OkObjectResult>(await limitado.Recibir(CancellationToken.None));
            var response = Assert.IsType<GenericResponse<ResultadoWebhookDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Same(resultadoEsperado, response.Object);
            Assert.Equal("Webhook recibido y encolado para procesamiento.", response.Message);
            var limitada = await limitado.Recibir(CancellationToken.None);
            Assert.Equal(429, StatusDe(limitada));
            var limitadaBody = Assert.IsType<GenericResponse<object>>(Assert.IsType<ObjectResult>(limitada).Value);
            Assert.False(limitadaBody.Success);
            Assert.Equal("Demasiadas solicitudes.", limitadaBody.Message);
            service.Verify(
                s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task WebhookController_Post_PayloadGrandeYRespuestasDelServicio()
        {
            var servicio = new Mock<IWhatsAppService>();
            servicio.Setup(s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.SuccessResult(new ResultadoWebhookDto
                {
                    MensajesRecibidos = 1,
                    Duplicados = 1
                }));

            var ok = await CrearWebhook(servicio, body: "{\"a\":1}").Recibir(CancellationToken.None);
            var okResult = Assert.IsType<OkObjectResult>(ok);
            var okBody = Assert.IsType<GenericResponse<ResultadoWebhookDto>>(okResult.Value);
            Assert.True(okBody.Success);
            Assert.Contains("duplicados", okBody.Message, StringComparison.OrdinalIgnoreCase);

            servicio.Setup(s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.Failure("payload malo", "INVALID_PAYLOAD"));
            Assert.IsType<BadRequestObjectResult>(await CrearWebhook(servicio, body: "x").Recibir(CancellationToken.None));

            servicio.Setup(s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.Failure("interno", "DATABASE_ERROR"));
            Assert.Equal(500, StatusDe(await CrearWebhook(servicio, body: "x").Recibir(CancellationToken.None)));

            servicio.Setup(s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, StatusDe(await CrearWebhook(servicio, body: "x").Recibir(CancellationToken.None)));

            servicio.Setup(s => s.EncolarWebhookAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new OperationCanceledException());
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                CrearWebhook(servicio, body: "x").Recibir(cts.Token));

            var grande = new string('a', 1_048_576 + 1);
            var controllerGrande = CrearWebhook(servicio, body: grande);
            Assert.IsType<BadRequestObjectResult>(await controllerGrande.Recibir(CancellationToken.None));
        }

        // ============================================================
        // WhatsAppController y CapturaController
        // ============================================================

        private static void ConfigurarController(Controller controller, Roles? rol, bool autenticado = true, string? licencia = "1")
        {
            var http = new DefaultHttpContext();
            if (autenticado)
            {
                var claims = new List<System.Security.Claims.Claim>
                {
                    new(System.Security.Claims.ClaimTypes.NameIdentifier, "1"),
                    new(System.Security.Claims.ClaimTypes.Name, "tester")
                };
                if (rol.HasValue)
                    claims.Add(new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, ((int)rol.Value).ToString()));
                if (licencia != null)
                    claims.Add(new System.Security.Claims.Claim("Licencia", licencia));
                http.User = new System.Security.Claims.ClaimsPrincipal(
                    new System.Security.Claims.ClaimsIdentity(claims, "AgroFormAuth"));
            }
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = http,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = controller.GetType().Name,
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public void WhatsAppController_AtributosMetodosYAutorizacion()
        {
            var tipo = typeof(WhatsAppController);
            Assert.NotNull(tipo.GetCustomAttribute<AuthorizeAttribute>());
            Assert.Equal("AgroFormAuth", tipo.GetCustomAttribute<AuthorizeAttribute>()!.AuthenticationSchemes);
            Assert.Equal("[controller]/[action]", tipo.GetCustomAttribute<RouteAttribute>()!.Template);
            foreach (var nombre in new[] { "GenerarCodigo", "Vincular", "Verificar", "Desvincular" })
            {
                var metodo = tipo.GetMethod(nombre);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }

            var service = new Mock<IWhatsAppService>();
            var controller = new WhatsAppController(Mock.Of<ILogger<WhatsAppController>>(), service.Object);
            ConfigurarController(controller, Roles.Administrador);
            Assert.IsType<ViewResult>(controller.Index());
            ConfigurarController(controller, Roles.Operador);
            Assert.IsType<ViewResult>(controller.Index());
            ConfigurarController(controller, Roles.SuperAdmin);
            Assert.IsType<ViewResult>(controller.Index());
            ConfigurarController(controller, null);
            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public async Task WhatsAppController_AccionesJson()
        {
            var service = new Mock<IWhatsAppService>();
            service.Setup(s => s.ObtenerEstadoAsync())
                .ReturnsAsync(OperationResult<WhatsAppEstadoDto>.SuccessResult(new WhatsAppEstadoDto { Estado = "Verificado" }));
            service.Setup(s => s.GenerarCodigoAsync("5491155551234"))
                .ReturnsAsync(OperationResult<GenerarCodigoResultadoDto>.SuccessResult(new GenerarCodigoResultadoDto
                {
                    IdVinculo = 1,
                    TelefonoNormalizado = "5491155551234",
                    Expira = TimeHelper.GetArgentinaTime().AddMinutes(10)
                }));
            service.Setup(s => s.VerificarCodigoAsync("5491155551234", "ABC"))
                .ReturnsAsync(OperationResult<VerificarCodigoResultadoDto>.SuccessResult(new VerificarCodigoResultadoDto
                {
                    IdVinculo = 1,
                    TelefonoNormalizado = "5491155551234",
                    Estado = "Verificado"
                }));
            service.Setup(s => s.DesvincularAsync(null, "5491155551234"))
                .ReturnsAsync(OperationResult.SuccessResult());

            var controller = new WhatsAppController(Mock.Of<ILogger<WhatsAppController>>(), service.Object);
            ConfigurarController(controller, Roles.Operador);

            var estado = Assert.IsType<OkObjectResult>(await controller.Estado());
            Assert.IsType<GenericResponse<WhatsAppEstadoDto>>(estado.Value);

            var gen = Assert.IsType<OkObjectResult>(await controller.GenerarCodigo(new GenerarCodigoRequest { Telefono = "5491155551234" }));
            Assert.IsType<GenericResponse<GenerarCodigoResultadoDto>>(gen.Value);

            var vincular = Assert.IsType<OkObjectResult>(await controller.Vincular(new GenerarCodigoRequest { Telefono = "5491155551234" }));
            Assert.IsType<GenericResponse<GenerarCodigoResultadoDto>>(vincular.Value);

            var verificar = Assert.IsType<OkObjectResult>(await controller.Verificar(new VerificarCodigoRequest { Telefono = "5491155551234", Codigo = "ABC" }));
            Assert.IsType<GenericResponse<VerificarCodigoResultadoDto>>(verificar.Value);

            var desv = Assert.IsType<OkObjectResult>(await controller.Desvincular(new DesvincularRequest { Telefono = "5491155551234" }));
            Assert.IsType<GenericResponse<bool>>(desv.Value);

            // Errores de negocio y not found.
            service.Setup(s => s.ObtenerEstadoAsync())
                .ReturnsAsync(OperationResult<WhatsAppEstadoDto>.Failure("no", "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.Estado());

            service.Setup(s => s.VerificarCodigoAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(OperationResult<VerificarCodigoResultadoDto>.Failure("no existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.Verificar(null));

            service.Setup(s => s.DesvincularAsync(It.IsAny<int?>(), It.IsAny<string?>()))
                .ReturnsAsync(OperationResult.Failure("no existe", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.Desvincular(new DesvincularRequest { Id = 99 }));

            // Excepciones y autorización.
            service.Setup(s => s.ObtenerEstadoAsync()).ThrowsAsync(new InvalidOperationException("detalle interno"));
            var error = await controller.Estado();
            var obj = Assert.IsType<ObjectResult>(error);
            Assert.Equal(500, obj.StatusCode);
            Assert.DoesNotContain("detalle interno", Assert.IsType<GenericResponse<object>>(obj.Value).Message);

            var sinAuth = new WhatsAppController(Mock.Of<ILogger<WhatsAppController>>(), service.Object);
            ConfigurarController(sinAuth, Roles.Operador, autenticado: false);
            var redirect = await sinAuth.Estado();
            Assert.IsType<RedirectToActionResult>(redirect);
        }

        [Fact]
        public void CapturaController_AtributosMetodosYAutorizacion()
        {
            var tipo = typeof(CapturaController);
            Assert.NotNull(tipo.GetCustomAttribute<AuthorizeAttribute>());
            Assert.Equal("AgroFormAuth", tipo.GetCustomAttribute<AuthorizeAttribute>()!.AuthenticationSchemes);
            Assert.Equal("[controller]/[action]", tipo.GetCustomAttribute<RouteAttribute>()!.Template);

            foreach (var nombre in new[] { "Confirmar", "Cancelar", "Reintentar", "Editar" })
            {
                var metodo = tipo.GetMethod(nombre);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }

            var controller = new CapturaController(
                Mock.Of<ILogger<CapturaController>>(),
                Mock.Of<ICapturaService>(),
                Mock.Of<IWhatsAppService>());
            ConfigurarController(controller, Roles.Administrador);
            Assert.IsType<ViewResult>(controller.Index());
            ConfigurarController(controller, Roles.Operador);
            Assert.IsType<ViewResult>(controller.Index());
            ConfigurarController(controller, null);
            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public async Task CapturaController_AccionesJsonYMapeoDeErrores()
        {
            var service = new Mock<ICapturaService>();
            var whatsApp = new Mock<IWhatsAppService>();
            var dto = new CapturaEntranteDto { Id = 1, Estado = "PendienteConfirmacion" };

            service.Setup(s => s.ListarAsync(It.IsAny<EstadoCaptura?>(), It.IsAny<TipoMensajeCaptura?>()))
                .ReturnsAsync(OperationResult<List<CapturaEntranteDto>>.SuccessResult(new List<CapturaEntranteDto> { dto }));
            service.Setup(s => s.ObtenerDetalleAsync(1))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.SuccessResult(dto));
            service.Setup(s => s.ConfirmarAsync(1)).ReturnsAsync(OperationResult<int>.SuccessResult(5));
            service.Setup(s => s.EditarAsync(1, It.IsAny<BorradorCapturaDto>()))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.SuccessResult(dto));
            service.Setup(s => s.CancelarAsync(1)).ReturnsAsync(OperationResult.SuccessResult());
            whatsApp.Setup(s => s.ReintentarExtraccionAsync(1))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.SuccessResult(dto));

            var controller = new CapturaController(
                Mock.Of<ILogger<CapturaController>>(), service.Object, whatsApp.Object);
            ConfigurarController(controller, Roles.Operador);

            var listar = Assert.IsType<OkObjectResult>(await controller.Listar(1, 2));
            var listBody = Assert.IsType<GenericResponse<CapturaEntranteDto>>(listar.Value);
            Assert.Single(listBody.ListObject!);
            service.Verify(s => s.ListarAsync(EstadoCaptura.PendienteConfirmacion, TipoMensajeCaptura.Audio), Times.Once);

            // Filtros fuera de rango se ignoran.
            Assert.IsType<OkObjectResult>(await controller.Listar(99, 99));
            service.Verify(s => s.ListarAsync(null, null), Times.Once);

            Assert.IsType<OkObjectResult>(await controller.Obtener(1));
            var confirmar = Assert.IsType<OkObjectResult>(await controller.Confirmar(1));
            Assert.Equal(5, Assert.IsType<GenericResponse<int>>(confirmar.Value).Object);
            Assert.IsType<OkObjectResult>(await controller.Editar(1, new BorradorCapturaDto()));
            Assert.IsType<OkObjectResult>(await controller.Cancelar(1));
            Assert.IsType<OkObjectResult>(await controller.Reintentar(1));

            // Errores mapeados.
            service.Setup(s => s.ListarAsync(It.IsAny<EstadoCaptura?>(), It.IsAny<TipoMensajeCaptura?>()))
                .ReturnsAsync(OperationResult<List<CapturaEntranteDto>>.Failure("error db", "DATABASE_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.Listar());

            service.Setup(s => s.ObtenerDetalleAsync(99))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.Failure("no", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.Obtener(99));

            service.Setup(s => s.ObtenerDetalleAsync(98))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.Failure("mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.Obtener(98));

            service.Setup(s => s.ConfirmarAsync(2))
                .ReturnsAsync(OperationResult<int>.Failure("no", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.Confirmar(2));

            service.Setup(s => s.ConfirmarAsync(3))
                .ReturnsAsync(OperationResult<int>.Failure("expirado", "EXPIRED"));
            Assert.IsType<BadRequestObjectResult>(await controller.Confirmar(3));

            service.Setup(s => s.ConfirmarAsync(4))
                .ReturnsAsync(OperationResult<int>.Failure("db", "DATABASE_ERROR"));
            var errorDb = Assert.IsType<ObjectResult>(await controller.Confirmar(4));
            Assert.Equal(500, errorDb.StatusCode);

            service.Setup(s => s.CancelarAsync(2))
                .ReturnsAsync(OperationResult.Failure("no", "INVALID_STATE"));
            Assert.IsType<BadRequestObjectResult>(await controller.Cancelar(2));

            whatsApp.Setup(s => s.ReintentarExtraccionAsync(2))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.Failure("no", "NOT_FOUND"));
            Assert.IsType<NotFoundObjectResult>(await controller.Reintentar(2));

            whatsApp.Setup(s => s.ReintentarExtraccionAsync(3))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.Failure("extraccion", "EXTRACTION_ERROR"));
            var errorExt = Assert.IsType<ObjectResult>(await controller.Reintentar(3));
            Assert.Equal(500, errorExt.StatusCode);

            whatsApp.Setup(s => s.ReintentarExtraccionAsync(4))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.Failure("mal", "VALIDATION_ERROR"));
            Assert.IsType<BadRequestObjectResult>(await controller.Reintentar(4));

            // Excepciones inesperadas -> 500.
            service.Setup(s => s.ConfirmarAsync(5)).ThrowsAsync(new InvalidOperationException("boom"));
            var ex = Assert.IsType<ObjectResult>(await controller.Confirmar(5));
            Assert.Equal(500, ex.StatusCode);
            Assert.DoesNotContain("boom", Assert.IsType<GenericResponse<object>>(ex.Value).Message);

            service.Setup(s => s.ObtenerDetalleAsync(5)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Obtener(5)).StatusCode);
            service.Setup(s => s.CancelarAsync(5)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Cancelar(5)).StatusCode);
            service.Setup(s => s.EditarAsync(5, It.IsAny<BorradorCapturaDto>())).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Editar(5, new BorradorCapturaDto())).StatusCode);
            whatsApp.Setup(s => s.ReintentarExtraccionAsync(5)).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Reintentar(5)).StatusCode);
            service.Setup(s => s.ListarAsync(It.IsAny<EstadoCaptura?>(), It.IsAny<TipoMensajeCaptura?>())).ThrowsAsync(new InvalidOperationException("boom"));
            Assert.Equal(500, Assert.IsType<ObjectResult>(await controller.Listar()).StatusCode);

            // Sin autenticación -> redirect al login en acciones con catch.
            var sinAuth = new CapturaController(Mock.Of<ILogger<CapturaController>>(), service.Object, whatsApp.Object);
            ConfigurarController(sinAuth, Roles.Operador, autenticado: false);
            service.Setup(s => s.ObtenerDetalleAsync(1))
                .ReturnsAsync(OperationResult<CapturaEntranteDto>.SuccessResult(dto));
            Assert.IsType<RedirectToActionResult>(await sinAuth.Obtener(1));
        }
    }
}
