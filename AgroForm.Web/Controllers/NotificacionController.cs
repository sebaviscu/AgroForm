using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class NotificacionController : Controller
    {
        private const string MensajeSinPermisos = "No tiene permisos para acceder a las notificaciones.";

        private readonly ILogger<NotificacionController> _logger;
        private readonly INotificacionService _service;

        public NotificacionController(
            ILogger<NotificacionController> logger,
            INotificacionService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> GetPendientes()
        {
            var gResponse = new GenericResponse<NotificacionPendienteVM>();

            if (!TienePermisoNotificaciones())
                return SinPermisos(gResponse);

            try
            {
                var result = await _service.GetPendientesAsync();

                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return MapError(gResponse, result.ErrorCode);
                }

                gResponse.Success = true;
                gResponse.ListObject = result.Data.Adapt<List<NotificacionPendienteVM>>();
                gResponse.Message = "Avisos pendientes obtenidos correctamente";
                return Ok(gResponse);
            }
            catch (Exception ex)
            {
                gResponse.Success = false;
                gResponse.Message = "Ocurrió un problema al obtener los avisos pendientes.";
                return HandleException(ex, gResponse, nameof(GetPendientes));
            }
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetAvisoLluvia(int id)
        {
            var gResponse = new GenericResponse<AvisoLluviaVM>();

            if (!TienePermisoNotificaciones())
                return SinPermisos(gResponse);

            try
            {
                var result = await _service.GetAvisoLluviaAsync(id);

                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return MapError(gResponse, result.ErrorCode);
                }

                gResponse.Success = true;
                gResponse.Object = result.Data.Adapt<AvisoLluviaVM>();
                gResponse.Message = "Aviso de lluvia obtenido correctamente";
                return Ok(gResponse);
            }
            catch (Exception ex)
            {
                gResponse.Success = false;
                gResponse.Message = "Ocurrió un problema al obtener el aviso de lluvia.";
                return HandleException(ex, gResponse, nameof(GetAvisoLluvia));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmarLluvia([FromBody] ConfirmarLluviaRequestDto request)
        {
            var gResponse = new GenericResponse<ConfirmarLluviaResultadoVM>();

            if (!TienePermisoNotificaciones())
                return SinPermisos(gResponse);

            try
            {
                var result = await _service.ConfirmarLluviaAsync(request);

                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return MapError(gResponse, result.ErrorCode);
                }

                gResponse.Success = true;
                gResponse.Object = result.Data.Adapt<ConfirmarLluviaResultadoVM>();
                gResponse.Message = "Datos de lluvia confirmados correctamente";
                return Ok(gResponse);
            }
            catch (Exception ex)
            {
                gResponse.Success = false;
                gResponse.Message = "Ocurrió un problema al confirmar los datos de lluvia.";
                return HandleException(ex, gResponse, nameof(ConfirmarLluvia));
            }
        }

        [HttpPost("{id:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarcarLeida(int id)
        {
            var gResponse = new GenericResponse<bool>();

            if (!TienePermisoNotificaciones())
                return SinPermisos(gResponse);

            try
            {
                var result = await _service.MarcarLeidaAsync(id);

                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return MapError(gResponse, result.ErrorCode);
                }

                gResponse.Success = true;
                gResponse.Object = true;
                gResponse.Message = "Aviso marcado como leído correctamente";
                return Ok(gResponse);
            }
            catch (Exception ex)
            {
                gResponse.Success = false;
                gResponse.Message = "Ocurrió un problema al marcar el aviso como leído.";
                return HandleException(ex, gResponse, nameof(MarcarLeida));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarcarLeidaSuscripcion(int id)
        {
            if (!TienePermisoNotificaciones())
                return StatusCode(StatusCodes.Status403Forbidden);

            await _service.MarcarLeidaSuscripcionAsync(id);
            return RedirectToAction("Index", "Home");
        }

        private bool TienePermisoNotificaciones()
        {
            var user = User;
            if (user?.Identity?.IsAuthenticated != true)
                return false;

            var rol = UtilidadService.GetClaimValue<Roles?>(user, ClaimTypes.Role);
            return rol == Roles.Administrador || rol == Roles.SuperAdmin;
        }

        private IActionResult SinPermisos<T>(GenericResponse<T> gResponse)
        {
            gResponse.Success = false;
            gResponse.Message = MensajeSinPermisos;
            return StatusCode(StatusCodes.Status403Forbidden, gResponse);
        }

        private IActionResult MapError<T>(GenericResponse<T> gResponse, string errorCode)
        {
            if (errorCode == "NOT_FOUND")
                return NotFound(gResponse);

            if (errorCode == "DATABASE_ERROR")
                return StatusCode(StatusCodes.Status500InternalServerError, gResponse);

            return BadRequest(gResponse);
        }

        private IActionResult HandleException<T>(Exception ex, GenericResponse<T> gResponse, string endpoint)
        {
            _logger.LogError(ex, "Error en NotificacionController.{Endpoint}: {ErrorMessage}", endpoint, gResponse.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, gResponse);
        }
    }
}
