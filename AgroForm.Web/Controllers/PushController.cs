using AgroForm.Business.Contracts;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class PushController : Controller
    {
        private readonly ILogger<PushController> _logger;
        private readonly ISuscripcionPushService _service;

        public PushController(ILogger<PushController> logger, ISuscripcionPushService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> VapidPublicKey()
        {
            try
            {
                var result = await _service.ObtenerVapidPublicKeyAsync();
                if (!result.Success)
                    return Error<string>(result.ErrorCode, result.ErrorMessage);

                var clave = result.Data ?? string.Empty;
                return Ok(new GenericResponse<string>
                {
                    Success = true,
                    Object = clave,
                    Message = string.IsNullOrWhiteSpace(clave)
                        ? "Web Push no está configurado."
                        : "Clave pública VAPID obtenida correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener la clave pública VAPID.", nameof(VapidPublicKey));
            }
        }

        [HttpGet]
        public async Task<IActionResult> Listar()
        {
            try
            {
                var result = await _service.ListarAsync();
                if (!result.Success)
                    return Error<SuscripcionPushDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<SuscripcionPushDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Suscripciones push obtenidas correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las suscripciones push.", nameof(Listar));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Suscribir([FromBody] SuscribirPushRequest? request)
        {
            if (request == null)
                return BadRequest(new GenericResponse<SuscripcionPushDto>
                {
                    Success = false,
                    Message = "Los datos de la suscripción son inválidos."
                });

            try
            {
                var userAgent = Request.Headers["User-Agent"].ToString();
                var result = await _service.SuscribirAsync(request, userAgent);
                if (!result.Success)
                    return Error<SuscripcionPushDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<SuscripcionPushDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Notificaciones push activadas correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo guardar la suscripción push.", nameof(Suscribir));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Desuscribir([FromBody] DesuscribirPushRequest? request)
        {
            if (request == null)
                return BadRequest(new GenericResponse<bool>
                {
                    Success = false,
                    Message = "Los datos de la baja son inválidos."
                });

            try
            {
                var result = await _service.DesuscribirAsync(request);
                if (!result.Success)
                    return Error<bool>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<bool>
                {
                    Success = true,
                    Object = true,
                    Message = "Notificaciones push desactivadas correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo dar de baja la suscripción push.", nameof(Desuscribir));
            }
        }

        private IActionResult Error<T>(string? errorCode, string? message)
        {
            var body = new GenericResponse<T>
            {
                Success = false,
                Message = message ?? "No se pudo completar la operación."
            };

            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "DATABASE_ERROR" => StatusCode(StatusCodes.Status500InternalServerError, body),
                _ => BadRequest(body)
            };
        }

        private IActionResult HandleException(Exception ex, string mensaje, string endpoint)
        {
            _logger.LogError(ex, "Error en PushController.{Endpoint}: {Mensaje}", endpoint, mensaje);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = mensaje
            });
        }
    }
}
