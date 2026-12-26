using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class WhatsAppController : Controller
    {
        private readonly ILogger<WhatsAppController> _logger;
        private readonly IWhatsAppService _service;

        public WhatsAppController(ILogger<WhatsAppController> logger, IWhatsAppService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Estado()
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.ObtenerEstadoAsync();
                return Responder(result, "Estado de WhatsApp obtenido correctamente.");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el estado de WhatsApp.", "Estado");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerarCodigo([FromBody] GenerarCodigoRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.GenerarCodigoAsync(request?.Telefono);
                return Responder(result, "Código de verificación generado.");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo generar el código de verificación.", "GenerarCodigo");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Vincular([FromBody] GenerarCodigoRequest? request)
            => GenerarCodigo(request);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Verificar([FromBody] VerificarCodigoRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.VerificarCodigoAsync(request?.Telefono, request?.Codigo);
                return Responder(result, "Teléfono vinculado correctamente.");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo verificar el código.", "Verificar");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Desvincular([FromBody] DesvincularRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.DesvincularAsync(request?.Id, request?.Telefono);
                if (!result.Success)
                {
                    return FailureResponse(result.ErrorMessage, result.ErrorCode, new GenericResponse<bool>());
                }

                return Ok(new GenericResponse<bool>
                {
                    Success = true,
                    Object = true,
                    Message = "Teléfono desvinculado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo desvincular el teléfono.", "Desvincular");
            }
        }

        private IActionResult Responder<T>(OperationResult<T> result, string okMessage)
        {
            if (!result.Success)
                return FailureResponse(result.ErrorMessage, result.ErrorCode, new GenericResponse<T>());

            return Ok(new GenericResponse<T>
            {
                Success = true,
                Object = result.Data,
                Message = okMessage
            });
        }

        private IActionResult FailureResponse<T>(string message, string errorCode, GenericResponse<T> response)
        {
            response.Success = false;
            response.Message = message;
            return errorCode == "NOT_FOUND"
                ? NotFound(response)
                : BadRequest(response);
        }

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

            if (ex is AccessViolationException)
                return StatusCode(StatusCodes.Status403Forbidden, new GenericResponse<object>
                {
                    Success = false,
                    Message = errorMessage
                });

            _logger.LogError(ex, "Error en WhatsAppController.{Endpoint}: {Message}", endpoint, errorMessage);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
