using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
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
    public class ImportacionMapaController : Controller
    {
        public const int TamanoMaximoSolicitud = ImportacionMapaService.MaxBytesAbsoluto + 65536;

        private const string PlantillaCsv =
            "lote;rendimiento;superficie;cultivo;fecha;observacion\r\n" +
            "Lote 1;8,5;12,5;Soja;20/12/2026;Mapa de cosecha\r\n" +
            "Lote 2;7,25;10;Maíz;2026-12-21;\r\n";

        private static readonly Dictionary<string, string[]> MimesPermitidos = new(StringComparer.OrdinalIgnoreCase)
        {
            [".csv"] = new[]
            {
                "text/csv",
                "text/plain",
                "application/csv",
                "application/vnd.ms-excel",
                "application/octet-stream"
            },
            [".xml"] = new[]
            {
                "text/xml",
                "application/xml",
                "text/plain",
                "application/octet-stream"
            },
            [".zip"] = new[]
            {
                "application/zip",
                "application/x-zip-compressed",
                "application/x-zip",
                "multipart/x-zip",
                "application/octet-stream"
            },
            [".shp"] = new[]
            {
                "application/octet-stream",
                "application/x-esri-shape",
                "application/shp"
            }
        };

        private readonly ILogger<ImportacionMapaController> _logger;
        private readonly IImportacionMapaService _importacionMapaService;
        private readonly ICampaniaService _campaniaService;
        private readonly ILoteService _loteService;

        public ImportacionMapaController(
            ILogger<ImportacionMapaController> logger,
            IImportacionMapaService importacionMapaService,
            ICampaniaService campaniaService,
            ILoteService loteService)
        {
            _logger = logger;
            _importacionMapaService = importacionMapaService;
            _campaniaService = campaniaService;
            _loteService = loteService;
        }

        private sealed class EntradaMapa
        {
            public string NombreArchivo { get; init; } = string.Empty;
            public byte[] Contenido { get; init; } = Array.Empty<byte>();
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            var vm = new ImportacionMapaIndexDto
            {
                MaxBytes = _importacionMapaService.MaxBytes,
                MaxFilas = _importacionMapaService.MaxFilas,
                TamanoMaximoTexto = FormatearTamano(_importacionMapaService.MaxBytes)
            };

            try
            {
                var campanias = await _campaniaService.GetAllAsync();
                if (campanias.Success && campanias.Data != null)
                {
                    vm.Campanias = campanias.Data
                        .OrderByDescending(c => c.Id)
                        .Select(c => new ImportacionMapaCampaniaOpcionDto { Id = c.Id, Nombre = c.Nombre })
                        .ToList();
                }

                var lotes = await _loteService.GetAllAsync();
                if (lotes.Success && lotes.Data != null)
                {
                    vm.Lotes = lotes.Data
                        .OrderBy(l => l.Nombre)
                        .Select(l => new ImportacionMapaLoteOpcionDto
                        {
                            Id = l.Id,
                            Nombre = l.Nombre,
                            IdCampo = l.IdCampo,
                            IdCampania = l.IdCampania
                        })
                        .ToList();
                }

                var importaciones = await _importacionMapaService.ListarAsync();
                if (importaciones.Success && importaciones.Data != null)
                    vm.Importaciones = importaciones.Data;

                return View(vm);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar la vista de importación de mapas");
                return View(vm);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Listar(int? idCampania = null)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                var result = await _importacionMapaService.ListarAsync(idCampania, HttpContext.RequestAborted);
                if (!result.Success)
                {
                    var body = new GenericResponse<ImportacionMapaDto>
                    {
                        Success = false,
                        Message = string.IsNullOrWhiteSpace(result.ErrorMessage)
                            ? "No se pudieron obtener las importaciones de mapas."
                            : result.ErrorMessage
                    };
                    return result.ErrorCode == "NOT_FOUND"
                        ? NotFound(body)
                        : BadRequest(body);
                }

                return Ok(new GenericResponse<ImportacionMapaDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Importaciones de mapas obtenidas correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las importaciones de mapas.", "Listar");
            }
        }

        [HttpGet]
        public IActionResult DescargarPlantilla()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            var contenido = Encoding.UTF8.GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(PlantillaCsv))
                .ToArray();

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(contenido, "text/csv; charset=utf-8", "plantilla_importacion_mapas.csv");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanoMaximoSolicitud)]
        [RequestFormLimits(MultipartBodyLengthLimit = TamanoMaximoSolicitud)]
        public async Task<IActionResult> Procesar(
            [FromForm] IFormFile? archivo,
            [FromForm] string? contenidoCsv,
            [FromForm] string? nombreArchivo)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                var entrada = await LeerEntradaAsync(
                    archivo, contenidoCsv, nombreArchivo, HttpContext.RequestAborted);
                if (!entrada.Success)
                {
                    return BadRequest(new GenericResponse<ImportacionMapaResumenDto>
                    {
                        Success = false,
                        Message = entrada.ErrorMessage
                    });
                }

                var result = await _importacionMapaService.ProcesarAsync(
                    entrada.Data!.NombreArchivo,
                    entrada.Data.Contenido,
                    HttpContext.RequestAborted);

                if (!result.Success || result.Data == null)
                {
                    return RespuestaError(result.ErrorCode, result.ErrorMessage);
                }

                var mensaje = result.Data.Estado == "Listo"
                    ? "Importación de mapa finalizada correctamente."
                    : "Importación procesada con observaciones.";

                return Ok(new GenericResponse<ImportacionMapaResumenDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = mensaje
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo procesar la importación de mapas.", "Procesar");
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

            _logger.LogError(ex, "Error en ImportacionMapaController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }

        private async Task<OperationResult<EntradaMapa>> LeerEntradaAsync(
            IFormFile? archivo,
            string? contenidoCsv,
            string? nombreArchivo,
            CancellationToken cancellationToken)
        {
            if (archivo != null && archivo.Length > 0)
            {
                if (archivo.Length > _importacionMapaService.MaxBytes)
                {
                    return OperationResult<EntradaMapa>.Failure(
                        $"El archivo supera el tamaño máximo permitido ({FormatearTamano(_importacionMapaService.MaxBytes)}).",
                        "LIMITE_EXCEDIDO");
                }

                var extension = Path.GetExtension(archivo.FileName ?? string.Empty).ToLowerInvariant();
                if (!MimesPermitidos.ContainsKey(extension))
                {
                    return OperationResult<EntradaMapa>.Failure(
                        "Formato no soportado. Usá un archivo CSV, XML (ISOXML) o ZIP (Shapefile).",
                        "FORMATO_NO_SOPORTADO");
                }

                var tipo = (archivo.ContentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
                if (tipo.Length > 0
                    && !MimesPermitidos[extension].Contains(tipo, StringComparer.OrdinalIgnoreCase))
                {
                    return OperationResult<EntradaMapa>.Failure(
                        "El tipo de archivo no es válido para la extensión.", "FORMATO_NO_SOPORTADO");
                }

                using var stream = archivo.OpenReadStream();
                using var memoria = new MemoryStream();
                var buffer = new byte[81920];
                long total = 0;
                int leidos;

                while ((leidos = await stream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += leidos;
                    if (total > _importacionMapaService.MaxBytes)
                    {
                        return OperationResult<EntradaMapa>.Failure(
                            $"El archivo supera el tamaño máximo permitido ({FormatearTamano(_importacionMapaService.MaxBytes)}).",
                            "LIMITE_EXCEDIDO");
                    }

                    memoria.Write(buffer, 0, leidos);
                }

                if (memoria.Length == 0)
                {
                    return OperationResult<EntradaMapa>.Failure(
                        "El archivo está vacío.", "ARCHIVO_VACIO");
                }

                return OperationResult<EntradaMapa>.SuccessResult(new EntradaMapa
                {
                    NombreArchivo = string.IsNullOrWhiteSpace(archivo.FileName) ? "mapa.csv" : archivo.FileName,
                    Contenido = memoria.ToArray()
                });
            }

            if (!string.IsNullOrWhiteSpace(contenidoCsv))
            {
                var bytes = Encoding.UTF8.GetBytes(contenidoCsv);
                if (bytes.Length > _importacionMapaService.MaxBytes)
                {
                    return OperationResult<EntradaMapa>.Failure(
                        $"El contenido supera el tamaño máximo permitido ({FormatearTamano(_importacionMapaService.MaxBytes)}).",
                        "LIMITE_EXCEDIDO");
                }

                return OperationResult<EntradaMapa>.SuccessResult(new EntradaMapa
                {
                    NombreArchivo = string.IsNullOrWhiteSpace(nombreArchivo)
                        ? "mapa_pegado.csv"
                        : nombreArchivo.Trim(),
                    Contenido = bytes
                });
            }

            return OperationResult<EntradaMapa>.Failure(
                "Seleccioná un archivo CSV, XML o ZIP o pegá el contenido CSV.", "ARCHIVO_VACIO");
        }

        private IActionResult RespuestaError(string? errorCode, string? message)
        {
            var body = new GenericResponse<object>
            {
                Success = false,
                Message = string.IsNullOrWhiteSpace(message)
                    ? "No se pudo procesar la importación de mapas."
                    : message
            };

            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "DATABASE_ERROR" => StatusCode(StatusCodes.Status500InternalServerError, body),
                _ => BadRequest(body)
            };
        }

        private static string FormatearTamano(int bytes)
        {
            if (bytes >= 1024 * 1024)
                return (bytes / (1024m * 1024m)).ToString("0.#", CultureInfo.InvariantCulture) + " MB";

            return Math.Max(1, bytes / 1024) + " KB";
        }
    }
}
