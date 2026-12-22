using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class ImportacionController : Controller
    {
        public const int TamanoMaximoSolicitud = ImportacionService.MaxBytesAbsoluto + 65536;

        private const string MimeGenerico = "application/octet-stream";

        private const string PlantillaCsv =
            "Campo;Lote;Superficie (Ha);Latitud;Longitud;Ubicacion\r\n" +
            "Campo Norte;Lote 1;12,5;-34,6037;-58,3816;Ruta 8\r\n" +
            "Campo Norte;Lote 2;8,25;-34,6040;-58,3820;Ruta 8\r\n" +
            "Campo Sur;;50;-34,7;-58,5;Ruta 9\r\n";

        private static readonly Dictionary<string, string[]> MimesPermitidos = new(StringComparer.OrdinalIgnoreCase)
        {
            [".csv"] = new[] { "text/csv", "text/plain", "application/csv", "application/vnd.ms-excel" },
            [".tsv"] = new[] { "text/tab-separated-values", "text/csv", "text/plain", "application/vnd.ms-excel" },
            [".xlsx"] = new[]
            {
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "application/vnd.ms-excel",
                "application/zip",
                "application/x-zip-compressed"
            },
            [".kml"] = new[] { "application/vnd.google-earth.kml+xml", "application/xml", "text/xml", "text/plain" },
            [".geojson"] = new[] { "application/geo+json", "application/json", "text/json", "text/plain" },
            [".json"] = new[] { "application/geo+json", "application/json", "text/json", "text/plain" }
        };

        private readonly ILogger<ImportacionController> _logger;
        private readonly IImportacionService _importacionService;

        public ImportacionController(
            ILogger<ImportacionController> logger,
            IImportacionService importacionService)
        {
            _logger = logger;
            _importacionService = importacionService;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            return View(new ImportacionVM
            {
                MaxBytes = _importacionService.MaxBytes,
                MaxFilas = _importacionService.MaxFilas,
                TamanoMaximoTexto = FormatearTamano(_importacionService.MaxBytes),
                AcceptArchivo = string.Join(",", MimesPermitidos.Keys)
            });
        }

        [HttpGet]
        public IActionResult DescargarPlantilla()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            var contenido = Encoding.UTF8.GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(PlantillaCsv))
                .ToArray();

            return File(contenido, "text/csv; charset=utf-8", "plantilla_importacion_campos_lotes.csv");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanoMaximoSolicitud)]
        public async Task<IActionResult> Previsualizar([FromForm] IFormFile? archivo, [FromForm] string? campoPorDefecto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                var lectura = await LeerArchivoAsync(archivo, HttpContext.RequestAborted);
                if (!lectura.Success)
                {
                    return BadRequest(new GenericResponse<ImportacionPreviewDto>
                    {
                        Success = false,
                        Message = lectura.ErrorMessage
                    });
                }

                var result = await _importacionService.PrevisualizarAsync(
                    archivo!.FileName,
                    lectura.Data,
                    campoPorDefecto,
                    HttpContext.RequestAborted);

                if (!result.Success)
                {
                    return BadRequest(new GenericResponse<ImportacionPreviewDto>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });
                }

                return Ok(new GenericResponse<ImportacionPreviewDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Archivo analizado correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo analizar el archivo.", "Previsualizar");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanoMaximoSolicitud)]
        public async Task<IActionResult> Confirmar([FromForm] IFormFile? archivo, [FromForm] string? campoPorDefecto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                var lectura = await LeerArchivoAsync(archivo, HttpContext.RequestAborted);
                if (!lectura.Success)
                {
                    return BadRequest(new GenericResponse<ImportacionResumenDto>
                    {
                        Success = false,
                        Message = lectura.ErrorMessage
                    });
                }

                var result = await _importacionService.ConfirmarAsync(
                    archivo!.FileName,
                    lectura.Data,
                    campoPorDefecto,
                    HttpContext.RequestAborted);

                if (!result.Success)
                {
                    return BadRequest(new GenericResponse<ImportacionResumenDto>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });
                }

                return Ok(new GenericResponse<ImportacionResumenDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Importación finalizada correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo importar el archivo.", "Confirmar");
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
            {
                return RedirectToAction("Login", "Access");
            }

            if (ex is AccessViolationException)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new GenericResponse<object>
                {
                    Success = false,
                    Message = errorMessage
                });
            }

            _logger.LogError(ex, "Error en ImportacionController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }

        private async Task<OperationResult<byte[]>> LeerArchivoAsync(IFormFile? archivo, CancellationToken cancellationToken)
        {
            if (archivo == null || archivo.Length <= 0)
            {
                return OperationResult<byte[]>.Failure(
                    "Seleccioná un archivo para importar.", "ARCHIVO_VACIO");
            }

            var tamanoMaximoTexto = FormatearTamano(_importacionService.MaxBytes);
            if (archivo.Length > _importacionService.MaxBytes)
            {
                return OperationResult<byte[]>.Failure(
                    $"El archivo supera el tamaño máximo permitido ({tamanoMaximoTexto}).",
                    "LIMITE_EXCEDIDO");
            }

            var extension = Path.GetExtension(archivo.FileName ?? string.Empty).ToLowerInvariant();
            if (!MimesPermitidos.ContainsKey(extension))
            {
                return OperationResult<byte[]>.Failure(
                    "Formato no soportado. Usá CSV, TSV, XLSX, KML o GeoJSON.",
                    "FORMATO_NO_SOPORTADO");
            }

            var tipo = (archivo.ContentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
            if (tipo.Length > 0
                && !string.Equals(tipo, MimeGenerico, StringComparison.OrdinalIgnoreCase)
                && !MimesPermitidos[extension].Contains(tipo, StringComparer.OrdinalIgnoreCase))
            {
                return OperationResult<byte[]>.Failure(
                    "El tipo de archivo no es válido para la extensión.",
                    "FORMATO_NO_SOPORTADO");
            }

            using var stream = archivo.OpenReadStream();
            using var memoria = new MemoryStream();
            var buffer = new byte[81920];
            long total = 0;
            int leidos;

            while ((leidos = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += leidos;
                if (total > _importacionService.MaxBytes)
                {
                    return OperationResult<byte[]>.Failure(
                        $"El archivo supera el tamaño máximo permitido ({tamanoMaximoTexto}).",
                        "LIMITE_EXCEDIDO");
                }

                memoria.Write(buffer, 0, leidos);
            }

            return OperationResult<byte[]>.SuccessResult(memoria.ToArray());
        }

        private static string FormatearTamano(int bytes)
        {
            if (bytes >= 1024 * 1024)
                return (bytes / (1024m * 1024m)).ToString("0.#", CultureInfo.InvariantCulture) + " MB";

            return Math.Max(1, bytes / 1024) + " KB";
        }
    }
}
