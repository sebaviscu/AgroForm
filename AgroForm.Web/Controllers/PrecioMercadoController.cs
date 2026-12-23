using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class PrecioMercadoController : Controller
    {
        private readonly IPrecioMercadoService _service;
        private readonly ILogger<PrecioMercadoController> _logger;

        public PrecioMercadoController(IPrecioMercadoService service, ILogger<PrecioMercadoController> logger)
        {
            _service = service;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpGet]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public Task<IActionResult> Pizarra([FromQuery] bool forzar = false)
            => EjecutarAsync(() => _service.ObtenerPizarraAsync(forzar && EsAdministrador()), "No se pudieron obtener los precios de pizarra.");

        [HttpGet]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public Task<IActionResult> Historico([FromQuery] int dias = 30, [FromQuery] string? cultivo = null, [FromQuery] bool forzar = false)
            => EjecutarAsync(() => _service.ObtenerHistoricoAsync(dias, cultivo, forzar && EsAdministrador()), "No se pudo obtener el histórico de precios.");

        [HttpGet]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public Task<IActionResult> Dolar([FromQuery] bool forzar = false)
            => EjecutarAsync(() => _service.ObtenerDolarAsync(forzar && EsAdministrador()), "No se pudo obtener la cotización del dólar.");

        [HttpGet]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public Task<IActionResult> FasTeorico([FromQuery] bool forzar = false)
            => EjecutarAsync(() => _service.ObtenerFasTeoricoAsync(forzar && EsAdministrador()), "No se pudo obtener el FAS teórico.");

        [HttpGet]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public Task<IActionResult> Referencia([FromQuery] string? cultivo)
            => EjecutarAsync(() => _service.ObtenerReferenciaAsync(cultivo), "No se pudo obtener el precio de referencia.");

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Actualizar()
        {
            try
            {
                ValidarAdministrador();
                var result = await _service.ActualizarAsync();
                if (!result.Success)
                    return RespuestaError(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<GranosArPizarraDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Precios de mercado actualizados correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar los precios de mercado");
                return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                {
                    Success = false,
                    Message = "No se pudieron actualizar los precios de mercado."
                });
            }
        }

        private async Task<IActionResult> EjecutarAsync<T>(Func<Task<OperationResult<T>>> accion, string mensajeError)
        {
            try
            {
                var result = await accion();
                if (!result.Success)
                    return RespuestaError(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<T>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Datos de mercado obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en PrecioMercadoController: {Mensaje}", mensajeError);
                return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                {
                    Success = false,
                    Message = mensajeError
                });
            }
        }

        private bool EsAdministrador()
        {
            var rol = UtilidadService.GetRol(User);
            return rol == Roles.Administrador || rol == Roles.SuperAdmin;
        }

        private void ValidarAdministrador()
        {
            if (!EsAdministrador())
                throw new AccessViolationException("Se requiere rol Administrador o SuperAdmin.");
        }

        private IActionResult RespuestaError(string? errorCode, string? message)
        {
            var body = new GenericResponse<object>
            {
                Success = false,
                Message = message ?? "No se pudieron obtener los datos de mercado."
            };

            return errorCode switch
            {
                "VALIDATION_ERROR" => BadRequest(body),
                "NOT_FOUND" => NotFound(body),
                "GRANOS_AR_DESHABILITADO" => StatusCode(StatusCodes.Status503ServiceUnavailable, body),
                "RATE_LIMIT" or "TIMEOUT" or "GRANOS_AR_ERROR" => StatusCode(StatusCodes.Status502BadGateway, body),
                _ => StatusCode(StatusCodes.Status500InternalServerError, body)
            };
        }
    }
}
