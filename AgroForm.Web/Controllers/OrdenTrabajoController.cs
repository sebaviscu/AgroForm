using System.Security.Claims;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class OrdenTrabajoController : Controller
    {
        private readonly ILogger<OrdenTrabajoController> _logger;
        private readonly IOrdenTrabajoService _service;
        private readonly IOrdenTrabajoAdjuntoService _adjuntoService;

        public OrdenTrabajoController(
            ILogger<OrdenTrabajoController> logger,
            IOrdenTrabajoService service,
            IOrdenTrabajoAdjuntoService adjuntoService)
        {
            _logger = logger;
            _service = service;
            _adjuntoService = adjuntoService;
        }

        [HttpGet]
        public IActionResult Index()
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
                return View();
            }
            catch (AccessViolationException) { throw; }
            catch (UnauthorizedAccessException)
            {
                return RedirectToAction("Login", "Access");
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo abrir el listado de órdenes de trabajo.", nameof(Index));
            }
        }

        [HttpGet]
        public async Task<IActionResult> Listar()
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var result = await _service.ListarAsync();
                if (!result.Success)
                    return RespuestaError<OrdenTrabajoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<OrdenTrabajoDto>(),
                    Message = "Órdenes de trabajo obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron listar las órdenes de trabajo.", nameof(Listar));
            }
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> Obtener(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var result = await _service.ObtenerAsync(id);
                if (!result.Success)
                    return RespuestaError<OrdenTrabajoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Orden de trabajo encontrada."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener la orden de trabajo.", nameof(Obtener));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear([FromBody] OrdenTrabajoInputDto? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                if (request == null)
                    return BadRequest(new GenericResponse<OrdenTrabajoDto>
                    {
                        Success = false,
                        Message = "Los datos de la orden de trabajo son inválidos."
                    });

                var result = await _service.CrearAsync(request);
                if (!result.Success)
                    return RespuestaError<OrdenTrabajoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Orden de trabajo creada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear la orden de trabajo.", nameof(Crear));
            }
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar([FromBody] OrdenTrabajoInputDto? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                if (request == null)
                    return BadRequest(new GenericResponse<OrdenTrabajoDto>
                    {
                        Success = false,
                        Message = "Los datos de la orden de trabajo son inválidos."
                    });

                var result = await _service.EditarAsync(request);
                if (!result.Success)
                    return RespuestaError<OrdenTrabajoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Orden de trabajo actualizada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo actualizar la orden de trabajo.", nameof(Editar));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Enviar([FromBody] OrdenTrabajoAccionRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                if (request == null)
                    return BadRequest(new GenericResponse<OrdenTrabajoDto>
                    {
                        Success = false,
                        Message = "Los datos de la orden de trabajo son inválidos."
                    });

                var result = await _service.EnviarAsync(request.Id);
                if (!result.Success)
                    return RespuestaError<OrdenTrabajoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Orden de trabajo enviada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo enviar la orden de trabajo.", nameof(Enviar));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar([FromBody] OrdenTrabajoAccionRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                if (request == null)
                    return BadRequest(new GenericResponse<OrdenTrabajoDto>
                    {
                        Success = false,
                        Message = "Los datos de la orden de trabajo son inválidos."
                    });

                var result = await _service.CancelarAsync(request.Id);
                if (!result.Success)
                    return RespuestaError<OrdenTrabajoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Orden de trabajo cancelada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo cancelar la orden de trabajo.", nameof(Cancelar));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearEnlace([FromBody] CrearEnlaceOrdenTrabajoRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                if (request == null)
                    return BadRequest(new GenericResponse<CrearEnlaceOrdenTrabajoDto>
                    {
                        Success = false,
                        Message = "Los datos del enlace son inválidos."
                    });

                var result = await _service.CrearEnlaceAsync(
                    request.IdOrdenTrabajo,
                    request.PermiteConfirmar,
                    request.DiasVigencia);
                if (!result.Success)
                    return RespuestaError<CrearEnlaceOrdenTrabajoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<CrearEnlaceOrdenTrabajoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Enlace de la orden de trabajo creado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear el enlace de la orden de trabajo.", nameof(CrearEnlace));
            }
        }

        [HttpGet]
        public async Task<IActionResult> ListarEnlaces(int idOrden)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var result = await _service.ListarEnlacesAsync(idOrden);
                if (!result.Success)
                    return RespuestaError<EnlaceOrdenTrabajoItemDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<EnlaceOrdenTrabajoItemDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<EnlaceOrdenTrabajoItemDto>(),
                    Message = "Enlaces de la orden obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron listar los enlaces de la orden.", nameof(ListarEnlaces));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RevocarEnlace([FromBody] RevocarEnlaceOrdenTrabajoRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                if (request == null)
                    return BadRequest(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Los datos del enlace son inválidos."
                    });

                var result = await _service.RevocarEnlaceAsync(request.Id);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<object>
                {
                    Success = true,
                    Message = "Enlace revocado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo revocar el enlace de la orden.", nameof(RevocarEnlace));
            }
        }

        [HttpGet]
        public async Task<IActionResult> ExportarTrazabilidad()
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var result = await _service.ExportarTrazabilidadCsvAsync();
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                return File(
                    Encoding.UTF8.GetBytes(result.Data!),
                    "text/csv; charset=utf-8",
                    "trazabilidad-aplicaciones-senasa.csv");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo exportar la trazabilidad de aplicaciones.", nameof(ExportarTrazabilidad));
            }
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> Pdf(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var result = await _service.GenerarPdfAsync(id);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
                return File(result.Data!, "application/pdf", $"orden-trabajo-{id}.pdf");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo generar el PDF de la orden de trabajo.", nameof(Pdf));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(OrdenTrabajoAdjuntoService.LimiteBytesSolicitud)]
        [RequestFormLimits(MultipartBodyLengthLimit = OrdenTrabajoAdjuntoService.LimiteBytesSolicitud)]
        public async Task<IActionResult> SubirAdjunto(
            [FromForm] IFormFile? archivo,
            [FromForm] int idOrdenTrabajo,
            [FromForm] string? tipo)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                if (archivo == null || archivo.Length <= 0)
                {
                    return BadRequest(new GenericResponse<OrdenTrabajoAdjuntoDto>
                    {
                        Success = false,
                        Message = "Seleccioná un archivo para adjuntar."
                    });
                }

                using var stream = archivo.OpenReadStream();
                var resultado = await _adjuntoService.SubirAsync(
                    idOrdenTrabajo,
                    tipo ?? string.Empty,
                    archivo.FileName ?? string.Empty,
                    archivo.ContentType ?? string.Empty,
                    stream,
                    archivo.Length,
                    HttpContext?.RequestAborted ?? CancellationToken.None);

                if (!resultado.Success)
                    return RespuestaErrorAdjunto<OrdenTrabajoAdjuntoDto>(resultado.ErrorCode, resultado.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoAdjuntoDto>
                {
                    Success = true,
                    Object = resultado.Data,
                    Message = "Adjunto subido correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo adjuntar el archivo.", nameof(SubirAdjunto));
            }
        }

        [HttpGet("{idOrden:int}")]
        public async Task<IActionResult> ListarAdjuntos(int idOrden)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var result = await _adjuntoService.ListarAsync(
                    idOrden, HttpContext?.RequestAborted ?? CancellationToken.None);
                if (!result.Success)
                    return RespuestaErrorAdjunto<OrdenTrabajoAdjuntoDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<OrdenTrabajoAdjuntoDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<OrdenTrabajoAdjuntoDto>(),
                    Message = "Adjuntos de la orden obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron listar los adjuntos de la orden.", nameof(ListarAdjuntos));
            }
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> DescargarAdjunto(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var resultado = await _adjuntoService.DescargarAsync(
                    id, HttpContext?.RequestAborted ?? CancellationToken.None);
                if (!resultado.Success)
                    return RespuestaErrorAdjunto<object>(resultado.ErrorCode, resultado.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                Response.Headers["Pragma"] = "no-cache";
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
                return File(resultado.Data!.Contenido, resultado.Data.ContentType, resultado.Data.NombreArchivo);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo descargar el adjunto.", nameof(DescargarAdjunto));
            }
        }

        [HttpDelete("{id:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarAdjunto(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

                var resultado = await _adjuntoService.EliminarAsync(
                    id, HttpContext?.RequestAborted ?? CancellationToken.None);
                if (!resultado.Success)
                    return RespuestaErrorAdjunto<int>(resultado.ErrorCode, resultado.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<int>
                {
                    Success = true,
                    Object = id,
                    Message = "Adjunto eliminado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo eliminar el adjunto.", nameof(EliminarAdjunto));
            }
        }

        [AllowAnonymous]
        [HttpGet("{token}")]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public async Task<IActionResult> Ver(string? token)
        {
            AplicarHeadersSinCache();

            try
            {
                var result = await _service.ObtenerPublicoAsync(token);
                if (!result.Success)
                {
                    if (result.ErrorCode == "NOT_FOUND")
                        return NotFound();

                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "No se pudo cargar la orden de trabajo."
                    });
                }

                return View(result.Data);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo cargar la orden de trabajo.", nameof(Ver));
            }
        }

        [AllowAnonymous]
        [HttpPost("{token}")]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public async Task<IActionResult> Confirmar(string? token, [FromBody] ConfirmarOrdenTrabajoRequest? request)
        {
            AplicarHeadersSinCache();

            try
            {
                var result = await _service.ConfirmarAsync(token, request);
                if (!result.Success)
                {
                    if (result.ErrorCode == "NOT_FOUND")
                        return NotFound(new GenericResponse<ConfirmarOrdenTrabajoDto>
                        {
                            Success = false,
                            Message = result.ErrorMessage
                        });

                    if (result.ErrorCode == "VALIDATION_ERROR")
                        return BadRequest(new GenericResponse<ConfirmarOrdenTrabajoDto>
                        {
                            Success = false,
                            Message = result.ErrorMessage
                        });

                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<ConfirmarOrdenTrabajoDto>
                    {
                        Success = false,
                        Message = "No se pudo confirmar la orden de trabajo."
                    });
                }

                return Ok(new GenericResponse<ConfirmarOrdenTrabajoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = result.Data!.Mensaje
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo confirmar la orden de trabajo.", nameof(Confirmar));
            }
        }

        private void AplicarHeadersSinCache()
        {
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            Response.Headers["Cache-Control"] = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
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

        private IActionResult RespuestaError<T>(string? errorCode, string? message)
        {
            var body = new GenericResponse<T>
            {
                Success = false,
                Message = message ?? "No se pudo procesar la solicitud."
            };

            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "CONFIGURATION_ERROR" => StatusCode(StatusCodes.Status503ServiceUnavailable, body),
                _ => BadRequest(body)
            };
        }

        private IActionResult RespuestaErrorAdjunto<T>(string? errorCode, string? message)
        {
            var body = new GenericResponse<T>
            {
                Success = false,
                Message = message ?? "No se pudo procesar la solicitud."
            };

            if (errorCode == "NOT_FOUND")
                return NotFound(body);

            if (errorCode is "DATABASE_ERROR" or "SAVE_FAILED" or "TIMEOUT" or "TRANSIENT_ERROR" or "CONCURRENCY_ERROR")
                return StatusCode(StatusCodes.Status503ServiceUnavailable, body);

            return BadRequest(body);
        }

        private IActionResult HandleException(Exception? ex, string errorMessage, string endpoint = "")
        {
            if (ex is UnauthorizedAccessException)
                return RedirectToAction("Login", "Access");

            _logger.LogError(ex, "Error en OrdenTrabajoController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
