using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class MarcaAsesorController : Controller
    {
        public const int TamanoMaximoSolicitudLogo = MarcaAsesorService.TamanoMaximoLogoBytes + 65536;

        private readonly ILogger<MarcaAsesorController> _logger;
        private readonly IMarcaAsesorService _service;

        public MarcaAsesorController(ILogger<MarcaAsesorController> logger, IMarcaAsesorService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Get([FromQuery] int? idClienteAsesor = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                var idInvalido = ValidarIdClienteAsesor(idClienteAsesor);
                if (idInvalido != null)
                    return idInvalido;

                var result = await _service.ObtenerMarcaAsync(idClienteAsesor);
                if (!result.Success)
                    return ErrorMarca(result);

                return Ok(new GenericResponse<MarcaAsesorVM>
                {
                    Success = true,
                    Object = result.Data!.Adapt<MarcaAsesorVM>(),
                    Message = "Marca del asesor obtenida correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener la marca del asesor.", "Get");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Guardar([FromBody] MarcaAsesorVM? dto, [FromQuery] int? idClienteAsesor = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                var idInvalido = ValidarIdClienteAsesor(idClienteAsesor);
                if (idInvalido != null)
                    return idInvalido;

                if (dto == null)
                    return BadRequest(new GenericResponse<MarcaAsesorVM>
                    {
                        Success = false,
                        Message = "Los datos de la marca son inválidos."
                    });

                var result = await _service.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = dto.NombreComercial,
                    EmailContacto = dto.EmailContacto,
                    TelefonoContacto = dto.TelefonoContacto,
                    ColorPrimario = dto.ColorPrimario,
                    ColorSecundario = dto.ColorSecundario,
                    TextoPie = dto.TextoPie
                }, idClienteAsesor);

                if (!result.Success)
                    return ErrorMarca(result);

                return Ok(new GenericResponse<MarcaAsesorVM>
                {
                    Success = true,
                    Object = result.Data!.Adapt<MarcaAsesorVM>(),
                    Message = "Marca del asesor guardada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo guardar la marca del asesor.", "Guardar");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanoMaximoSolicitudLogo)]
        public async Task<IActionResult> SubirLogo([FromForm] IFormFile? logo, [FromQuery] int? idClienteAsesor = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                var idInvalido = ValidarIdClienteAsesor(idClienteAsesor);
                if (idInvalido != null)
                    return idInvalido;

                if (logo == null || logo.Length <= 0)
                    return BadRequest(new GenericResponse<MarcaAsesorVM>
                    {
                        Success = false,
                        Message = "Seleccioná una imagen PNG, JPG o WebP para el logo."
                    });

                if (logo.Length > MarcaAsesorService.TamanoMaximoLogoBytes)
                    return BadRequest(new GenericResponse<MarcaAsesorVM>
                    {
                        Success = false,
                        Message = $"El logo no puede superar los {MarcaAsesorService.TamanoMaximoLogoBytes / 1024} KB."
                    });

                using var memoria = new MemoryStream();
                await logo.CopyToAsync(memoria);
                var result = await _service.GuardarLogoAsync(
                    memoria.ToArray(), logo.ContentType, logo.FileName, idClienteAsesor);

                if (!result.Success)
                    return ErrorMarca(result);

                return Ok(new GenericResponse<MarcaAsesorVM>
                {
                    Success = true,
                    Object = result.Data!.Adapt<MarcaAsesorVM>(),
                    Message = "Logo actualizado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo guardar el logo del asesor.", "SubirLogo");
            }
        }

        [HttpDelete]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarLogo([FromQuery] int? idClienteAsesor = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                var idInvalido = ValidarIdClienteAsesor(idClienteAsesor);
                if (idInvalido != null)
                    return idInvalido;

                var result = await _service.EliminarLogoAsync(idClienteAsesor);
                if (!result.Success)
                    return ErrorMarca(result);

                return Ok(new GenericResponse<MarcaAsesorVM>
                {
                    Success = true,
                    Object = result.Data!.Adapt<MarcaAsesorVM>(),
                    Message = "Logo eliminado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo eliminar el logo del asesor.", "EliminarLogo");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Logo([FromQuery] int? idClienteAsesor = null)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                var idInvalido = ValidarIdClienteAsesor(idClienteAsesor);
                if (idInvalido != null)
                    return idInvalido;

                var result = await _service.ObtenerLogoAsync(idClienteAsesor);
                if (!result.Success)
                    return result.ErrorCode == "NOT_FOUND" ? NotFound() : ErrorMarca(result);

                if (result.Data == null)
                    return NotFound();

                Response.Headers["Cache-Control"] = "no-store";
                Response.Headers["X-Content-Type-Options"] = "nosniff";
                Response.Headers["X-Robots-Tag"] = "noindex, nofollow";

                return File(result.Data.Contenido, result.Data.ContentType);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el logo del asesor.", "Logo");
            }
        }

        private IActionResult? ValidarIdClienteAsesor(int? idClienteAsesor)
        {
            if (idClienteAsesor.HasValue && idClienteAsesor.Value <= 0)
                return BadRequest(new GenericResponse<MarcaAsesorVM>
                {
                    Success = false,
                    Message = "El cliente seleccionado no es válido."
                });

            return null;
        }

        private IActionResult ErrorMarca<T>(OperationResult<T> result)
        {
            var response = new GenericResponse<MarcaAsesorVM>
            {
                Success = false,
                Message = result.ErrorMessage
            };

            return result.ErrorCode switch
            {
                "NOT_FOUND" => NotFound(response),
                PlanLicenciaService.CodigoLimitePlan or "FORBIDDEN" => StatusCode(StatusCodes.Status403Forbidden, response),
                _ => BadRequest(response)
            };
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

            _logger.LogError(ex, "Error en MarcaAsesorController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
