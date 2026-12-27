using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Filters;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class PortalController : Controller
    {
        private readonly IPortalPublicoService _service;
        private readonly ILogger<PortalController> _logger;

        public PortalController(IPortalPublicoService service, ILogger<PortalController> logger)
        {
            _service = service;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAdministrador();
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Listar([FromQuery] int? idCampania = null)
        {
            try
            {
                ValidarAdministrador();
                var result = await _service.ListarAsync(idCampania);
                if (!result.Success)
                    return BadRequest(new GenericResponse<EnlacePortalItemDto>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<EnlacePortalItemDto>
                {
                    Success = true,
                    ListObject = result.Data ?? new List<EnlacePortalItemDto>(),
                    Message = "Enlaces del portal obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron listar los enlaces del portal.", nameof(Listar));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear([FromBody] CrearEnlacePortalRequest? request)
        {
            try
            {
                ValidarAdministrador();
                if (request == null)
                    return BadRequest(new GenericResponse<CrearEnlacePortalDto>
                    {
                        Success = false,
                        Message = "Los datos del enlace son inválidos."
                    });

                var result = await _service.CrearAsync(request.IdCampania, request.IdCampo, request.DiasVigencia, null);
                if (!result.Success)
                    return RespuestaError<CrearEnlacePortalDto>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<CrearEnlacePortalDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Enlace del portal creado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear el enlace del portal.", nameof(Crear));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Revocar([FromBody] RevocarEnlacePortalRequest? request)
        {
            try
            {
                ValidarAdministrador();
                if (request == null)
                    return BadRequest(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Los datos del enlace son inválidos."
                    });

                var result = await _service.RevocarAsync(request.Id);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                Response.Headers["Cache-Control"] = "no-store";
                return Ok(new GenericResponse<object>
                {
                    Success = true,
                    Message = "Enlace del portal revocado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo revocar el enlace del portal.", nameof(Revocar));
            }
        }

        [AllowAnonymous]
        [HttpGet("/Portal/Ver/{token}")]
        [EnableRateLimiting(RateLimitPolicies.Portal)]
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
                        Message = "No se pudo cargar el portal público."
                    });
                }

                return View(result.Data);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo cargar el portal público.", nameof(Ver));
            }
        }

        [AllowAnonymous]
        [HttpGet("/Portal/Descargar/{token}")]
        [EnableRateLimiting(RateLimitPolicies.Portal)]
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
                        Message = "No se pudo descargar el PDF del portal público."
                    });
                }

                return File(result.Data!, "application/pdf", "portal-campania.pdf");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo descargar el PDF del portal público.", nameof(Descargar));
            }
        }

        [HttpGet]
        [PermiteLecturaAcotada]
        [EnableRateLimiting(RateLimitPolicies.Portal)]
        public async Task<IActionResult> MiPortal(int? idCampania = null, int? idCampo = null)
        {
            AplicarHeadersSinCache();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            try
            {
                ValidarAutorizacion(new[] { Roles.Productor, Roles.Lectura });

                var campaniasResult = await _service.ListarCampaniasProductorAsync();
                if (!campaniasResult.Success)
                {
                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<PortalPublicoDto>
                    {
                        Success = false,
                        Message = "No se pudieron cargar las campañas del portal."
                    });
                }

                var campanias = campaniasResult.Data ?? new List<PortalProductorCampaniaDto>();

                int? idSeleccionada = null;
                if (idCampania.HasValue)
                {
                    if (!campanias.Any(c => c.Id == idCampania.Value))
                        return NotFound();
                    idSeleccionada = idCampania.Value;
                }
                else if (campanias.Count > 0)
                {
                    idSeleccionada = campanias[0].Id;
                }

                PortalPublicoDto? portal = null;
                if (idSeleccionada.HasValue)
                {
                    var portalResult = await _service.ObtenerMiPortalAsync(idSeleccionada.Value, idCampo);
                    if (!portalResult.Success)
                    {
                        if (portalResult.ErrorCode == "NOT_FOUND")
                            return NotFound();

                        return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<PortalPublicoDto>
                        {
                            Success = false,
                            Message = "No se pudo cargar el portal."
                        });
                    }

                    portal = portalResult.Data;
                }

                return View(new PortalProductorVM
                {
                    Campanias = campanias,
                    IdCampaniaSeleccionada = idSeleccionada,
                    IdCampoSeleccionado = idCampo,
                    Portal = portal
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo cargar el portal del productor.", nameof(MiPortal));
            }
        }

        [HttpGet("{idCampania:int}")]
        [PermiteLecturaAcotada]
        [EnableRateLimiting(RateLimitPolicies.Portal)]
        public async Task<IActionResult> DescargarMiPortal(int idCampania)
        {
            AplicarHeadersSinCache();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            try
            {
                ValidarAutorizacion(new[] { Roles.Productor, Roles.Lectura });

                var result = await _service.ObtenerPdfMiPortalAsync(idCampania);
                if (!result.Success)
                {
                    if (result.ErrorCode == "NOT_FOUND")
                        return NotFound();

                    return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
                    {
                        Success = false,
                        Message = "No se pudo descargar el PDF del portal."
                    });
                }

                return File(result.Data!, "application/pdf", $"portal-campania-{idCampania}.pdf");
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo descargar el PDF del portal.", nameof(DescargarMiPortal));
            }
        }

        private void ValidarAdministrador()
        {
            var rol = UtilidadService.GetRol(User);
            if (rol != Roles.Administrador && rol != Roles.SuperAdmin)
                throw new AccessViolationException("Se requiere rol Administrador o SuperAdmin.");
        }

        private UserAuth ValidarAutorizacion(IReadOnlyCollection<Roles> rolesPermitidos)
        {
            if (HttpContext?.User?.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no esta autenticado");

            var claimUser = HttpContext.User;
            var rol = UtilidadService.GetRol(claimUser);
            if (!rol.HasValue)
                throw new UnauthorizedAccessException("La sesión no tiene un rol válido. Vuelva a iniciar sesión.");

            var userName = UtilidadService.GetClaimValue<string>(claimUser, ClaimTypes.Name) ?? string.Empty;
            if (rol != Roles.SuperAdmin && !rolesPermitidos.Contains(rol.Value))
            {
                _logger.LogError(
                    "Acceso denegado: Usuario {UserName} intento acceder a {Controller}/{Action}",
                    userName,
                    ControllerContext.ActionDescriptor.ControllerName,
                    ControllerContext.ActionDescriptor.ActionName);
                throw new AccessViolationException($" * * * * {userName} USUARIO CON PERMISOS INSUFICIENTES * * * * ");
            }

            return new UserAuth
            {
                UserName = userName,
                IdLicencia = UtilidadService.GetClaimValue<int?>(claimUser, "Licencia"),
                IdCampaña = UtilidadService.GetClaimValue<int?>(claimUser, "Campania"),
                IdClienteAsesor = UtilidadService.GetClaimValue<int?>(claimUser, "ClienteAsesor"),
                IdUsuario = UtilidadService.GetClaimValue<int>(claimUser, ClaimTypes.NameIdentifier),
                IdRol = rol,
                Moneda = UtilidadService.GetClaimValue<Monedas>(claimUser, "Moneda")
            };
        }

        private void AplicarHeadersSinCache()
        {
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            Response.Headers["Cache-Control"] = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
        }

        private IActionResult RespuestaError<T>(string? errorCode, string? message)
        {
            var body = new GenericResponse<T> { Success = false, Message = message ?? "Error en el enlace del portal." };
            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "VALIDATION_ERROR" => BadRequest(body),
                "CONFIGURATION_ERROR" => StatusCode(StatusCodes.Status503ServiceUnavailable, body),
                _ => BadRequest(body)
            };
        }

        private IActionResult HandleException(Exception ex, string message, string action)
        {
            if (ex is UnauthorizedAccessException)
                return RedirectToAction("Login", "Access");

            _logger.LogError(ex, "Error en PortalController.{Action}", action);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = message
            });
        }
    }
}
