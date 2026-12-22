using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    /// <summary>
    /// Administración de API keys por licencia. Todas las acciones son sólo
    /// para SuperAdmin; la clave en texto plano se devuelve únicamente al
    /// crearla o rotarla y nunca se vuelve a exponer.
    /// </summary>
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class ApiKeyController : Controller
    {
        private readonly ILogger<ApiKeyController> _logger;
        private readonly IApiKeyService _service;

        public ApiKeyController(ILogger<ApiKeyController> logger, IApiKeyService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> Listar([FromQuery] int idLicencia)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ListarAsync(idLicencia);
                if (!result.Success)
                    return RespuestaError<ApiKeyLicenciaDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<ApiKeyLicenciaDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<ApiKeyLicenciaDto>(),
                    Message = "API keys obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las API keys.", nameof(Listar));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear([FromBody] CrearApiKeyLicenciaRequest? request)
        {
            try
            {
                ValidarSuperAdmin();
                if (request == null)
                    return BadRequest(new GenericResponse<ApiKeyLicenciaCreadaDto>
                    {
                        Success = false,
                        Message = "Los datos de la API key son inválidos."
                    });

                var result = await _service.CrearAsync(
                    request.IdLicencia,
                    request.Nombre,
                    request.FechaExpiracion);

                if (!result.Success)
                    return RespuestaError<ApiKeyLicenciaCreadaDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<ApiKeyLicenciaCreadaDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "API key creada. Guardala ahora: no se volverá a mostrar."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear la API key.", nameof(Crear));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Revocar([FromBody] RevocarApiKeyLicenciaRequest? request)
        {
            try
            {
                ValidarSuperAdmin();
                if (request == null || request.Id <= 0)
                    return BadRequest(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "La API key indicada no es válida."
                    });

                var result = await _service.RevocarAsync(request.Id, request.Motivo);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<object>
                {
                    Success = true,
                    Message = "API key revocada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo revocar la API key.", nameof(Revocar));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Rotar([FromBody] RotarApiKeyLicenciaRequest? request)
        {
            try
            {
                ValidarSuperAdmin();
                if (request == null || request.Id <= 0)
                    return BadRequest(new GenericResponse<ApiKeyLicenciaCreadaDto>
                    {
                        Success = false,
                        Message = "La API key indicada no es válida."
                    });

                var result = await _service.RotarAsync(request.Id);
                if (!result.Success)
                    return RespuestaError<ApiKeyLicenciaCreadaDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<ApiKeyLicenciaCreadaDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "API key rotada. Guardá la nueva clave: no se volverá a mostrar."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo rotar la API key.", nameof(Rotar));
            }
        }

        private void ValidarSuperAdmin()
        {
            if (HttpContext?.User?.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no está autenticado");

            var rol = UtilidadService.GetClaimValue<Roles?>(HttpContext.User, ClaimTypes.Role);
            if (rol == Roles.SuperAdmin)
                return;

            var userName = HttpContext.User.Identity.Name ?? "desconocido";
            _logger.LogError(
                "Acceso denegado: Usuario {UserName} intentó acceder a {Path}",
                userName,
                HttpContext.Request.Path);
            throw new AccessViolationException($"{userName} USUARIO CON PERMISOS INSUFICIENTES");
        }

        private IActionResult RespuestaError<T>(string errorCode, string message)
        {
            var body = new GenericResponse<T> { Success = false, Message = message };

            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "FORBIDDEN" => StatusCode(StatusCodes.Status403Forbidden, body),
                "VALIDATION_ERROR" => BadRequest(body),
                "API_KEY_REVOKED" => Conflict(body),
                "API_KEY_EXPIRED" => Conflict(body),
                "LICENCIA_INACTIVA" => Conflict(body),
                _ => StatusCode(StatusCodes.Status500InternalServerError, body)
            };
        }

        private IActionResult HandleException(Exception ex, string message, string action)
        {
            _logger.LogError(ex, "Error en ApiKeyController.{Action}: {Message}", action, message);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = message
            });
        }
    }
}
