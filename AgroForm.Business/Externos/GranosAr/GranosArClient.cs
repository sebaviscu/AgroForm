using System.Globalization;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Externos.GranosAr
{
    /// <summary>
    /// Cliente HTTP de la API pública de granos.ar. Se llama Client (no Service)
    /// para no colisionar con el registro automático por convención; se registra
    /// como typed HttpClient en Program.cs. Toda lectura es server-side y cacheada
    /// por los servicios de negocio; nunca se llama desde el navegador.
    /// </summary>
    public class GranosArClient : IGranosArClient
    {
        private readonly HttpClient _http;
        private readonly ILogger<GranosArClient> _logger;

        public GranosArClient(HttpClient http, IConfiguration configuration, ILogger<GranosArClient> logger)
        {
            _http = http;
            _logger = logger;
            var baseUrl = configuration["GranosAr:BaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl))
                baseUrl = "https://granosar.lfcaucino.workers.dev/api/v1/";
            _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("RindeCampo/1.0 (+https://www.rindecampo.com.ar)");
            var apiKey = configuration["GranosAr:ApiKey"];
            if (!string.IsNullOrWhiteSpace(apiKey))
                _http.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Key", apiKey.Trim());
        }

        public async Task<OperationResult<GranosArPizarraDto>> ObtenerPizarraAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var doc = await GetJsonAsync("pizarra", cancellationToken);
                if (doc == null)
                    return OperationResult<GranosArPizarraDto>.Failure("granos.ar no devolvió datos de pizarra.", "GRANOS_AR_ERROR");
                var data = ObtenerData(doc.RootElement);
                if (data.ValueKind != JsonValueKind.Object)
                    return OperationResult<GranosArPizarraDto>.Failure("La respuesta de pizarra de granos.ar es inválida.", "GRANOS_AR_ERROR");

                var dto = new GranosArPizarraDto
                {
                    Fecha = LeerFecha(data, "fecha"),
                    TipoCambioBnaDivisas = LeerDecimal(data, "tipo_cambio_bna_divisas"),
                    FuentePrecios = LeerString(data, "fuente_precios")
                };
                if (data.TryGetProperty("granos", out var granos) && granos.ValueKind == JsonValueKind.Object)
                {
                    foreach (var propiedad in granos.EnumerateObject())
                    {
                        if (propiedad.Value.ValueKind != JsonValueKind.Object)
                            continue;
                        dto.Granos[propiedad.Name.ToLowerInvariant()] = new GranosArGranoDto
                        {
                            ArsTn = LeerDecimal(propiedad.Value, "ars_tn"),
                            UsdTn = LeerDecimal(propiedad.Value, "usd_tn"),
                            VariacionPct = LeerDecimal(propiedad.Value, "variacion_pct_vs_rueda_anterior")
                        };
                    }
                }
                return OperationResult<GranosArPizarraDto>.SuccessResult(dto);
            }
            catch (GranosArException ex)
            {
                return OperationResult<GranosArPizarraDto>.Failure(ex.Message, ex.ErrorCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener pizarra de granos.ar");
                return OperationResult<GranosArPizarraDto>.Failure("No se pudo consultar granos.ar.", "GRANOS_AR_ERROR");
            }
        }

        public async Task<OperationResult<List<GranosArHistoricoDto>>> ObtenerHistoricoAsync(int dias = 30, CancellationToken cancellationToken = default)
        {
            if (dias < 1 || dias > 365)
                return OperationResult<List<GranosArHistoricoDto>>.Failure("La cantidad de días debe estar entre 1 y 365.", "VALIDATION_ERROR");

            try
            {
                using var doc = await GetJsonAsync($"pizarra/historico?dias={dias}", cancellationToken);
                if (doc == null)
                    return OperationResult<List<GranosArHistoricoDto>>.Failure("granos.ar no devolvió datos históricos.", "GRANOS_AR_ERROR");
                var data = ObtenerData(doc.RootElement);
                if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("serie", out var serie) || serie.ValueKind != JsonValueKind.Array)
                    return OperationResult<List<GranosArHistoricoDto>>.Failure("La respuesta histórica de granos.ar es inválida.", "GRANOS_AR_ERROR");

                var lista = new List<GranosArHistoricoDto>();
                foreach (var item in serie.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;
                    var fecha = LeerFecha(item, "fecha");
                    if (!fecha.HasValue)
                        continue;
                    var dto = new GranosArHistoricoDto { Fecha = fecha.Value };
                    foreach (var propiedad in item.EnumerateObject())
                    {
                        if (propiedad.Name.Equals("fecha", StringComparison.OrdinalIgnoreCase))
                            continue;
                        dto.PreciosArsTn[propiedad.Name.ToLowerInvariant()] = LeerDecimal(propiedad.Value);
                    }
                    lista.Add(dto);
                }
                return OperationResult<List<GranosArHistoricoDto>>.SuccessResult(lista);
            }
            catch (GranosArException ex)
            {
                return OperationResult<List<GranosArHistoricoDto>>.Failure(ex.Message, ex.ErrorCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener histórico de granos.ar");
                return OperationResult<List<GranosArHistoricoDto>>.Failure("No se pudo consultar granos.ar.", "GRANOS_AR_ERROR");
            }
        }

        public async Task<OperationResult<GranosArDolarDto>> ObtenerDolarAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var doc = await GetJsonAsync("dolar", cancellationToken);
                if (doc == null)
                    return OperationResult<GranosArDolarDto>.Failure("granos.ar no devolvió cotización del dólar.", "GRANOS_AR_ERROR");
                var data = ObtenerData(doc.RootElement);
                if (data.ValueKind != JsonValueKind.Object)
                    return OperationResult<GranosArDolarDto>.Failure("La respuesta del dólar de granos.ar es inválida.", "GRANOS_AR_ERROR");
                return OperationResult<GranosArDolarDto>.SuccessResult(new GranosArDolarDto
                {
                    OficialVenta = LeerDecimal(data, "oficial_venta"),
                    OficialCompra = LeerDecimal(data, "oficial_compra"),
                    BlueVenta = LeerDecimal(data, "blue_venta"),
                    BnaDivisasMayorista = LeerDecimal(data, "bna_divisas_mayorista"),
                    BrechaPct = LeerDecimal(data, "brecha_pct")
                });
            }
            catch (GranosArException ex)
            {
                return OperationResult<GranosArDolarDto>.Failure(ex.Message, ex.ErrorCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener dólar de granos.ar");
                return OperationResult<GranosArDolarDto>.Failure("No se pudo consultar granos.ar.", "GRANOS_AR_ERROR");
            }
        }

        public async Task<OperationResult<GranosArFasTeoricoDto>> ObtenerFasTeoricoAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var doc = await GetJsonAsync("fas-teorico", cancellationToken);
                if (doc == null)
                    return OperationResult<GranosArFasTeoricoDto>.Failure("granos.ar no devolvió datos FAS.", "GRANOS_AR_ERROR");
                var data = ObtenerData(doc.RootElement);
                if (data.ValueKind != JsonValueKind.Object)
                    return OperationResult<GranosArFasTeoricoDto>.Failure("La respuesta FAS de granos.ar es inválida.", "GRANOS_AR_ERROR");
                var dto = new GranosArFasTeoricoDto
                {
                    Fecha = LeerFecha(data, "fecha"),
                    Fuente = LeerString(data, "fuente")
                };
                if (data.TryGetProperty("granos", out var granos) && granos.ValueKind == JsonValueKind.Object)
                {
                    foreach (var propiedad in granos.EnumerateObject())
                    {
                        if (propiedad.Value.ValueKind != JsonValueKind.Object)
                            continue;
                        dto.Granos[propiedad.Name.ToLowerInvariant()] = new GranosArFasGranoDto
                        {
                            FobUsd = LeerDecimal(propiedad.Value, "fob_usd"),
                            FasArs = LeerDecimal(propiedad.Value, "fas_ars"),
                            FobVar = LeerString(propiedad.Value, "fob_var"),
                            FasVar = LeerString(propiedad.Value, "fas_var")
                        };
                    }
                }
                return OperationResult<GranosArFasTeoricoDto>.SuccessResult(dto);
            }
            catch (GranosArException ex)
            {
                return OperationResult<GranosArFasTeoricoDto>.Failure(ex.Message, ex.ErrorCode);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener FAS teórico de granos.ar");
                return OperationResult<GranosArFasTeoricoDto>.Failure("No se pudo consultar granos.ar.", "GRANOS_AR_ERROR");
            }
        }

        private async Task<JsonDocument?> GetJsonAsync(string path, CancellationToken cancellationToken)
        {
            // Un reintento limitado ante fallo de red, timeout o 5xx; nunca
            // reintenta 429 (rate limit) para no empeorar la cuota.
            for (var intento = 0; ; intento++)
            {
                HttpResponseMessage response;
                try
                {
                    response = await _http.GetAsync(path, cancellationToken);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    if (intento == 0)
                        continue;
                    _logger.LogWarning("Timeout al consultar granos.ar para {Path}", path);
                    throw new GranosArException("granos.ar no respondió a tiempo.", "TIMEOUT");
                }
                catch (HttpRequestException ex)
                {
                    if (intento == 0)
                        continue;
                    _logger.LogWarning(ex, "Error de conexión con granos.ar para {Path}", path);
                    throw new GranosArException("No se pudo conectar con granos.ar.", "GRANOS_AR_ERROR");
                }

                using (response)
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        if ((int)response.StatusCode >= 500 && intento == 0)
                            continue;
                        _logger.LogWarning("granos.ar devolvió HTTP {Status} para {Path}", (int)response.StatusCode, path);
                        throw new GranosArException($"granos.ar respondió {(int)response.StatusCode}.", response.StatusCode == System.Net.HttpStatusCode.TooManyRequests ? "RATE_LIMIT" : "GRANOS_AR_ERROR");
                    }
                    var json = await response.Content.ReadAsStringAsync(cancellationToken);
                    if (string.IsNullOrWhiteSpace(json))
                        return null;
                    try
                    {
                        return JsonDocument.Parse(json);
                    }
                    catch (JsonException ex)
                    {
                        _logger.LogWarning(ex, "granos.ar devolvió JSON inválido para {Path}", path);
                        throw new GranosArException("La respuesta de granos.ar no es JSON válido.", "GRANOS_AR_ERROR");
                    }
                }
            }
        }

        private static JsonElement ObtenerData(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object)
                return default;
            return root.TryGetProperty("data", out var data) ? data : root;
        }

        private static string? LeerString(JsonElement element, string property)
        {
            if (!element.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String)
                return null;
            return value.GetString();
        }

        private static decimal? LeerDecimal(JsonElement element, string property)
        {
            if (!element.TryGetProperty(property, out var value))
                return null;
            return LeerDecimal(value);
        }

        private static decimal? LeerDecimal(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var numero))
                return numero;
            if (value.ValueKind == JsonValueKind.String
                && decimal.TryParse(value.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var texto))
                return texto;
            return null;
        }

        private static DateOnly? LeerFecha(JsonElement element, string property)
        {
            var texto = LeerString(element, property);
            if (string.IsNullOrWhiteSpace(texto))
                return null;
            return DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
                ? fecha
                : null;
        }

        private sealed class GranosArException : Exception
        {
            public string ErrorCode { get; }
            public GranosArException(string message, string errorCode) : base(message) => ErrorCode = errorCode;
        }
    }
}
