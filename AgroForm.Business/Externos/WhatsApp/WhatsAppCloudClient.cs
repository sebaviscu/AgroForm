using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Externos.WhatsApp
{
    /// <summary>
    /// Cliente HTTP tipado de WhatsApp Business Cloud API. Se registra como
    /// typed HttpClient en Program.cs. Nunca loguea tokens, URLs firmadas ni
    /// teléfonos completos.
    /// </summary>
    public class WhatsAppCloudClient : IWhatsAppCloudClient
    {
        private readonly HttpClient _http;
        private readonly WhatsAppSettings _settings;
        private readonly ILogger<WhatsAppCloudClient> _logger;

        public WhatsAppCloudClient(
            HttpClient http,
            IConfiguration configuration,
            ILogger<WhatsAppCloudClient> logger)
        {
            _http = http;
            _logger = logger;
            _settings = WhatsAppSettings.From(configuration);
            if (_settings.TimeoutSeconds > 0)
                _http.Timeout = TimeSpan.FromSeconds(_settings.TimeoutSeconds);
        }

        public async Task<OperationResult<WhatsAppMediaDescarga>> DescargarMediaAsync(
            string mediaId,
            bool esAudio,
            CancellationToken cancellationToken = default)
        {
            if (!_settings.Configurado)
                return OperationResult<WhatsAppMediaDescarga>.Failure(
                    "WhatsApp no está configurado.", "WHATSAPP_NOT_CONFIGURED");

            if (string.IsNullOrWhiteSpace(mediaId))
                return OperationResult<WhatsAppMediaDescarga>.Failure(
                    "El identificador del archivo es inválido.", "VALIDATION_ERROR");

            var limite = esAudio ? _settings.MaxAudioBytes : _settings.MaxImagenBytes;

            try
            {
                using var metadataRequest = CrearRequest(HttpMethod.Get, mediaId);
                using var metadataResponse = await _http.SendAsync(metadataRequest, cancellationToken);
                if (!metadataResponse.IsSuccessStatusCode)
                {
                    _logger.LogWarning("WhatsApp devolvió HTTP {Status} al consultar media.", (int)metadataResponse.StatusCode);
                    return OperationResult<WhatsAppMediaDescarga>.Failure(
                        "No se pudo obtener la información del archivo.", "WHATSAPP_HTTP_ERROR");
                }

                var metadataJson = await metadataResponse.Content.ReadAsStringAsync(cancellationToken);
                using var metadataDoc = JsonDocument.Parse(metadataJson);
                var root = metadataDoc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return OperationResult<WhatsAppMediaDescarga>.Failure(
                        "WhatsApp devolvió una respuesta inválida.", "WHATSAPP_MEDIA_ERROR");

                var url = LeerTexto(root, "url");
                var mime = LeerTexto(root, "mime_type");
                var fileSize = LeerLong(root, "file_size");

                if (string.IsNullOrWhiteSpace(url))
                    return OperationResult<WhatsAppMediaDescarga>.Failure(
                        "WhatsApp no devolvió la URL del archivo.", "WHATSAPP_MEDIA_ERROR");

                if (!EsMimeEsperado(mime, esAudio))
                    return OperationResult<WhatsAppMediaDescarga>.Failure(
                        "El tipo de archivo no es válido.", "INVALID_MEDIA_TYPE");

                if (fileSize.HasValue && fileSize.Value > limite)
                    return OperationResult<WhatsAppMediaDescarga>.Failure(
                        "El archivo supera el tamaño máximo permitido.", "MEDIA_TOO_LARGE");

                using var descargaRequest = new HttpRequestMessage(HttpMethod.Get, url);
                descargaRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.AccessToken);
                using var descargaResponse = await _http.SendAsync(
                    descargaRequest,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);

                if (!descargaResponse.IsSuccessStatusCode)
                {
                    _logger.LogWarning("WhatsApp devolvió HTTP {Status} al descargar media.", (int)descargaResponse.StatusCode);
                    return OperationResult<WhatsAppMediaDescarga>.Failure(
                        "No se pudo descargar el archivo.", "WHATSAPP_HTTP_ERROR");
                }

                await using var stream = await descargaResponse.Content.ReadAsStreamAsync(cancellationToken);
                using var memoria = new MemoryStream();
                var buffer = new byte[81920];
                long total = 0;
                int leidos;
                while ((leidos = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
                {
                    total += leidos;
                    if (total > limite)
                        return OperationResult<WhatsAppMediaDescarga>.Failure(
                            "El archivo supera el tamaño máximo permitido.", "MEDIA_TOO_LARGE");
                    memoria.Write(buffer, 0, leidos);
                }

                if (total == 0)
                    return OperationResult<WhatsAppMediaDescarga>.Failure(
                        "El archivo descargado está vacío.", "MEDIA_EMPTY");

                var contentType = !string.IsNullOrWhiteSpace(mime)
                    ? mime!
                    : descargaResponse.Content.Headers.ContentType?.MediaType
                      ?? (esAudio ? "audio/ogg" : "image/jpeg");

                return OperationResult<WhatsAppMediaDescarga>.SuccessResult(new WhatsAppMediaDescarga
                {
                    Contenido = memoria.ToArray(),
                    ContentType = contentType
                });
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Timeout al consultar WhatsApp.");
                return OperationResult<WhatsAppMediaDescarga>.Failure(
                    "WhatsApp no respondió a tiempo.", "TIMEOUT");
            }
            catch (HttpRequestException ex)
            {
                // No se loguea el mensaje de la excepción: puede contener la URL
                // firmada/temporal de descarga de media.
                _logger.LogWarning("Error de conexión con WhatsApp ({Tipo}).", ex.GetType().Name);
                return OperationResult<WhatsAppMediaDescarga>.Failure(
                    "No se pudo conectar con WhatsApp.", "HTTP_ERROR");
            }
            catch (JsonException)
            {
                _logger.LogWarning("WhatsApp devolvió JSON inválido al consultar media.");
                return OperationResult<WhatsAppMediaDescarga>.Failure(
                    "WhatsApp devolvió una respuesta inválida.", "WHATSAPP_MEDIA_ERROR");
            }
            catch (Exception ex)
            {
                _logger.LogError("Error inesperado al descargar media de WhatsApp ({Tipo}).", ex.GetType().Name);
                return OperationResult<WhatsAppMediaDescarga>.Failure(
                    "No se pudo descargar el archivo.", "WHATSAPP_ERROR");
            }
        }

        public async Task<OperationResult> EnviarTextoAsync(
            string telefonoNormalizado,
            string mensaje,
            CancellationToken cancellationToken = default)
        {
            if (!_settings.Configurado)
                return OperationResult.Failure("WhatsApp no está configurado.", "WHATSAPP_NOT_CONFIGURED");

            if (string.IsNullOrWhiteSpace(telefonoNormalizado))
                return OperationResult.Failure("El teléfono es inválido.", "VALIDATION_ERROR");

            if (string.IsNullOrWhiteSpace(mensaje))
                return OperationResult.Failure("El mensaje está vacío.", "VALIDATION_ERROR");

            var texto = mensaje.Length > 4000 ? mensaje[..4000] : mensaje;
            var payload = new
            {
                messaging_product = "whatsapp",
                to = telefonoNormalizado,
                type = "text",
                text = new { preview_url = false, body = texto }
            };

            try
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    WhatsAppSettings.CombinarUrl(_settings.BaseUrl, $"{_settings.PhoneNumberId}/messages"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.AccessToken);
                request.Content = new StringContent(
                    JsonSerializer.Serialize(payload),
                    Encoding.UTF8,
                    "application/json");

                using var response = await _http.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("WhatsApp devolvió HTTP {Status} al enviar mensaje.", (int)response.StatusCode);
                    return OperationResult.Failure(
                        $"WhatsApp respondió {(int)response.StatusCode}.", "WHATSAPP_HTTP_ERROR");
                }

                return OperationResult.SuccessResult();
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Timeout al enviar mensaje por WhatsApp.");
                return OperationResult.Failure("WhatsApp no respondió a tiempo.", "TIMEOUT");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Error de conexión al enviar mensaje por WhatsApp.");
                return OperationResult.Failure("No se pudo conectar con WhatsApp.", "HTTP_ERROR");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado al enviar mensaje por WhatsApp.");
                return OperationResult.Failure("No se pudo enviar el mensaje.", "WHATSAPP_ERROR");
            }
        }

        private HttpRequestMessage CrearRequest(HttpMethod metodo, string path)
        {
            var request = new HttpRequestMessage(
                metodo,
                WhatsAppSettings.CombinarUrl(_settings.BaseUrl, path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.AccessToken);
            return request;
        }

        private static bool EsMimeEsperado(string? mime, bool esAudio)
        {
            if (string.IsNullOrWhiteSpace(mime))
                return true;

            var prefijo = esAudio ? "audio/" : "image/";
            return mime.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase);
        }

        private static string? LeerTexto(JsonElement root, string propiedad)
        {
            if (!root.TryGetProperty(propiedad, out var value) || value.ValueKind != JsonValueKind.String)
                return null;
            return value.GetString();
        }

        private static long? LeerLong(JsonElement root, string propiedad)
        {
            if (!root.TryGetProperty(propiedad, out var value))
                return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var numero))
                return numero;
            if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out var texto))
                return texto;
            return null;
        }
    }
}
