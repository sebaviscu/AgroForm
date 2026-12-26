using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace AgroForm.Web.Controllers
{
    /// <summary>
    /// Webhook público de WhatsApp Business Cloud API. No usa cookie de
    /// autenticación: autentica por firma HMAC SHA-256 del body crudo y
    /// challenge de verificación; aplica rate limit interno por IP y delega el
    /// procesamiento en IWhatsAppService.
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [Route("api/whatsapp/webhook")]
    public class WhatsAppWebhookController : ControllerBase
    {
        private const int TamanoMaximoPayloadBytes = 1_048_576;

        private readonly ILogger<WhatsAppWebhookController> _logger;
        private readonly IWhatsAppService _service;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _cache;

        public WhatsAppWebhookController(
            ILogger<WhatsAppWebhookController> logger,
            IWhatsAppService service,
            IConfiguration configuration,
            IMemoryCache cache)
        {
            _logger = logger;
            _service = service;
            _configuration = configuration;
            _cache = cache;
        }

        [HttpGet]
        public IActionResult Verificar(
            [FromQuery(Name = "hub.mode")] string? modo,
            [FromQuery(Name = "hub.verify_token")] string? verifyToken,
            [FromQuery(Name = "hub.challenge")] string? challenge)
        {
            var settings = WhatsAppSettings.From(_configuration);
            if (!WhatsAppWebhookSignature.ValidarChallenge(modo, verifyToken, settings.VerifyToken))
            {
                _logger.LogWarning("Verificación de webhook WhatsApp rechazada.");
                return StatusCode(StatusCodes.Status403Forbidden, new GenericResponse<object>
                {
                    Success = false,
                    Message = "Verificación de webhook inválida."
                });
            }

            if (string.IsNullOrWhiteSpace(challenge))
                return BadRequest(new GenericResponse<object>
                {
                    Success = false,
                    Message = "Falta el parámetro hub.challenge."
                });

            return Content(challenge, "text/plain");
        }

        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Recibir(CancellationToken cancellationToken)
        {
            try
            {
                var settings = WhatsAppSettings.From(_configuration);
                if (!settings.Habilitado)
                {
                    return StatusCode(StatusCodes.Status503ServiceUnavailable, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "La integración de WhatsApp no está habilitada."
                    });
                }

                var ip = HttpContext?.Connection?.RemoteIpAddress?.ToString() ?? "anon";
                var claveLimite = $"whatsapp_webhook_ip:{ip}";
                var actual = _cache.TryGetValue(claveLimite, out int contador) ? contador : 0;
                if (actual >= settings.MaxMensajesPorMinuto)
                {
                    _logger.LogWarning("Webhook WhatsApp: límite de mensajes por minuto alcanzado.");
                    return StatusCode(StatusCodes.Status429TooManyRequests, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Demasiadas solicitudes."
                    });
                }
                _cache.Set(claveLimite, actual + 1, TimeSpan.FromMinutes(1));

                if (string.IsNullOrWhiteSpace(settings.AppSecret))
                {
                    _logger.LogError("Webhook WhatsApp rechazado: falta configurar WhatsApp:AppSecret.");
                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "El webhook de WhatsApp no está configurado."
                    });
                }

                byte[] cuerpo;
                using (var memoria = new MemoryStream())
                {
                    if (Request?.Body != null)
                    {
                        var buffer = new byte[8192];
                        int leidos;
                        while ((leidos = await Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
                        {
                            if (memoria.Length + leidos > TamanoMaximoPayloadBytes)
                            {
                                return BadRequest(new GenericResponse<object>
                                {
                                    Success = false,
                                    Message = "El payload del webhook es demasiado grande."
                                });
                            }
                            memoria.Write(buffer, 0, leidos);
                        }
                    }
                    cuerpo = memoria.ToArray();
                }

                if (cuerpo.Length == 0)
                    return BadRequest(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "El payload del webhook está vacío."
                    });

                var firma = Request?.Headers["X-Hub-Signature-256"].ToString();
                if (!WhatsAppWebhookSignature.ValidarFirma(firma, cuerpo, settings.AppSecret))
                {
                    _logger.LogWarning("Webhook WhatsApp rechazado por firma inválida.");
                    return StatusCode(StatusCodes.Status403Forbidden, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Firma de webhook inválida."
                    });
                }

                var json = Encoding.UTF8.GetString(cuerpo);
                // El procesamiento no debe abortarse si Meta corta la conexión:
                // una captura a medio procesar quedaría colgada y el reintento
                // se descartaría como duplicado. Los proveedores tienen timeout propio.
                var resultado = await _service.ProcesarWebhookAsync(json, CancellationToken.None);
                if (!resultado.Success)
                {
                    if (resultado.ErrorCode == "INVALID_PAYLOAD")
                    {
                        return BadRequest(new GenericResponse<object>
                        {
                            Success = false,
                            Message = resultado.ErrorMessage
                        });
                    }

                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "No se pudo procesar el webhook de WhatsApp."
                    });
                }

                return Ok(new GenericResponse<ResultadoWebhookDto>
                {
                    Success = true,
                    Object = resultado.Data,
                    Message = resultado.Data?.Duplicados > 0
                        ? "Webhook procesado (mensajes duplicados ignorados)."
                        : "Webhook procesado correctamente."
                });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado en el webhook de WhatsApp.");
                return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                {
                    Success = false,
                    Message = "No se pudo procesar el webhook de WhatsApp."
                });
            }
        }
    }
}
