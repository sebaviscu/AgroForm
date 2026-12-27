using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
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
    public class ReporteCompartidoController : Controller
    {
        private readonly ILogger<ReporteCompartidoController> _logger;
        private readonly IReporteCompartidoService _service;

        public ReporteCompartidoController(
            ILogger<ReporteCompartidoController> logger,
            IReporteCompartidoService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear([FromBody] CrearReporteCompartidoRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (request == null)
                    return BadRequest(new GenericResponse<CrearReporteCompartidoVM>
                    {
                        Success = false,
                        Message = "Los datos del enlace son inválidos."
                    });

                var result = await _service.CrearAsync(
                    request.IdCampania,
                    request.DiasVigencia,
                    urlBase: null);

                if (!result.Success)
                    return BadRequest(new GenericResponse<CrearReporteCompartidoVM>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });

                return Ok(new GenericResponse<CrearReporteCompartidoVM>
                {
                    Success = true,
                    Object = result.Data!.Adapt<CrearReporteCompartidoVM>(),
                    Message = "Enlace de cierre creado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear el enlace del reporte compartido.", "Crear");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Listar(int idCampania)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var result = await _service.ListarAsync(idCampania);
                if (!result.Success)
                    return BadRequest(new GenericResponse<List<ReporteCompartidoItemVM>>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });

                return Ok(new GenericResponse<List<ReporteCompartidoItemVM>>
                {
                    Success = true,
                    Object = result.Data!.Adapt<List<ReporteCompartidoItemVM>>(),
                    Message = "Enlaces compartidos obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron listar los enlaces compartidos.", "Listar");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Revocar([FromBody] RevocarReporteCompartidoRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (request == null)
                    return BadRequest(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Los datos del enlace son inválidos."
                    });

                var result = await _service.RevocarAsync(request.Id);
                if (!result.Success)
                {
                    if (result.ErrorCode == "NOT_FOUND")
                        return NotFound(new GenericResponse<object> { Success = false, Message = result.ErrorMessage });

                    return BadRequest(new GenericResponse<object> { Success = false, Message = result.ErrorMessage });
                }

                return Ok(new GenericResponse<object>
                {
                    Success = true,
                    Message = "Enlace revocado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo revocar el enlace compartido.", "Revocar");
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
                var result = await _service.ObtenerParaVerAsync(token);
                if (!result.Success)
                {
                    if (result.ErrorCode == "NOT_FOUND")
                        return NotFound();

                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "No se pudo cargar el reporte compartido."
                    });
                }

                return View(result.Data!.Adapt<ReporteCompartidoVerVM>());
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo cargar el reporte compartido.", "Ver");
            }
        }

        [AllowAnonymous]
        [HttpGet("{token}")]
        [EnableRateLimiting(RateLimitPolicies.Reportes)]
        public async Task<IActionResult> Descargar(string? token)
        {
            AplicarHeadersSinCache();
            Response.Headers["X-Content-Type-Options"] = "nosniff";

            try
            {
                var result = await _service.ObtenerPdfAsync(token);
                if (!result.Success)
                {
                    if (result.ErrorCode == "NOT_FOUND")
                        return NotFound();

                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "No se pudo descargar el reporte compartido."
                    });
                }

                return File(result.Data!, "application/pdf", "cierre-campania.pdf");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo descargar el reporte compartido.", "Descargar");
            }
        }

        private void AplicarHeadersSinCache()
        {
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            Response.Headers["Cache-Control"] = "no-store";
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
                IdClienteAsesor = UtilidadService.GetClaimValue<int?>(claimUser, "ClienteAsesor"),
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

            _logger.LogError(ex, "Error en ReporteCompartidoController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
