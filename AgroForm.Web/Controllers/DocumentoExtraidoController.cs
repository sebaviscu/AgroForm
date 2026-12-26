using System.Globalization;
using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class DocumentoExtraidoController : Controller
    {
        public const int TamanoMaximoSolicitud = 10 * 1024 * 1024 + 65536;

        private readonly ILogger<DocumentoExtraidoController> _logger;
        private readonly IDocumentoExtraidoService _service;

        public DocumentoExtraidoController(
            ILogger<DocumentoExtraidoController> logger,
            IDocumentoExtraidoService service)
        {
            _logger = logger;
            _service = service;
        }

        [HttpGet]
        public IActionResult Index()
        {
            var user = ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
            return View(new DocumentoIAIndexDto
            {
                Habilitado = _service.Habilitado,
                MaxBytes = _service.MaxBytes,
                TamanoMaximoTexto = FormatearTamano(_service.MaxBytes),
                AcceptArchivo = _service.AcceptArchivo,
                PuedeConfirmar = user.IdRol == Roles.Administrador || user.IdRol == Roles.SuperAdmin
            });
        }

        [HttpGet]
        public async Task<IActionResult> Listar()
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

            try
            {
                var result = await _service.ListarAsync(HttpContext.RequestAborted);
                if (!result.Success)
                    return MapError<DocumentoExtraidoDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<DocumentoExtraidoDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Documentos obtenidos correctamente."
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los documentos.", "Listar");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Obtener(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

            try
            {
                var result = await _service.ObtenerAsync(id, HttpContext.RequestAborted);
                if (!result.Success)
                    return MapError<DocumentoExtraidoDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<DocumentoExtraidoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Documento encontrado."
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el documento.", "Obtener");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(TamanoMaximoSolicitud)]
        public async Task<IActionResult> Subir([FromForm] IFormFile? archivo, [FromForm] string? tipoDocumento)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

            try
            {
                var lectura = await LeerArchivoAsync(archivo, HttpContext.RequestAborted);
                if (!lectura.Success)
                {
                    return BadRequest(new GenericResponse<DocumentoExtraidoDto>
                    {
                        Success = false,
                        Message = lectura.ErrorMessage
                    });
                }

                var result = await _service.SubirYProcesarAsync(
                    archivo!.FileName,
                    archivo.ContentType,
                    lectura.Data,
                    tipoDocumento,
                    HttpContext.RequestAborted);
                if (!result.Success)
                    return MapError<DocumentoExtraidoDto>(result.ErrorCode, result.ErrorMessage);

                var mensaje = result.Data != null
                    && string.Equals(result.Data.Estado, "Error", StringComparison.OrdinalIgnoreCase)
                        ? "El documento se guardó con error de extracción."
                        : "Documento procesado correctamente.";

                return Ok(new GenericResponse<DocumentoExtraidoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = mensaje
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo subir el documento.", "Subir");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Procesar(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

            try
            {
                var result = await _service.ProcesarAsync(id, HttpContext.RequestAborted);
                if (!result.Success)
                    return MapError<DocumentoExtraidoDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<DocumentoExtraidoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Documento procesado correctamente."
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo procesar el documento.", "Procesar");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reintentar(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

            try
            {
                var result = await _service.ReintentarAsync(id, HttpContext.RequestAborted);
                if (!result.Success)
                    return MapError<DocumentoExtraidoDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<DocumentoExtraidoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Documento reprocesado correctamente."
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo reintentar el documento.", "Reintentar");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmar(int id, [FromBody] DocumentoBorradorDto? borrador)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            if (borrador == null)
            {
                return BadRequest(new GenericResponse<DocumentoConfirmacionDto>
                {
                    Success = false,
                    Message = "El borrador es obligatorio."
                });
            }

            try
            {
                var result = await _service.ConfirmarAsync(id, borrador, HttpContext.RequestAborted);
                if (!result.Success)
                    return MapError<DocumentoConfirmacionDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<DocumentoConfirmacionDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Documento confirmado correctamente."
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo confirmar el documento.", "Confirmar");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });

            try
            {
                var result = await _service.CancelarAsync(id, HttpContext.RequestAborted);
                if (!result.Success)
                    return MapError<DocumentoExtraidoDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<DocumentoExtraidoDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Documento cancelado correctamente."
                });
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo cancelar el documento.", "Cancelar");
            }
        }

        private IActionResult MapError<T>(string? errorCode, string message)
        {
            var respuesta = new GenericResponse<T>
            {
                Success = false,
                Message = message
            };

            if (errorCode == "NOT_FOUND")
                return NotFound(respuesta);
            if (errorCode is "DATABASE_ERROR" or "SAVE_FAILED")
                return StatusCode(StatusCodes.Status500InternalServerError, respuesta);
            return BadRequest(respuesta);
        }

        private async Task<OperationResult<byte[]>> LeerArchivoAsync(IFormFile? archivo, CancellationToken cancellationToken)
        {
            if (archivo == null || archivo.Length <= 0)
            {
                return OperationResult<byte[]>.Failure(
                    "Seleccioná un archivo para subir.", "ARCHIVO_VACIO");
            }

            var maxBytes = _service.MaxBytes;
            if (archivo.Length > maxBytes)
            {
                return OperationResult<byte[]>.Failure(
                    $"El archivo supera el tamaño máximo permitido ({FormatearTamano(maxBytes)}).",
                    "LIMITE_EXCEDIDO");
            }

            using var stream = archivo.OpenReadStream();
            using var memoria = new MemoryStream();
            var buffer = new byte[81920];
            long total = 0;
            int leidos;
            while ((leidos = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += leidos;
                if (total > maxBytes)
                {
                    return OperationResult<byte[]>.Failure(
                        $"El archivo supera el tamaño máximo permitido ({FormatearTamano(maxBytes)}).",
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

        protected UserAuth ValidarAutorizacion(Roles[] rolesPermitidos)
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

            _logger.LogError(ex, "Error en DocumentoExtraidoController.{Endpoint}: {Message}", endpoint, errorMessage);
            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
