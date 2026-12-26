using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class AsistenteIAController : Controller
    {
        private static readonly string[] PreguntasEjemplo =
        {
            "¿Cuánto gasté en el lote 3?",
            "Resumen de campaña",
            "¿Qué falta cargar esta campaña?",
            "¿Qué productos tienen stock bajo?",
            "Ventas y margen de la campaña"
        };

        private readonly ILogger<AsistenteIAController> _logger;
        private readonly IAsistenteIAService _service;

        public AsistenteIAController(
            ILogger<AsistenteIAController> logger,
            IAsistenteIAService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
            return View(new AsistenteIAIndexDto
            {
                Habilitado = _service.Habilitado,
                TimeoutSeconds = _service.TimeoutSeconds,
                PreguntasEjemplo = PreguntasEjemplo.ToList()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Consultar([FromBody] ConsultaAsistenteRequest? request)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

            try
            {
                var result = await _service.ConsultarAsync(request ?? new ConsultaAsistenteRequest(), HttpContext.RequestAborted);
                if (!result.Success)
                {
                    return MapError<RespuestaAsistenteDto>(result.ErrorCode, result.ErrorMessage);
                }

                return Ok(new GenericResponse<RespuestaAsistenteDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Consulta respondida."
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo procesar la consulta.", "Consultar");
            }
        }

        private IActionResult MapError<T>(string? errorCode, string message)
        {
            var respuesta = new GenericResponse<T>
            {
                Success = false,
                Message = message
            };

            if (errorCode == "NOT_FOUND")
                return NotFound(respuesta);
            if (errorCode is "DATABASE_ERROR" or "SAVE_FAILED")
                return StatusCode(StatusCodes.Status500InternalServerError, respuesta);
            return BadRequest(respuesta);
        }

        protected UserAuth ValidarAutorizacion(Roles[] rolesPermitidos)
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

        protected IActionResult HandleException(Exception? ex, string errorMessage, string endpoint = "")
        {
            if (ex is UnauthorizedAccessException)
                return RedirectToAction("Login", "Access");

            if (ex is AccessViolationException)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new GenericResponse<object>
                {
                    Success = false,
                    Message = errorMessage
                });
            }

            _logger.LogError(ex, "Error en AsistenteIAController.{Endpoint}: {Message}", endpoint, errorMessage);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
