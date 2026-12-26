using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class AlertasController : Controller
    {
        private readonly ILogger<AlertasController> _logger;
        private readonly IAlertasService _service;
        private readonly IConfiguration _configuration;

        public AlertasController(
            ILogger<AlertasController> logger,
            IAlertasService service,
            IConfiguration configuration)
        {
            _logger = logger;
            _service = service;
            _configuration = configuration;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(Roles.Administrador, Roles.Operador);
            ViewBag.VapidPublicKey = (_configuration["WebPush:PublicKey"] ?? string.Empty).Trim();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetReglas()
        {
            ValidarAutorizacion(Roles.Administrador, Roles.Operador);
            try
            {
                var result = await _service.ListarReglasAsync();
                if (!result.Success)
                    return Error<ReglaAlertaDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<ReglaAlertaDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Reglas de alerta obtenidas correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las reglas de alerta.", nameof(GetReglas));
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetOpciones()
        {
            ValidarAutorizacion(Roles.Administrador, Roles.Operador);
            try
            {
                var result = await _service.ObtenerOpcionesAsync();
                if (!result.Success)
                    return Error<OpcionesAlertasDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<OpcionesAlertasDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Opciones de alertas obtenidas correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las opciones de alertas.", nameof(GetOpciones));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GuardarRegla([FromBody] ReglaAlertaRequest? request)
        {
            ValidarAutorizacion(Roles.Administrador);
            if (request == null)
                return BadRequest(new GenericResponse<ReglaAlertaDto>
                {
                    Success = false,
                    Message = "Los datos de la regla son inválidos."
                });

            try
            {
                var result = request.Id > 0
                    ? await _service.ActualizarReglaAsync(request.Id, request)
                    : await _service.CrearReglaAsync(request);

                if (!result.Success)
                    return Error<ReglaAlertaDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<ReglaAlertaDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = request.Id > 0
                        ? "Regla de alerta actualizada correctamente."
                        : "Regla de alerta creada correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo guardar la regla de alerta.", nameof(GuardarRegla));
            }
        }

        [HttpDelete("{id:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarRegla(int id)
        {
            ValidarAutorizacion(Roles.Administrador);
            try
            {
                var result = await _service.EliminarReglaAsync(id);
                if (!result.Success)
                    return Error<bool>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<bool>
                {
                    Success = true,
                    Object = true,
                    Message = "Regla de alerta eliminada correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo eliminar la regla de alerta.", nameof(EliminarRegla));
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetPreferencias()
        {
            ValidarAutorizacion(Roles.Administrador, Roles.Operador);
            try
            {
                var result = await _service.ListarPreferenciasAsync();
                if (!result.Success)
                    return Error<PreferenciaAlertaDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<PreferenciaAlertaDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Preferencias de alertas obtenidas correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las preferencias de alertas.", nameof(GetPreferencias));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GuardarPreferencia([FromBody] PreferenciaAlertaRequest? request)
        {
            ValidarAutorizacion(Roles.Administrador, Roles.Operador);
            if (request == null)
                return BadRequest(new GenericResponse<PreferenciaAlertaDto>
                {
                    Success = false,
                    Message = "Los datos de la preferencia son inválidos."
                });

            try
            {
                var result = await _service.GuardarPreferenciaAsync(request);
                if (!result.Success)
                    return Error<PreferenciaAlertaDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<PreferenciaAlertaDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Preferencia de alerta guardada correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo guardar la preferencia de alerta.", nameof(GuardarPreferencia));
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetHistorial([FromQuery] int? idRegla = null)
        {
            ValidarAutorizacion(Roles.Administrador, Roles.Operador);
            try
            {
                var result = await _service.ListarHistorialAsync(idRegla);
                if (!result.Success)
                    return Error<AlertaEnviadaDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<AlertaEnviadaDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Historial de alertas obtenido correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el historial de alertas.", nameof(GetHistorial));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EvaluarAhora()
        {
            ValidarAutorizacion(Roles.Administrador);
            try
            {
                var result = await _service.EvaluarMiLicenciaAsync();
                if (!result.Success)
                    return Error<ResultadoEvaluacionAlertasDto>(result.ErrorCode, result.ErrorMessage);

                var data = result.Data ?? new ResultadoEvaluacionAlertasDto();
                return Ok(new GenericResponse<ResultadoEvaluacionAlertasDto>
                {
                    Success = true,
                    Object = data,
                    Message = $"Evaluación completada: {data.AlertasEnviadas} alerta(s) enviada(s) en {data.ReglasEvaluadas} regla(s)."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron evaluar las alertas.", nameof(EvaluarAhora));
            }
        }

        private void ValidarAutorizacion(params Roles[] rolesPermitidos)
        {
            if (User?.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no está autenticado.");

            var rol = UtilidadService.GetRol(User);
            if (rol == Roles.SuperAdmin || (rol.HasValue && rolesPermitidos.Contains(rol.Value)))
                return;

            var userName = User.FindFirst(ClaimTypes.Name)?.Value ?? string.Empty;
            _logger.LogError("Acceso denegado: Usuario {UserName} intentó acceder a {Controller}/{Action}",
                userName, nameof(AlertasController), ControllerContext?.ActionDescriptor?.ActionName ?? "desconocida");
            throw new AccessViolationException(" * * * * USUARIO CON PERMISOS INSUFICIENTES * * * * ");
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
            _logger.LogError(ex, "Error en AlertasController.{Endpoint}: {Mensaje}", endpoint, mensaje);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = mensaje
            });
        }
    }
}
