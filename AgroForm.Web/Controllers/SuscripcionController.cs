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
    /// <summary>
    /// Suscripciones de Mercado Pago de la licencia autenticada y consola de
    /// SuperAdmin. El IdLicencia nunca sale del body: lo resuelve el service
    /// desde IUserContext o el scope de sistema acotado.
    /// </summary>
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class SuscripcionController : Controller
    {
        private readonly ILogger<SuscripcionController> _logger;
        private readonly ISuscripcionMercadoPagoService _service;

        public SuscripcionController(
            ILogger<SuscripcionController> logger,
            ISuscripcionMercadoPagoService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> Estado()
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                var result = await _service.ObtenerEstadoAsync();
                if (!result.Success)
                    return RespuestaError<EstadoSuscripcionDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<EstadoSuscripcionDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Estado de la suscripción obtenido correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el estado de la suscripción.", nameof(Estado));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearCheckout([FromBody] CrearCheckoutSuscripcionRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                if (request == null)
                    return BadRequest(new GenericResponse<CheckoutSuscripcionDto>
                    {
                        Success = false,
                        Message = "Los datos del plan son inválidos."
                    });

                var result = await _service.CrearCheckoutAsync(request);
                if (!result.Success)
                    return RespuestaError<CheckoutSuscripcionDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<CheckoutSuscripcionDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Checkout de la suscripción creado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo iniciar el pago de la suscripción.", nameof(CrearCheckout));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Cancelar([FromBody] AccionSuscripcionRequest? request)
            => EjecutarCambioEstadoAsync(request, cancelar: true);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Pausar([FromBody] AccionSuscripcionRequest? request)
            => EjecutarCambioEstadoAsync(request, cancelar: false);

        [HttpGet]
        public async Task<IActionResult> Listar(
            [FromQuery] int? idLicencia = null,
            [FromQuery] string? estado = null,
            [FromQuery] string? texto = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.SuperAdmin });
                var result = await _service.ListarAsync(idLicencia, estado, texto);
                if (!result.Success)
                    return RespuestaError<SuscripcionMercadoPagoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<SuscripcionMercadoPagoDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<SuscripcionMercadoPagoDto>(),
                    Message = "Suscripciones obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las suscripciones.", nameof(Listar));
            }
        }

        [HttpGet]
        public async Task<IActionResult> Pagos(
            [FromQuery] int? idLicencia = null,
            [FromQuery] int? idSuscripcion = null,
            [FromQuery] string? estado = null,
            [FromQuery] string? texto = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.SuperAdmin });
                var result = await _service.ListarPagosAsync(idLicencia, idSuscripcion, estado, texto);
                if (!result.Success)
                    return RespuestaError<PagoSuscripcionDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<PagoSuscripcionDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<PagoSuscripcionDto>(),
                    Message = "Pagos de suscripción obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los pagos de suscripción.", nameof(Pagos));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reconciliar([FromBody] ReconciliarSuscripcionRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.SuperAdmin });
                if (request == null)
                    return BadRequest(new GenericResponse<ReconciliarSuscripcionDto>
                    {
                        Success = false,
                        Message = "Los datos de conciliación son inválidos."
                    });

                var result = await _service.ReconciliarAsync(request);
                if (!result.Success)
                    return RespuestaError<ReconciliarSuscripcionDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<ReconciliarSuscripcionDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Suscripción conciliada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo conciliar la suscripción.", nameof(Reconciliar));
            }
        }

        private async Task<IActionResult> EjecutarCambioEstadoAsync(AccionSuscripcionRequest? request, bool cancelar)
        {
            var accion = cancelar ? nameof(Cancelar) : nameof(Pausar);
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                if (request == null || request.IdSuscripcion <= 0)
                    return BadRequest(new GenericResponse<SuscripcionMercadoPagoDto>
                    {
                        Success = false,
                        Message = "La suscripción indicada no es válida."
                    });

                var result = cancelar
                    ? await _service.CancelarAsync(request.IdSuscripcion)
                    : await _service.PausarAsync(request.IdSuscripcion);

                if (!result.Success)
                    return RespuestaError<SuscripcionMercadoPagoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<SuscripcionMercadoPagoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = cancelar
                        ? "Suscripción cancelada correctamente."
                        : "Suscripción pausada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex)
            {
                return HandleException(
                    ex,
                    cancelar ? "No se pudo cancelar la suscripción." : "No se pudo pausar la suscripción.",
                    accion);
            }
        }

        private UserAuth ValidarAutorizacion(Roles[] rolesPermitidos)
        {
            if (HttpContext?.User?.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no está autenticado");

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
                _logger.LogError(
                    "Acceso denegado: Usuario {UserName} intentó acceder a {Controller}/{Action}",
                    userName, controller, action);
                throw new AccessViolationException($" * * * * {userName} USUARIO CON PERMISOS INSUFICIENTES * * * * ");
            }

            return userAuth;
        }

        private IActionResult RespuestaError<T>(string errorCode, string message)
        {
            var body = new GenericResponse<T> { Success = false, Message = message };

            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "FORBIDDEN" => StatusCode(StatusCodes.Status403Forbidden, body),
                "NO_LICENSE" => StatusCode(StatusCodes.Status403Forbidden, body),
                "VALIDATION_ERROR" => BadRequest(body),
                "LICENCIA_INACTIVA" => Conflict(body),
                "SUSCRIPCION_ACTIVA" => Conflict(body),
                "CONFIGURATION_ERROR" => StatusCode(StatusCodes.Status503ServiceUnavailable, body),
                "MERCADO_PAGO_ERROR" => StatusCode(StatusCodes.Status502BadGateway, body),
                _ => StatusCode(StatusCodes.Status500InternalServerError, body)
            };
        }

        private IActionResult HandleException(Exception ex, string message, string action)
        {
            _logger.LogError(ex, "Error en SuscripcionController.{Action}", action);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = message
            });
        }
    }
}
