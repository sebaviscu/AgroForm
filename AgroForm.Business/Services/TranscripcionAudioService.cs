using System.Net.Http.Headers;
using System.Text.Json;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Transcripción de audio contra un proveedor compatible con OpenAI
    /// (/audio/transcriptions). Sin credenciales o ante error devuelve un
    /// error controlado para que el flujo ofrezca fallback manual.
    /// </summary>
    public class TranscripcionAudioService : ITranscripcionAudioService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IASettings _settings;
        private readonly ILogger<TranscripcionAudioService> _logger;
        private readonly IConfiguration _configuration;
        private readonly IUnitOfWork? _unitOfWork;
        private readonly ITenantScopeAccessor? _tenantAccessor;
        private readonly IUserContext? _userContext;

        public TranscripcionAudioService(
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration,
            ILogger<TranscripcionAudioService> logger,
            IUnitOfWork? unitOfWork = null,
            ITenantScopeAccessor? tenantAccessor = null,
            IUserContext? userContext = null)
        {
            _httpClientFactory = httpClientFactory;
            _settings = IASettings.From(configuration);
            _logger = logger;
            _configuration = configuration;
            _unitOfWork = unitOfWork;
            _tenantAccessor = tenantAccessor;
            _userContext = userContext;
        }

        public async Task<OperationResult<ResultadoTranscripcion>> TranscribirAsync(
            byte[] audio,
            string contentType,
            CancellationToken cancellationToken = default)
        {
            if (audio == null || audio.Length == 0)
                return OperationResult<ResultadoTranscripcion>.Failure(
                    "El audio está vacío.", "VALIDATION_ERROR");

            if (string.IsNullOrWhiteSpace(contentType)
                || !contentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
                return OperationResult<ResultadoTranscripcion>.Failure(
                    "El formato de audio no es válido.", "VALIDATION_ERROR");

            if (!_settings.TranscripcionConfigurada)
                return OperationResult<ResultadoTranscripcion>.Failure(
                    "El servicio de transcripción no está configurado.", "IA_NOT_CONFIGURED");

            if (_unitOfWork != null)
            {
                var periodo = ConsumoServicioService.ObtenerPeriodo(TimeHelper.GetArgentinaTime());
                var presupuesto = await PresupuestoIAHelper.ValidarDisponibleAsync(
                    _unitOfWork,
                    _configuration,
                    _tenantAccessor,
                    periodo,
                    _userContext?.IdLicencia ?? _tenantAccessor?.Current?.IdLicencia,
                    cancellationToken);
                if (!presupuesto.Success)
                    return OperationResult<ResultadoTranscripcion>.Failure(
                        presupuesto.ErrorMessage, presupuesto.ErrorCode);
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(_settings.TimeoutSeconds));

                using var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    IASettings.CombinarUrl(_settings.BaseUrl, "audio/transcriptions"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);

                using var form = new MultipartFormDataContent();
                var fileContent = new ByteArrayContent(audio);
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
                var extension = contentType.Contains("wav", StringComparison.OrdinalIgnoreCase)
                    ? ".wav"
                    : contentType.Contains("mpeg", StringComparison.OrdinalIgnoreCase)
                      || contentType.Contains("mp3", StringComparison.OrdinalIgnoreCase)
                        ? ".mp3"
                        : ".ogg";
                form.Add(fileContent, "file", "audio" + extension);
                form.Add(new StringContent(_settings.TranscripcionModelo), "model");
                form.Add(new StringContent("json"), "response_format");
                request.Content = form;

                var client = _httpClientFactory.CreateClient("IA");
                using var response = await client.SendAsync(request, cts.Token);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Proveedor IA devolvió HTTP {Status} al transcribir.", (int)response.StatusCode);
                    return OperationResult<ResultadoTranscripcion>.Failure(
                        "No se pudo transcribir el audio.", "IA_ERROR");
                }

                var json = await response.Content.ReadAsStringAsync(cts.Token);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var uso = IACostosHelper.ParsearUso(root);
                var precioTranscripcion = _settings.Precios.ParaModelo(_settings.TranscripcionModelo);
                var costoEstimado = IACostosHelper.CalcularCosto(precioTranscripcion, uso);

                string? texto = null;
                if (root.ValueKind == JsonValueKind.Object
                    && root.TryGetProperty("text", out var textProp)
                    && textProp.ValueKind == JsonValueKind.String)
                {
                    texto = textProp.GetString();
                }

                if (string.IsNullOrWhiteSpace(texto))
                {
                    // El proveedor pudo facturar aunque no devolviera texto:
                    // exponer el uso en Data para que el llamador lo registre.
                    return new OperationResult<ResultadoTranscripcion>
                    {
                        Success = false,
                        ErrorMessage = "El servicio de transcripción no devolvió texto.",
                        ErrorCode = "IA_ERROR",
                        Data = new ResultadoTranscripcion
                        {
                            TokensEntrada = uso.TokensEntrada,
                            TokensSalida = uso.TokensSalida,
                            SegundosAudio = uso.SegundosAudio,
                            CostoEstimadoUsd = costoEstimado
                        }
                    };
                }

                return OperationResult<ResultadoTranscripcion>.SuccessResult(new ResultadoTranscripcion
                {
                    Texto = texto.Trim(),
                    TokensEntrada = uso.TokensEntrada,
                    TokensSalida = uso.TokensSalida,
                    SegundosAudio = uso.SegundosAudio,
                    CostoEstimadoUsd = costoEstimado
                });
            }
            catch (OperationCanceledException)
            {
                if (cancellationToken.IsCancellationRequested)
                    throw;

                _logger.LogWarning("Timeout al transcribir audio.");
                return OperationResult<ResultadoTranscripcion>.Failure(
                    "El servicio de transcripción no respondió a tiempo.", "TIMEOUT");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Error de conexión con el servicio de transcripción.");
                return OperationResult<ResultadoTranscripcion>.Failure(
                    "No se pudo conectar con el servicio de transcripción.", "IA_ERROR");
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "El servicio de transcripción devolvió JSON inválido.");
                return OperationResult<ResultadoTranscripcion>.Failure(
                    "El servicio de transcripción devolvió una respuesta inválida.", "IA_ERROR");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado al transcribir audio.");
                return OperationResult<ResultadoTranscripcion>.Failure(
                    "No se pudo transcribir el audio.", "IA_ERROR");
            }
        }
    }
}
