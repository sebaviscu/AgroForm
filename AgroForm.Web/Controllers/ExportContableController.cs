using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class ExportContableController : Controller
    {
        private readonly ILogger<ExportContableController> _logger;
        private readonly IExportContableService _exportContableService;
        private readonly ICampaniaService _campaniaService;
        private readonly ICampoService _campoService;
        private readonly ILoteService _loteService;

        public ExportContableController(
            ILogger<ExportContableController> logger,
            IExportContableService exportContableService,
            ICampaniaService campaniaService,
            ICampoService campoService,
            ILoteService loteService)
        {
            _logger = logger;
            _exportContableService = exportContableService;
            _campaniaService = campaniaService;
            _campoService = campoService;
            _loteService = loteService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Contador });

            try
            {
                var vm = new ExportContableIndexDto();

                var campanias = await _campaniaService.GetAllAsync();
                if (campanias.Success && campanias.Data != null)
                {
                    vm.Campanias = campanias.Data
                        .OrderByDescending(c => c.Id)
                        .Select(c => new ExportContableOpcionDto { Id = c.Id, Nombre = c.Nombre })
                        .ToList();
                }

                var campos = await _campoService.GetAllAsync();
                if (campos.Success && campos.Data != null)
                {
                    vm.Campos = campos.Data
                        .OrderBy(c => c.Nombre)
                        .Select(c => new ExportContableCampoDto { Id = c.Id, Nombre = c.Nombre })
                        .ToList();
                }

                var lotes = await _loteService.GetAllAsync();
                if (lotes.Success && lotes.Data != null)
                {
                    vm.Lotes = lotes.Data
                        .OrderBy(l => l.Nombre)
                        .Select(l => new ExportContableLoteDto
                        {
                            Id = l.Id,
                            Nombre = l.Nombre,
                            IdCampo = l.IdCampo,
                            IdCampania = l.IdCampania
                        })
                        .ToList();
                }

                return View(vm);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar la vista de exportación contable");
                return View(new ExportContableIndexDto());
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Descargar(
            [FromForm] int idCampania,
            [FromForm] int? idCampo = null,
            [FromForm] int? idLote = null)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Contador });

            return await EjecutarDescarga(
                ct => _exportContableService.GenerarCsvAsync(idCampania, idCampo, idLote, ct),
                "text/csv; charset=utf-8",
                nameof(Descargar));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DescargarXlsx(
            [FromForm] int idCampania,
            [FromForm] int? idCampo = null,
            [FromForm] int? idLote = null)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Contador });

            return await EjecutarDescarga(
                ct => _exportContableService.GenerarXlsxAsync(idCampania, idCampo, idLote, ct),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                nameof(DescargarXlsx));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DescargarPdf(
            [FromForm] int idCampania,
            [FromForm] int? idCampo = null,
            [FromForm] int? idLote = null)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Contador });

            return await EjecutarDescarga(
                ct => _exportContableService.GenerarPdfAsync(idCampania, idCampo, idLote, ct),
                "application/pdf",
                nameof(DescargarPdf));
        }

        private async Task<IActionResult> EjecutarDescarga(
            Func<CancellationToken, Task<OperationResult<ExportContableArchivoDto>>> generar,
            string contentTypeDefault,
            string endpoint)
        {
            try
            {
                var result = await generar(HttpContext.RequestAborted);

                if (!result.Success || result.Data == null)
                {
                    return RespuestaError(result.ErrorCode, result.ErrorMessage);
                }

                Response.Headers["X-Content-Type-Options"] = "nosniff";
                Response.Headers["Cache-Control"] = "no-store";
                return File(
                    result.Data.Contenido,
                    string.IsNullOrWhiteSpace(result.Data.ContentType)
                        ? contentTypeDefault
                        : result.Data.ContentType,
                    result.Data.NombreArchivo);
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo generar la exportación contable.", endpoint);
            }
        }

        protected UserAuth ValidarAutorizacion(Roles[] rolesPermitidos)
        {
            if (HttpContext.User?.Identity?.IsAuthenticated != true)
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

            _logger.LogError(ex, "Error en ExportContableController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }

        private IActionResult RespuestaError(string? errorCode, string? message)
        {
            var body = new GenericResponse<object>
            {
                Success = false,
                Message = string.IsNullOrWhiteSpace(message)
                    ? "No se pudo generar la exportación contable."
                    : message
            };

            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "VALIDATION_ERROR" or "NO_LICENSE" => BadRequest(body),
                _ => StatusCode(StatusCodes.Status500InternalServerError, body)
            };
        }
    }
}
