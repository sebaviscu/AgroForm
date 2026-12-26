using System.Globalization;
using System.Net;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Cliente compartido para la API de Open-Meteo.
    /// Se registra automáticamente por convención de nombres (IOpenMeteoService -> OpenMeteoService).
    /// En el MVP no requiere API key; el endpoint base es configurable vía OpenMeteo:BaseUrl.
    /// </summary>
    public class OpenMeteoService : IOpenMeteoService
    {
        private const string DefaultBaseUrl = "https://api.open-meteo.com";
        private const string DefaultTimezone = "America/Argentina/Buenos_Aires";
        private const int MaxDiasRango = 92;
        private const int MaxPastDays = 92;
        private const int MaxIntentos = 3;
        private const int RetryBaseDelayMs = 100;
        private const int MaxRetryAfterSegundos = 5;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<OpenMeteoService> _logger;
        private readonly string _baseUrl;
        private readonly string _timezone;

        public OpenMeteoService(
            IHttpClientFactory httpClientFactory,
            ILogger<OpenMeteoService> logger,
            IConfiguration? configuration = null)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;

            var configuredBaseUrl = configuration?["OpenMeteo:BaseUrl"];
            _baseUrl = (string.IsNullOrWhiteSpace(configuredBaseUrl) ? DefaultBaseUrl : configuredBaseUrl.Trim())
                .TrimEnd('/');

            var configuredTimezone = configuration?["OpenMeteo:Timezone"];
            _timezone = string.IsNullOrWhiteSpace(configuredTimezone) ? DefaultTimezone : configuredTimezone.Trim();
        }

        public async Task<OpenMeteoResponse?> ObtenerPronosticoAsync(
            double? latitud,
            double? longitud,
            CancellationToken cancellationToken = default)
        {
            if (latitud == null || longitud == null)
                return null;

            try
            {
                var url = $"{_baseUrl}/v1/forecast" +
                    $"?latitude={latitud.Value.ToString("0.0000", CultureInfo.InvariantCulture)}" +
                    $"&longitude={longitud.Value.ToString("0.0000", CultureInfo.InvariantCulture)}" +
                    $"&current=temperature_2m,relative_humidity_2m,apparent_temperature,precipitation,weather_code" +
                    $"&daily=temperature_2m_max,temperature_2m_min,temperature_2m_mean,precipitation_sum,precipitation_probability_max" +
                    $"&timezone=auto" +
                    $"&forecast_days=3";

                using var response = await GetWithRetryAsync(url, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Open-Meteo API returned {StatusCode} for lat={Lat}, lon={Lon}",
                        response.StatusCode, latitud, longitud);
                    return null;
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var data = JsonSerializer.Deserialize<OpenMeteoResponse>(content, JsonOptions);

                return data;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error al obtener datos de Open-Meteo para lat={Lat}, lon={Lon}",
                    latitud, longitud);
                return null;
            }
        }

        public async Task<OpenMeteoResponse?> ObtenerPronosticoAlertasAsync(
            double? latitud,
            double? longitud,
            CancellationToken cancellationToken = default)
        {
            if (latitud == null || longitud == null)
                return null;

            try
            {
                var url = $"{_baseUrl}/v1/forecast" +
                    $"?latitude={latitud.Value.ToString("0.0000", CultureInfo.InvariantCulture)}" +
                    $"&longitude={longitud.Value.ToString("0.0000", CultureInfo.InvariantCulture)}" +
                    $"&daily=temperature_2m_min,temperature_2m_max,precipitation_sum,precipitation_probability_max,wind_speed_10m_max" +
                    $"&hourly=temperature_2m,relative_humidity_2m,wind_speed_10m" +
                    $"&timezone=auto" +
                    $"&forecast_days=3";

                using var response = await GetWithRetryAsync(url, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Open-Meteo API returned {StatusCode} for lat={Lat}, lon={Lon}",
                        response.StatusCode, latitud, longitud);
                    return null;
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                return JsonSerializer.Deserialize<OpenMeteoResponse>(content, JsonOptions);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error al obtener pronóstico de alertas de Open-Meteo para lat={Lat}, lon={Lon}",
                    latitud, longitud);
                return null;
            }
        }

        public async Task<OperationResult<List<PrecipitacionDiariaDto>>> ObtenerPrecipitacionDiariaAsync(
            double latitud,
            double longitud,
            DateTime desde,
            DateTime hasta,
            CancellationToken cancellationToken = default)
        {
            if (!EsCoordenadaValida(latitud, longitud))
            {
                return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                    "Coordenadas inválidas: la latitud debe estar entre -90 y 90 y la longitud entre -180 y 180.",
                    "VALIDATION_ERROR");
            }

            var desdeDate = desde.Date;
            var hastaDate = hasta.Date;

            if (desdeDate > hastaDate)
            {
                return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                    "El rango de fechas es inválido: 'desde' no puede ser posterior a 'hasta'.",
                    "VALIDATION_ERROR");
            }

            // El rango es inclusivo: [desde, hasta] no puede superar los 92 días.
            if ((hastaDate - desdeDate).Days + 1 > MaxDiasRango)
            {
                return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                    $"El rango de fechas no puede superar los {MaxDiasRango} días.",
                    "VALIDATION_ERROR");
            }

            var hoy = TimeHelper.GetArgentinaTime().Date;
            var pastDays = Math.Max(0, (hoy - desdeDate).Days);
            if (pastDays > MaxPastDays)
            {
                return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                    $"La fecha 'desde' no puede ser anterior a {MaxPastDays} días atrás.",
                    "VALIDATION_ERROR");
            }

            // Solo se informan días cerrados (fecha < hoy). Si el rango arranca hoy o en el futuro,
            // no hay fechas a devolver y no se consulta la API.
            if (desdeDate >= hoy)
            {
                return OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(new List<PrecipitacionDiariaDto>());
            }

            try
            {
                var url = $"{_baseUrl}/v1/forecast" +
                    $"?latitude={latitud.ToString("0.0000", CultureInfo.InvariantCulture)}" +
                    $"&longitude={longitud.ToString("0.0000", CultureInfo.InvariantCulture)}" +
                    $"&daily=precipitation_sum" +
                    $"&timezone={Uri.EscapeDataString(_timezone)}" +
                    $"&past_days={pastDays}" +
                    $"&forecast_days=1";

                using var response = await GetWithRetryAsync(url, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Open-Meteo API returned {StatusCode} for lat={Lat}, lon={Lon}",
                        response.StatusCode, latitud, longitud);
                    return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                        "No se pudo obtener la precipitación desde Open-Meteo.", "OPENMETEO_ERROR");
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var data = JsonSerializer.Deserialize<OpenMeteoResponse>(content, JsonOptions);

                if (data?.Daily?.Time == null ||
                    data.Daily.PrecipitationSum == null ||
                    data.Daily.Time.Count == 0 ||
                    data.Daily.Time.Count != data.Daily.PrecipitationSum.Count)
                {
                    _logger.LogWarning(
                        "Respuesta incompleta de Open-Meteo para lat={Lat}, lon={Lon}", latitud, longitud);
                    return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                        "La respuesta de Open-Meteo está incompleta.", "OPENMETEO_ERROR");
                }

                var result = new List<PrecipitacionDiariaDto>();

                for (var i = 0; i < data.Daily.Time.Count; i++)
                {
                    if (!DateOnly.TryParseExact(data.Daily.Time[i], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out var fechaDateOnly))
                    {
                        continue;
                    }

                    var fecha = fechaDateOnly.ToDateTime(TimeOnly.MinValue);
                    if (fecha < desdeDate || fecha > hastaDate || fecha >= hoy)
                        continue;

                    var valor = data.Daily.PrecipitationSum[i];
                    if (EsValorPrecipitacionInvalido(valor))
                    {
                        _logger.LogWarning(
                            "Open-Meteo devolvió un valor de precipitación inválido ({Valor}) para lat={Lat}, lon={Lon}, fecha={Fecha}",
                            valor, latitud, longitud, fecha);
                        return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                            "La respuesta de Open-Meteo contiene valores de precipitación inválidos.",
                            "OPENMETEO_ERROR");
                    }

                    result.Add(new PrecipitacionDiariaDto
                    {
                        Fecha = fecha,
                        Milimetros = (decimal)valor
                    });
                }

                return OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(
                    result.OrderBy(r => r.Fecha).ToList());
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Error al obtener precipitación diaria de Open-Meteo para lat={Lat}, lon={Lon}",
                    latitud, longitud);
                return OperationResult<List<PrecipitacionDiariaDto>>.Failure(
                    "No se pudo obtener la precipitación desde Open-Meteo.", "OPENMETEO_ERROR");
            }
        }

        /// <summary>
        /// Ejecuta GET con timeout por intento y hasta 3 intentos ante errores transitorios
        /// (408, 429, 5xx) o excepciones transitorias de red. La cancelación del caller no se reintenta.
        /// </summary>
        private async Task<HttpResponseMessage> GetWithRetryAsync(string url, CancellationToken cancellationToken)
        {
            var client = _httpClientFactory.CreateClient();
            var intento = 0;

            while (true)
            {
                intento++;
                cancellationToken.ThrowIfCancellationRequested();

                HttpResponseMessage response;
                try
                {
                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeoutCts.CancelAfter(RequestTimeout);
                    response = await client.GetAsync(url, timeoutCts.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    if (intento >= MaxIntentos)
                        throw;

                    await Task.Delay(CalcularDelay(intento), cancellationToken);
                    continue;
                }
                catch (HttpRequestException)
                {
                    if (intento >= MaxIntentos)
                        throw;

                    await Task.Delay(CalcularDelay(intento), cancellationToken);
                    continue;
                }

                if (!EsEstadoTransitorio(response.StatusCode) || intento >= MaxIntentos)
                    return response;

                var delay = CalcularDelay(intento, response);
                response.Dispose();
                await Task.Delay(delay, cancellationToken);
            }
        }

        private static bool EsEstadoTransitorio(HttpStatusCode statusCode)
        {
            var code = (int)statusCode;
            return statusCode == HttpStatusCode.TooManyRequests ||
                   statusCode == HttpStatusCode.RequestTimeout ||
                   (code >= 500 && code <= 599);
        }

        private static TimeSpan CalcularDelay(int intento, HttpResponseMessage? response = null)
        {
            var delta = response?.Headers.RetryAfter?.Delta;
            if (delta.HasValue && delta.Value <= TimeSpan.FromSeconds(MaxRetryAfterSegundos))
                return TimeSpan.FromSeconds(Math.Max(0, delta.Value.TotalSeconds));

            return TimeSpan.FromMilliseconds(RetryBaseDelayMs * intento);
        }

        private static bool EsValorPrecipitacionInvalido(double valor)
        {
            return !double.IsFinite(valor) || valor < 0 || valor > (double)decimal.MaxValue;
        }

        private static bool EsCoordenadaValida(double latitud, double longitud)
        {
            if (double.IsNaN(latitud) || double.IsInfinity(latitud) ||
                double.IsNaN(longitud) || double.IsInfinity(longitud))
            {
                return false;
            }

            return latitud >= -90 && latitud <= 90 && longitud >= -180 && longitud <= 180;
        }
    }
}
