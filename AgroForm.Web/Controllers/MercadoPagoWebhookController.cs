using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Utilities;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AgroForm.Web.Controllers
{
    /// <summary>
    /// Webhook público de Mercado Pago. Autentica exclusivamente por firma
    /// HMAC (x-signature + x-request-id + data.id) y luego delega el
    /// procesamiento auditado en el service (system scope acotado).
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [Route("api/pagos/mercadopago/webhook")]
    public class MercadoPagoWebhookController : ControllerBase
    {
        private readonly ILogger<MercadoPagoWebhookController> _logger;
        private readonly ISuscripcionMercadoPagoService _service;
        private readonly IConfiguration _configuration;

        public MercadoPagoWebhookController(
            ILogger<MercadoPagoWebhookController> logger,
            ISuscripcionMercadoPagoService service,
            IConfiguration configuration)
        {
            _logger = logger;
            _service = service;
            _configuration = configuration;
        }

        [HttpPost]
        [IgnoreAntiforgeryToken]
        [EnableRateLimiting("webhook")]
        public async Task<IActionResult> Recibir(
            CancellationToken cancellationToken,
            [FromQuery(Name = "data.id")] string? dataIdQuery = null,
            [FromQuery(Name = "type")] string? typeQuery = null,
            [FromQuery(Name = "action")] string? actionQuery = null)
        {
            try
            {
                var secret = _configuration["MercadoPago:WebhookSecret"];
                if (string.IsNullOrWhiteSpace(secret))
                {
                    _logger.LogError("Webhook de Mercado Pago rechazado: falta configurar MercadoPago:WebhookSecret.");
                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "El webhook de Mercado Pago no está configurado."
                    });
                }

                string? body = null;
                if (Request?.Body != null)
                {
                    using var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                    var contenido = await reader.ReadToEndAsync(cancellationToken);
                    if (!string.IsNullOrWhiteSpace(contenido))
                        body = contenido;
                }

                var datosBody = ExtraerDatos(body);
                var dataId = !string.IsNullOrWhiteSpace(dataIdQuery) ? dataIdQuery : datosBody.DataId;
                var tipo = !string.IsNullOrWhiteSpace(typeQuery) ? typeQuery : datosBody.Tipo;
                var accion = !string.IsNullOrWhiteSpace(actionQuery) ? actionQuery : datosBody.Accion;

                if (string.IsNullOrWhiteSpace(dataId))
                    return BadRequest(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "El webhook no incluye el identificador del recurso."
                    });

                var xSignature = Request?.Headers["x-signature"].ToString();
                var xRequestId = Request?.Headers["x-request-id"].ToString();
                if (!MercadoPagoWebhookSignature.Validar(xSignature, xRequestId, dataId, secret))
                {
                    _logger.LogWarning("Webhook de Mercado Pago rechazado por firma inválida.");
                    return Unauthorized(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Firma de webhook inválida."
                    });
                }

                var resultado = await _service.ProcesarWebhookAsync(new ProcesarWebhookRequest
                {
                    Tipo = tipo ?? string.Empty,
                    Accion = accion,
                    ResourceId = dataId,
                    Payload = body,
                    EventId = datosBody.EventId
                }, cancellationToken);

                if (!resultado.Success)
                {
                    if (resultado.ErrorCode == "VALIDATION_ERROR")
                        return BadRequest(new GenericResponse<object>
                        {
                            Success = false,
                            Message = resultado.ErrorMessage
                        });

                    if (resultado.ErrorCode == "CONFIGURATION_ERROR")
                        return StatusCode(StatusCodes.Status503ServiceUnavailable, new GenericResponse<object>
                        {
                            Success = false,
                            Message = resultado.ErrorMessage
                        });

                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "No se pudo procesar el evento de Mercado Pago."
                    });
                }

                return Ok(new GenericResponse<WebhookProcesamientoDto>
                {
                    Success = true,
                    Object = resultado.Data,
                    Message = resultado.Data?.Duplicado == true
                        ? "Evento de Mercado Pago ya procesado."
                        : "Evento de Mercado Pago procesado correctamente."
                });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado en el webhook de Mercado Pago.");
                return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                {
                    Success = false,
                    Message = "No se pudo procesar el webhook de Mercado Pago."
                });
            }
        }

        private static DatosWebhook ExtraerDatos(string? body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return new DatosWebhook();

            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return new DatosWebhook();

                string? dataId = null;
                if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
                    dataId = LeerTexto(data, "id");

                return new DatosWebhook
                {
                    DataId = dataId,
                    Tipo = LeerTexto(root, "type"),
                    Accion = LeerTexto(root, "action"),
                    EventId = LeerTexto(root, "id")
                };
            }
            catch (JsonException)
            {
                return new DatosWebhook();
            }
        }

        private static string? LeerTexto(JsonElement element, string propiedad)
        {
            if (!element.TryGetProperty(propiedad, out var value))
                return null;

            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null
            };
        }

        private sealed class DatosWebhook
        {
            public string? DataId { get; init; }
            public string? Tipo { get; init; }
            public string? Accion { get; init; }
            public string? EventId { get; init; }
        }
    }
}
