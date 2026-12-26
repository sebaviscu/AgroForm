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
    public class CapturaController : Controller
    {
        private readonly ILogger<CapturaController> _logger;
        private readonly ICapturaService _service;
        private readonly IWhatsAppService _whatsAppService;

        public CapturaController(
            ILogger<CapturaController> logger,
            ICapturaService service,
            IWhatsAppService whatsAppService)
        {
            _logger = logger;
            _service = service;
            _whatsAppService = whatsAppService;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Listar(int? estado = null, int? tipoMensaje = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                EstadoCaptura? estadoFiltro = estado.HasValue && Enum.IsDefined(typeof(EstadoCaptura), estado.Value)
                    ? (EstadoCaptura)estado.Value
                    : null;
                TipoMensajeCaptura? tipoFiltro = tipoMensaje.HasValue && Enum.IsDefined(typeof(TipoMensajeCaptura), tipoMensaje.Value)
                    ? (TipoMensajeCaptura)tipoMensaje.Value
                    : null;

                var result = await _service.ListarAsync(estadoFiltro, tipoFiltro);
                if (!result.Success)
                    return BadRequest(new GenericResponse<CapturaEntranteDto>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });

                return Ok(new GenericResponse<CapturaEntranteDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Capturas obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las capturas.", "Listar");
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> Obtener(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.ObtenerDetalleAsync(id);
                return Responder(result, "Captura obtenida correctamente.");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener la captura.", "Obtener");
            }
        }

        [HttpPost("{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmar(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.ConfirmarAsync(id);
                if (!result.Success)
                {
                    return FailureResponse(
                        result.ErrorMessage,
                        result.ErrorCode,
                        new GenericResponse<int>());
                }

                return Ok(new GenericResponse<int>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Captura confirmada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo confirmar la captura.", "Confirmar");
            }
        }

        [HttpPut("{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(int id, [FromBody] BorradorCapturaDto? borrador)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.EditarAsync(id, borrador);
                return Responder(result, "Captura actualizada correctamente.");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo editar la captura.", "Editar");
            }
        }

        [HttpPost("{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _service.CancelarAsync(id);
                if (!result.Success)
                {
                    return FailureResponse(
                        result.ErrorMessage,
                        result.ErrorCode,
                        new GenericResponse<bool>());
                }

                return Ok(new GenericResponse<bool>
                {
                    Success = true,
                    Object = true,
                    Message = "Captura cancelada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo cancelar la captura.", "Cancelar");
            }
        }

        [HttpPost("{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reintentar(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                var result = await _whatsAppService.ReintentarExtraccionAsync(id);
                return Responder(result, "Extracción reintentada correctamente.");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo reintentar la extracción.", "Reintentar");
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

            if (errorCode == "NOT_FOUND")
                return NotFound(response);

            if (errorCode is "DATABASE_ERROR" or "SAVE_FAILED" or "EXTRACTION_ERROR")
                return StatusCode(StatusCodes.Status500InternalServerError, response);

            return BadRequest(response);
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

            _logger.LogError(ex, "Error en CapturaController.{Endpoint}: {Message}", endpoint, errorMessage);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
