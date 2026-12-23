using System.Text;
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
    public class SuperAdminPanelController : Controller
    {
        private readonly ISuperAdminPanelService _service;
        private readonly ILogger<SuperAdminPanelController> _logger;

        public SuperAdminPanelController(ISuperAdminPanelService service, ILogger<SuperAdminPanelController> logger)
        {
            _service = service;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarSuperAdmin();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Dashboard()
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ObtenerDashboardAsync();
                if (!result.Success)
                    return RespuestaError<AdminDashboardDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminDashboardDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Dashboard obtenido correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudo obtener el dashboard.", nameof(Dashboard)); }
        }

        [HttpGet]
        public async Task<IActionResult> Clientes(
            [FromQuery] string? estado = null,
            [FromQuery] string? plan = null,
            [FromQuery] string? riesgo = null,
            [FromQuery] string? texto = null)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ObtenerClientesAsync(estado, plan, riesgo, texto);
                if (!result.Success)
                    return RespuestaError<AdminClienteDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminClienteDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<AdminClienteDto>(),
                    Message = "Licencias obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudieron obtener las licencias.", nameof(Clientes)); }
        }

        [HttpGet]
        public async Task<IActionResult> Nuevas([FromQuery] int dias = 30)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ObtenerNuevasAsync(dias);
                if (!result.Success)
                    return RespuestaError<AdminNuevasDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminNuevasDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Altas recientes obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudieron obtener las altas recientes.", nameof(Nuevas)); }
        }

        [HttpGet]
        public async Task<IActionResult> Riesgo()
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ObtenerRiesgoAsync();
                if (!result.Success)
                    return RespuestaError<AdminRiesgoItemDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminRiesgoItemDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<AdminRiesgoItemDto>(),
                    Message = "Riesgo de licencias obtenido correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudo obtener el riesgo de licencias.", nameof(Riesgo)); }
        }

        [HttpGet]
        public async Task<IActionResult> Metricas([FromQuery] int meses = 12)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ObtenerMetricasAsync(meses);
                if (!result.Success)
                    return RespuestaError<AdminMetricasDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminMetricasDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Métricas obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudieron obtener las métricas.", nameof(Metricas)); }
        }

        [HttpGet]
        public async Task<IActionResult> ExportarMetricas([FromQuery] int meses = 12)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ExportarMetricasCsvAsync(meses);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                return File(Encoding.UTF8.GetBytes(result.Data!), "text/csv; charset=utf-8", "metricas-superadmin.csv");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudieron exportar las métricas.", nameof(ExportarMetricas)); }
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> Ficha(int id)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ObtenerFichaAsync(id);
                if (!result.Success)
                    return RespuestaError<AdminFichaDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminFichaDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Ficha de licencia obtenida correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudo obtener la ficha de la licencia.", nameof(Ficha)); }
        }

        [HttpGet("{idLicencia:int}")]
        public async Task<IActionResult> Notas(int idLicencia)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ListarNotasAsync(idLicencia);
                if (!result.Success)
                    return RespuestaError<AdminNotaDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminNotaDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<AdminNotaDto>(),
                    Message = "Notas obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudieron obtener las notas.", nameof(Notas)); }
        }

        [HttpGet]
        public async Task<IActionResult> EventosWebhook([FromQuery] string? estado = null, [FromQuery] string? texto = null)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.ObtenerEventosWebhookAsync(estado, texto);
                if (!result.Success)
                    return RespuestaError<AdminEventoWebhookDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminEventoWebhookDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<AdminEventoWebhookDto>(),
                    Message = "Eventos de webhook obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudieron obtener los eventos de webhook.", nameof(EventosWebhook)); }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearNota([FromBody] CrearNotaAdminRequest? request)
        {
            try
            {
                ValidarSuperAdmin();
                if (request == null)
                    return BadRequest(new GenericResponse<AdminNotaDto>
                    {
                        Success = false,
                        Message = "Los datos de la nota son inválidos."
                    });

                var result = await _service.CrearNotaAsync(request.IdLicencia, request.Contenido, request.Importante);
                if (!result.Success)
                    return RespuestaError<AdminNotaDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<AdminNotaDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Nota creada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudo crear la nota.", nameof(CrearNota)); }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExtenderPrueba([FromBody] ExtenderPruebaRequest? request)
        {
            try
            {
                ValidarSuperAdmin();
                if (request == null)
                    return BadRequest(new GenericResponse<object> { Success = false, Message = "Los datos son inválidos." });

                var result = await _service.ExtenderPruebaAsync(request.IdLicencia, request.Dias);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<object> { Success = true, Message = "Prueba extendida correctamente." });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex) { return HandleException(ex, "No se pudo extender la prueba.", nameof(ExtenderPrueba)); }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Suspender([FromBody] AdminAccionLicenciaRequest? request)
            => EjecutarAccionLicenciaAsync(request, suspender: true);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Reactivar([FromBody] AdminAccionLicenciaRequest? request)
            => EjecutarAccionLicenciaAsync(request, suspender: false);

        private async Task<IActionResult> EjecutarAccionLicenciaAsync(AdminAccionLicenciaRequest? request, bool suspender)
        {
            var accion = suspender ? nameof(Suspender) : nameof(Reactivar);
            try
            {
                ValidarSuperAdmin();
                if (request == null)
                    return BadRequest(new GenericResponse<object> { Success = false, Message = "Los datos son inválidos." });

                var result = suspender
                    ? await _service.SuspenderAsync(request.IdLicencia, request.Motivo)
                    : await _service.ReactivarAsync(request.IdLicencia, request.Motivo);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<object>
                {
                    Success = true,
                    Message = suspender ? "Licencia suspendida correctamente." : "Licencia reactivada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(
                    ex,
                    suspender ? "No se pudo suspender la licencia." : "No se pudo reactivar la licencia.",
                    accion);
            }
        }

        private void ValidarSuperAdmin()
        {
            var rol = UtilidadService.GetRol(User);
            if (rol != Roles.SuperAdmin)
                throw new AccessViolationException("Solo un SuperAdmin puede acceder al panel de administración.");
        }

        private IActionResult RespuestaError<T>(string? errorCode, string? message)
        {
            var body = new GenericResponse<T> { Success = false, Message = message ?? "Error en el panel SuperAdmin." };
            return errorCode switch
            {
                "FORBIDDEN" => StatusCode(StatusCodes.Status403Forbidden, body),
                "NOT_FOUND" => NotFound(body),
                "VALIDATION_ERROR" => BadRequest(body),
                _ => StatusCode(StatusCodes.Status500InternalServerError, body)
            };
        }

        private IActionResult HandleException(Exception ex, string message, string action)
        {
            if (ex is UnauthorizedAccessException)
                return RedirectToAction("Login", "Access");

            _logger.LogError(ex, "Error en SuperAdminPanelController.{Action}", action);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = message
            });
        }
    }
}
