using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    /// <summary>
    /// Fotos opcionales de operaciones offline (labores y gastos).
    /// Todas las acciones exigen usuario autenticado con rol Administrador
    /// (la PWA offline es administrativa) y aplican CSRF por el filtro
    /// global AutoValidateAntiforgeryToken.
    /// </summary>
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class AdjuntoController : Controller
    {
        private readonly ILogger<AdjuntoController> _logger;
        private readonly IAdjuntoOperacionService _adjuntoService;

        public AdjuntoController(ILogger<AdjuntoController> logger, IAdjuntoOperacionService adjuntoService)
        {
            _logger = logger;
            _adjuntoService = adjuntoService;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(AdjuntoOperacionService.LimiteBytesSolicitud)]
        [RequestFormLimits(MultipartBodyLengthLimit = AdjuntoOperacionService.LimiteBytesSolicitud)]
        public async Task<IActionResult> Subir(
            [FromForm] IFormFile? archivo,
            [FromForm] string? tipo,
            [FromForm] int idEntidad,
            [FromForm] string? archivoNombre = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (archivo == null || archivo.Length <= 0)
                {
                    return BadRequest(new GenericResponse<AdjuntoOperacionDto>
                    {
                        Success = false,
                        Message = "Seleccioná una foto para adjuntar."
                    });
                }

                var nombreArchivo = !string.IsNullOrWhiteSpace(archivoNombre)
                    ? archivoNombre!
                    : archivo.FileName ?? string.Empty;

                using var stream = archivo.OpenReadStream();
                var resultado = await _adjuntoService.SubirAsync(
                    tipo ?? string.Empty,
                    idEntidad,
                    nombreArchivo,
                    archivo.ContentType ?? string.Empty,
                    stream,
                    archivo.Length,
                    HttpContext.RequestAborted);

                var gResponse = new GenericResponse<AdjuntoOperacionDto>();
                if (!resultado.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = resultado.ErrorMessage;
                    return resultado.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : EsErrorTransitorio(resultado.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = resultado.Data;
                gResponse.Message = "Foto adjuntada correctamente.";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo adjuntar la foto.", "Subir");
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> Descargar(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var resultado = await _adjuntoService.DescargarAsync(id, HttpContext.RequestAborted);
                if (!resultado.Success)
                {
                    var gResponse = new GenericResponse<object>
                    {
                        Success = false,
                        Message = resultado.ErrorMessage
                    };
                    return resultado.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : EsErrorTransitorio(resultado.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                }

                Response.Headers["Cache-Control"] = "private, no-store";
                Response.Headers["Pragma"] = "no-cache";
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                return File(resultado.Data.Contenido, resultado.Data.ContentType, resultado.Data.NombreArchivo);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo descargar la foto.", "Descargar");
            }
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerPorOperacion(string tipo, int idEntidad)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var resultado = await _adjuntoService.ObtenerPorOperacionAsync(
                    tipo, idEntidad, HttpContext.RequestAborted);

                var gResponse = new GenericResponse<AdjuntoOperacionDto>();
                if (!resultado.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = resultado.ErrorMessage;
                    return resultado.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : EsErrorTransitorio(resultado.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                }

                if (resultado.Data == null)
                {
                    gResponse.Success = false;
                    gResponse.Message = "No se encontró una foto para la operación.";
                    return NotFound(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = resultado.Data;
                gResponse.Message = "Foto encontrada.";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener la foto.", "ObtenerPorOperacion");
            }
        }

        [HttpDelete]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var resultado = await _adjuntoService.EliminarAsync(id, HttpContext.RequestAborted);
                var gResponse = new GenericResponse<int>();
                if (!resultado.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = resultado.ErrorMessage;
                    return resultado.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : EsErrorTransitorio(resultado.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Message = "Foto eliminada correctamente.";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo eliminar la foto.", "Eliminar");
            }
        }

        private static bool EsErrorTransitorio(string? errorCode)
            => errorCode is "DATABASE_ERROR" or "SAVE_FAILED" or "TIMEOUT" or "TRANSIENT_ERROR"
                or "CONCURRENCY_ERROR";

        private UserAuth ValidarAutorizacion(Roles[] rolesPermitidos)
        {
            if (HttpContext?.User?.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no esta autenticado");

            var claimUser = HttpContext.User;
            var userName = UtilidadService.GetClaimValue<string>(claimUser, ClaimTypes.Name) ?? string.Empty;
            var rol = UtilidadService.GetClaimValue<Roles?>(claimUser, ClaimTypes.Role);

            var userAuth = new UserAuth
            {
                UserName = userName,
                IdLicencia = UtilidadService.GetClaimValue<int?>(claimUser, "Licencia"),
                IdCampaña = UtilidadService.GetClaimValue<int?>(claimUser, "Campania"),
                IdUsuario = UtilidadService.GetClaimValue<int>(claimUser, ClaimTypes.NameIdentifier),
                IdRol = rol,
                Moneda = UtilidadService.GetClaimValue<Monedas>(claimUser, "Moneda")
            };

            userAuth.Result = rol == Roles.SuperAdmin
                || (rol.HasValue && rolesPermitidos.Contains(rol.Value));

            if (!userAuth.Result)
            {
                var controller = ControllerContext.ActionDescriptor.ControllerName;
                var action = ControllerContext.ActionDescriptor.ActionName;
                var fullUrl = HttpContext.Request.Path + HttpContext.Request.QueryString;

                _logger.LogError(
                    "Acceso denegado: Usuario {UserName} intento acceder a {Controller}/{Action} ({Url})",
                    userName, controller, action, fullUrl);

                throw new AccessViolationException(
                    $" * * * * {userName} USUARIO CON PERMISOS INSUFICIENTES * * * * ");
            }

            return userAuth;
        }

        private IActionResult HandleException(Exception? ex, string errorMessage, string endpoint = "")
        {
            if (ex is UnauthorizedAccessException)
                return RedirectToAction("Login", "Access");

            _logger.LogError(ex, "Error en AdjuntoController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
