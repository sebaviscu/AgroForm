using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Externos.MercadoPago
{
    /// <summary>
    /// Cliente HTTP de Suscripciones de Mercado Pago. La clase no termina en
    /// "Service" para que la convención de AddApplicationServices no pise el
    /// typed HttpClient registrado en Program.cs.
    /// </summary>
    public class MercadoPagoSuscripcionClient : IMercadoPagoSuscripcionClient
    {
        private const string DefaultBaseUrl = "https://api.mercadopago.com";
        private static readonly TimeSpan ArgentinaOffset = TimeSpan.FromHours(-3);
        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

        private readonly HttpClient _httpClient;
        private readonly ILogger<MercadoPagoSuscripcionClient> _logger;
        private readonly string _baseUrl;
        private readonly string _accessToken;
        private readonly TimeSpan _timeout;

        public MercadoPagoSuscripcionClient(
            HttpClient httpClient,
            IConfiguration configuration,
            ILogger<MercadoPagoSuscripcionClient> logger)
        {
            _httpClient = httpClient;
            _logger = logger;

            var configuredBaseUrl = configuration?["MercadoPago:BaseUrl"];
            _baseUrl = (string.IsNullOrWhiteSpace(configuredBaseUrl) ? DefaultBaseUrl : configuredBaseUrl.Trim())
                .TrimEnd('/');
            _accessToken = configuration?["MercadoPago:AccessToken"] ?? string.Empty;

            var timeoutSeconds = 15;
            if (int.TryParse(configuration?["MercadoPago:TimeoutSeconds"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var configuredTimeout)
                && configuredTimeout > 0)
                timeoutSeconds = configuredTimeout;
            _timeout = TimeSpan.FromSeconds(timeoutSeconds);
        }

        public async Task<MercadoPagoPreapprovalDto> CrearPreapprovalAsync(
            MercadoPagoPreapprovalRequest request,
            CancellationToken cancellationToken = default)
        {
            using var message = CrearSolicitud(HttpMethod.Post, "/preapproval", ConstruirBodyPreapproval(request));
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearPreapproval(json);
        }

        public async Task<MercadoPagoPreapprovalDto> ObtenerPreapprovalAsync(
            string preapprovalId,
            CancellationToken cancellationToken = default)
        {
            var id = ValidarId(preapprovalId, "preapproval");
            using var message = CrearSolicitud(HttpMethod.Get, $"/preapproval/{Uri.EscapeDataString(id)}");
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearPreapproval(json);
        }

        public async Task<MercadoPagoPreapprovalDto> ActualizarPreapprovalAsync(
            string preapprovalId,
            MercadoPagoPreapprovalUpdateRequest request,
            CancellationToken cancellationToken = default)
        {
            var id = ValidarId(preapprovalId, "preapproval");
            var body = ConstruirBodyActualizacionPreapproval(request);
            using var message = CrearSolicitud(HttpMethod.Put, $"/preapproval/{Uri.EscapeDataString(id)}", body);
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearPreapproval(json);
        }

        public async Task<List<MercadoPagoPreapprovalDto>> BuscarPreapprovalsAsync(
            string? externalReference = null,
            string? preapprovalPlanId = null,
            CancellationToken cancellationToken = default)
        {
            var parametros = new List<string>();
            if (!string.IsNullOrWhiteSpace(externalReference))
                parametros.Add($"external_reference={Uri.EscapeDataString(externalReference)}");
            if (!string.IsNullOrWhiteSpace(preapprovalPlanId))
                parametros.Add($"preapproval_plan_id={Uri.EscapeDataString(preapprovalPlanId)}");

            var path = "/preapproval/search";
            if (parametros.Count > 0)
                path += "?" + string.Join("&", parametros);

            using var message = CrearSolicitud(HttpMethod.Get, path);
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearBusquedaPreapprovals(json);
        }

        public async Task<MercadoPagoPreapprovalPlanDto> CrearPreapprovalPlanAsync(
            MercadoPagoPreapprovalPlanRequest request,
            CancellationToken cancellationToken = default)
        {
            using var message = CrearSolicitud(HttpMethod.Post, "/preapproval_plan", ConstruirBodyPlan(request));
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearPlan(json);
        }

        public async Task<MercadoPagoPreapprovalPlanDto> ActualizarPreapprovalPlanAsync(
            string planId,
            MercadoPagoPreapprovalPlanRequest request,
            CancellationToken cancellationToken = default)
        {
            var id = ValidarId(planId, "plan");
            using var message = CrearSolicitud(HttpMethod.Put, $"/preapproval_plan/{Uri.EscapeDataString(id)}", ConstruirBodyPlan(request));
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearPlan(json);
        }

        public async Task<MercadoPagoPagoDto> ObtenerPagoAutorizadoAsync(
            string authorizedPaymentId,
            CancellationToken cancellationToken = default)
        {
            var id = ValidarId(authorizedPaymentId, "pago autorizado");
            using var message = CrearSolicitud(HttpMethod.Get, $"/authorized_payments/{Uri.EscapeDataString(id)}");
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearPagoAutorizado(json);
        }

        public async Task<MercadoPagoPagoDto> ObtenerPagoAsync(
            string paymentId,
            CancellationToken cancellationToken = default)
        {
            var id = ValidarId(paymentId, "pago");
            using var message = CrearSolicitud(HttpMethod.Get, $"/v1/payments/{Uri.EscapeDataString(id)}");
            var json = await EnviarAsync(message, cancellationToken);
            return ParsearPago(json);
        }

        private HttpRequestMessage CrearSolicitud(HttpMethod method, string path, object? body = null)
        {
            if (string.IsNullOrWhiteSpace(_accessToken))
            {
                _logger.LogWarning("No se configuró MercadoPago:AccessToken.");
                throw new MercadoPagoException("Falta configurar MercadoPago:AccessToken.", "CONFIGURATION_ERROR");
            }

            var message = new HttpRequestMessage(method, $"{_baseUrl}{path}");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (body != null)
                message.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            return message;
        }

        private async Task<string> EnviarAsync(HttpRequestMessage message, CancellationToken cancellationToken)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);

            try
            {
                using var response = await _httpClient.SendAsync(message, timeoutCts.Token);
                var json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Mercado Pago devolvió el estado HTTP {StatusCode}.",
                        (int)response.StatusCode);
                    throw new MercadoPagoException(
                        $"Mercado Pago devolvió el estado HTTP {(int)response.StatusCode}.",
                        "MERCADO_PAGO_HTTP_ERROR",
                        (int)response.StatusCode);
                }
                return json;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning("Mercado Pago no respondió dentro de {TimeoutSeconds} segundos.",
                    _timeout.TotalSeconds);
                throw new MercadoPagoException("Mercado Pago no respondió a tiempo.", "MERCADO_PAGO_TIMEOUT");
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Error de conexión con Mercado Pago.");
                throw new MercadoPagoException(
                    "No se pudo conectar con Mercado Pago.",
                    "MERCADO_PAGO_CONNECTION_ERROR",
                    null,
                    ex);
            }
        }

        private static string ValidarId(string? value, string nombre)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new MercadoPagoException($"El identificador de {nombre} es inválido.", "VALIDATION_ERROR");
            return value.Trim();
        }

        private static Dictionary<string, object?> ConstruirBodyPreapproval(MercadoPagoPreapprovalRequest request)
        {
            var autoRecurring = new Dictionary<string, object?>
            {
                ["frequency"] = request.FrecuenciaMeses,
                ["frequency_type"] = string.IsNullOrWhiteSpace(request.FrequencyType) ? "months" : request.FrequencyType,
                ["transaction_amount"] = request.Monto,
                ["currency_id"] = string.IsNullOrWhiteSpace(request.Moneda) ? "ARS" : request.Moneda
            };
            if (request.FechaInicio.HasValue)
                autoRecurring["start_date"] = FormatearFecha(request.FechaInicio.Value);
            if (request.FechaFin.HasValue)
                autoRecurring["end_date"] = FormatearFecha(request.FechaFin.Value);

            var body = new Dictionary<string, object?>
            {
                ["reason"] = request.Reason,
                ["external_reference"] = request.ExternalReference,
                ["back_url"] = request.BackUrl,
                ["status"] = string.IsNullOrWhiteSpace(request.Status) ? "pending" : request.Status,
                ["auto_recurring"] = autoRecurring
            };
            if (!string.IsNullOrWhiteSpace(request.PayerEmail))
                body["payer_email"] = request.PayerEmail;
            if (!string.IsNullOrWhiteSpace(request.PreapprovalPlanId))
                body["preapproval_plan_id"] = request.PreapprovalPlanId;
            return body;
        }

        private static Dictionary<string, object?> ConstruirBodyActualizacionPreapproval(MercadoPagoPreapprovalUpdateRequest request)
        {
            var body = new Dictionary<string, object?>();
            if (!string.IsNullOrWhiteSpace(request.Status))
                body["status"] = request.Status;
            if (!string.IsNullOrWhiteSpace(request.Reason))
                body["reason"] = request.Reason;

            if (request.Monto.HasValue || !string.IsNullOrWhiteSpace(request.Moneda))
            {
                var autoRecurring = new Dictionary<string, object?>();
                if (request.Monto.HasValue)
                    autoRecurring["transaction_amount"] = request.Monto.Value;
                if (!string.IsNullOrWhiteSpace(request.Moneda))
                    autoRecurring["currency_id"] = request.Moneda;
                body["auto_recurring"] = autoRecurring;
            }

            return body;
        }

        private static Dictionary<string, object?> ConstruirBodyPlan(MercadoPagoPreapprovalPlanRequest request)
        {
            var autoRecurring = new Dictionary<string, object?>
            {
                ["frequency"] = request.FrecuenciaMeses,
                ["frequency_type"] = string.IsNullOrWhiteSpace(request.FrequencyType) ? "months" : request.FrequencyType,
                ["transaction_amount"] = request.Monto,
                ["currency_id"] = string.IsNullOrWhiteSpace(request.Moneda) ? "ARS" : request.Moneda
            };
            if (request.Repetitions.HasValue)
                autoRecurring["repetitions"] = request.Repetitions.Value;
            if (request.FreeTrialDias.HasValue && request.FreeTrialDias.Value > 0)
            {
                autoRecurring["free_trial"] = new Dictionary<string, object?>
                {
                    ["frequency"] = request.FreeTrialDias.Value,
                    ["frequency_type"] = "days"
                };
            }

            return new Dictionary<string, object?>
            {
                ["reason"] = request.Reason,
                ["back_url"] = request.BackUrl,
                ["auto_recurring"] = autoRecurring
            };
        }

        private static string FormatearFecha(DateTime fecha)
        {
            var unspecified = DateTime.SpecifyKind(fecha, DateTimeKind.Unspecified);
            return new DateTimeOffset(unspecified, ArgentinaOffset)
                .ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
        }

        private static JsonDocument ParsearJson(string json)
        {
            try
            {
                return JsonDocument.Parse(json);
            }
            catch (JsonException ex)
            {
                throw new MercadoPagoException(
                    "Mercado Pago devolvió una respuesta JSON inválida.",
                    "MERCADO_PAGO_INVALID_RESPONSE",
                    null,
                    ex);
            }
        }

        private static MercadoPagoPreapprovalDto ParsearPreapproval(string json)
        {
            using var document = ParsearJson(json);
            var root = document.RootElement;
            var id = root.ValueKind == JsonValueKind.Object ? LeerString(root, "id") : null;
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new MercadoPagoException(
                    "Mercado Pago devolvió una suscripción inválida.",
                    "MERCADO_PAGO_INVALID_RESPONSE");
            }
            return MapearPreapproval(root);
        }

        private static MercadoPagoPreapprovalDto MapearPreapproval(JsonElement root)
        {
            var dto = new MercadoPagoPreapprovalDto
            {
                Id = LeerString(root, "id")!,
                Estado = NormalizarEstado(LeerString(root, "status")),
                Reason = LeerString(root, "reason"),
                ExternalReference = LeerString(root, "external_reference"),
                PreapprovalPlanId = LeerString(root, "preapproval_plan_id"),
                PayerEmail = LeerStringNoVacio(root, "payer_email") ?? LeerEmailPayer(root),
                InitPoint = LeerString(root, "init_point"),
                SandboxInitPoint = LeerString(root, "sandbox_init_point"),
                BackUrl = LeerString(root, "back_url"),
                FechaProximoPago = LeerFecha(root, "next_payment_date"),
                FechaCreacion = LeerFecha(root, "date_created"),
                StatusDetail = LeerString(root, "status_detail")
            };

            if (root.TryGetProperty("auto_recurring", out var autoRecurring)
                && autoRecurring.ValueKind == JsonValueKind.Object)
            {
                dto.Monto = LeerDecimal(autoRecurring, "transaction_amount") ?? 0m;
                var moneda = LeerString(autoRecurring, "currency_id");
                dto.Moneda = string.IsNullOrWhiteSpace(moneda) ? "ARS" : moneda.Trim().ToUpperInvariant();
                var frecuencia = LeerInt(autoRecurring, "frequency");
                dto.FrecuenciaMeses = frecuencia.HasValue && frecuencia.Value > 0 ? frecuencia.Value : 1;
                dto.FechaInicio = LeerFecha(autoRecurring, "start_date");
                dto.FechaFin = LeerFecha(autoRecurring, "end_date");
            }

            return dto;
        }

        private static List<MercadoPagoPreapprovalDto> ParsearBusquedaPreapprovals(string json)
        {
            using var document = ParsearJson(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("results", out var results)
                || results.ValueKind != JsonValueKind.Array)
            {
                throw new MercadoPagoException(
                    "Mercado Pago devolvió una búsqueda inválida.",
                    "MERCADO_PAGO_INVALID_RESPONSE");
            }

            var lista = new List<MercadoPagoPreapprovalDto>();
            foreach (var item in results.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || string.IsNullOrWhiteSpace(LeerString(item, "id")))
                {
                    throw new MercadoPagoException(
                        "Mercado Pago devolvió una suscripción inválida en la búsqueda.",
                        "MERCADO_PAGO_INVALID_RESPONSE");
                }
                lista.Add(MapearPreapproval(item));
            }
            return lista;
        }

        private static MercadoPagoPreapprovalPlanDto ParsearPlan(string json)
        {
            using var document = ParsearJson(json);
            var root = document.RootElement;
            var id = root.ValueKind == JsonValueKind.Object ? LeerString(root, "id") : null;
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new MercadoPagoException(
                    "Mercado Pago devolvió un plan inválido.",
                    "MERCADO_PAGO_INVALID_RESPONSE");
            }

            var dto = new MercadoPagoPreapprovalPlanDto
            {
                Id = id,
                Estado = NormalizarEstado(LeerString(root, "status")),
                InitPoint = LeerString(root, "init_point"),
                BackUrl = LeerString(root, "back_url"),
                Reason = LeerString(root, "reason"),
                FechaCreacion = LeerFecha(root, "date_created")
            };

            if (root.TryGetProperty("auto_recurring", out var autoRecurring)
                && autoRecurring.ValueKind == JsonValueKind.Object)
            {
                dto.Monto = LeerDecimal(autoRecurring, "transaction_amount") ?? 0m;
                var moneda = LeerString(autoRecurring, "currency_id");
                dto.Moneda = string.IsNullOrWhiteSpace(moneda) ? "ARS" : moneda.Trim().ToUpperInvariant();
                var frecuencia = LeerInt(autoRecurring, "frequency");
                dto.FrecuenciaMeses = frecuencia.HasValue && frecuencia.Value > 0 ? frecuencia.Value : 1;
                dto.Repetitions = LeerInt(autoRecurring, "repetitions");
                if (autoRecurring.TryGetProperty("free_trial", out var freeTrial)
                    && freeTrial.ValueKind == JsonValueKind.Object)
                    dto.FreeTrialDias = LeerInt(freeTrial, "frequency");
            }

            return dto;
        }

        private static MercadoPagoPagoDto ParsearPagoAutorizado(string json)
        {
            using var document = ParsearJson(json);
            var root = document.RootElement;
            var authorizedId = root.ValueKind == JsonValueKind.Object ? LeerString(root, "id") : null;
            if (string.IsNullOrWhiteSpace(authorizedId))
            {
                throw new MercadoPagoException(
                    "Mercado Pago devolvió un pago autorizado inválido.",
                    "MERCADO_PAGO_INVALID_RESPONSE");
            }

            JsonElement? payment = null;
            if (root.TryGetProperty("payment", out var paymentElement)
                && paymentElement.ValueKind == JsonValueKind.Object)
                payment = paymentElement;

            var importe = LeerDecimal(root, "transaction_amount")
                ?? (payment.HasValue ? LeerDecimal(payment.Value, "transaction_amount") : null)
                ?? 0m;
            var neto = payment.HasValue
                ? LeerDecimalEnObjeto(payment.Value, "transaction_details", "net_received_amount")
                    ?? LeerDecimal(payment.Value, "net_received_amount")
                : null;
            var moneda = LeerStringNoVacio(root, "currency_id")
                ?? (payment.HasValue ? LeerStringNoVacio(payment.Value, "currency_id") : null)
                ?? "ARS";
            var fechaPago = LeerFecha(root, "date_approved")
                ?? (payment.HasValue ? LeerFecha(payment.Value, "date_approved") : null)
                ?? LeerFecha(root, "date_created");
            var fechaAcreditacion = payment.HasValue
                ? LeerFecha(payment.Value, "money_release_date")
                : null;

            return new MercadoPagoPagoDto
            {
                Id = (payment.HasValue ? LeerString(payment.Value, "id") : null) ?? authorizedId,
                AuthorizedPaymentId = authorizedId,
                PreapprovalId = LeerStringNoVacio(root, "preapproval_id")
                    ?? (payment.HasValue ? LeerStringNoVacio(payment.Value, "preapproval_id") : null),
                ExternalReference = LeerStringNoVacio(root, "external_reference")
                    ?? (payment.HasValue ? LeerStringNoVacio(payment.Value, "external_reference") : null),
                Estado = MapearEstadoPagoAutorizado(root, payment),
                Importe = importe,
                Neto = neto,
                Comision = neto.HasValue && importe >= neto.Value ? importe - neto.Value : null,
                Moneda = moneda.Trim().ToUpperInvariant(),
                FechaPago = fechaPago,
                FechaAcreditacion = fechaAcreditacion ?? LeerFecha(root, "money_release_date"),
                PeriodoDesde = LeerFecha(root, "period_start"),
                PeriodoHasta = LeerFecha(root, "period_end"),
                Motivo = (payment.HasValue ? LeerString(payment.Value, "status_detail") : null)
                    ?? LeerString(root, "status_detail"),
                ProximoPago = LeerFecha(root, "next_payment_date")
            };
        }

        /// <summary>
        /// En <c>GET /authorized_payments/{id}</c> el estado raíz del cargo es
        /// <c>scheduled</c>/<c>recycling</c>/<c>processed</c>/<c>cancelled</c>; el
        /// resultado real del cobro está en <c>payment.status</c>
        /// (<c>approved</c>/<c>rejected</c>/<c>pending</c>). Se prioriza
        /// <c>payment.status</c> y, si no hay pago, se normaliza el estado raíz.
        /// </summary>
        private static string MapearEstadoPagoAutorizado(JsonElement root, JsonElement? payment)
        {
            if (payment.HasValue)
            {
                var estadoPago = LeerStringNoVacio(payment.Value, "status");
                if (!string.IsNullOrWhiteSpace(estadoPago))
                    return NormalizarEstadoPagoCargo(estadoPago);
            }

            return NormalizarEstadoPagoCargo(LeerStringNoVacio(root, "status"));
        }

        private static string NormalizarEstadoPagoCargo(string? estado)
        {
            var normalizado = NormalizarEstado(estado);
            return normalizado switch
            {
                "scheduled" or "recycling" or "processed" => "pending",
                "canceled" => "cancelled",
                _ => normalizado
            };
        }

        private static MercadoPagoPagoDto ParsearPago(string json)
        {
            using var document = ParsearJson(json);
            var root = document.RootElement;
            var id = root.ValueKind == JsonValueKind.Object ? LeerString(root, "id") : null;
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new MercadoPagoException(
                    "Mercado Pago devolvió un pago inválido.",
                    "MERCADO_PAGO_INVALID_RESPONSE");
            }

            var importe = LeerDecimal(root, "transaction_amount") ?? 0m;
            var neto = LeerDecimalEnObjeto(root, "transaction_details", "net_received_amount")
                ?? LeerDecimal(root, "net_received_amount");
            var moneda = LeerString(root, "currency_id") ?? "ARS";

            return new MercadoPagoPagoDto
            {
                Id = id,
                PreapprovalId = LeerString(root, "preapproval_id")
                    ?? LeerStringEnObjeto(root, "metadata", "preapproval_id"),
                ExternalReference = LeerString(root, "external_reference"),
                Estado = NormalizarEstado(LeerString(root, "status")),
                Importe = importe,
                Neto = neto,
                Comision = neto.HasValue && importe >= neto.Value ? importe - neto.Value : null,
                Moneda = string.IsNullOrWhiteSpace(moneda) ? "ARS" : moneda.Trim().ToUpperInvariant(),
                FechaPago = LeerFecha(root, "date_approved") ?? LeerFecha(root, "date_created"),
                FechaAcreditacion = LeerFecha(root, "money_release_date"),
                Motivo = LeerString(root, "status_detail")
            };
        }

        private static string NormalizarEstado(string? estado)
        {
            var normalizado = (estado ?? string.Empty).Trim().ToLowerInvariant();
            return normalizado.Length == 0 ? "pending" : normalizado;
        }

        private static string? LeerEmailPayer(JsonElement root)
        {
            if (root.TryGetProperty("payer", out var payer) && payer.ValueKind == JsonValueKind.Object)
                return LeerString(payer, "email");
            return null;
        }

        private static string? LeerString(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var value))
                return null;

            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null
            };
        }

        private static string? LeerStringNoVacio(JsonElement element, string propertyName)
        {
            var valor = LeerString(element, propertyName);
            return string.IsNullOrWhiteSpace(valor) ? null : valor;
        }

        private static decimal? LeerDecimal(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var value))
                return null;

            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var numero))
                return numero;

            if (value.ValueKind == JsonValueKind.String
                && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var texto))
                return texto;

            return null;
        }

        private static int? LeerInt(JsonElement element, string propertyName)
        {
            var numero = LeerDecimal(element, propertyName);
            if (!numero.HasValue)
                return null;
            if (numero.Value < int.MinValue || numero.Value > int.MaxValue)
                return null;
            return (int)numero.Value;
        }

        private static decimal? LeerDecimalEnObjeto(JsonElement element, string objeto, string propiedad)
        {
            if (element.TryGetProperty(objeto, out var inner)
                && inner.ValueKind == JsonValueKind.Object)
                return LeerDecimal(inner, propiedad);
            return null;
        }

        private static string? LeerStringEnObjeto(JsonElement element, string objeto, string propiedad)
        {
            if (element.TryGetProperty(objeto, out var inner)
                && inner.ValueKind == JsonValueKind.Object)
                return LeerString(inner, propiedad);
            return null;
        }

        private static DateTime? LeerFecha(JsonElement element, string propertyName)
        {
            var texto = LeerString(element, propertyName);
            if (string.IsNullOrWhiteSpace(texto))
                return null;

            var indiceT = texto.IndexOf('T');
            var tieneOffset = texto.EndsWith("Z", StringComparison.OrdinalIgnoreCase)
                || (indiceT >= 0 && texto.IndexOfAny(new[] { '+', '-' }, indiceT + 1) >= 0);
            if (tieneOffset
                && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var offset))
                return offset.ToOffset(ArgentinaOffset).DateTime;

            if (DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
                return fecha;

            return null;
        }
    }
}
