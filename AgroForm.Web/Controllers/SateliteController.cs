using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    /// <summary>
    /// Controlador de proxy de tiles satelitales y consultas analíticas.
    /// 
    /// Tiles (FASE 0):
    /// - Sirve como intermediario entre el frontend Leaflet y Copernicus
    /// - Frontend solicita tiles a este endpoint (autenticado)
    /// - Backend verifica caché en disco y consulta Rendering API si no está cacheado
    /// - Cachea en disco con TTL 7 días
    /// 
    /// Datos analíticos (FASE 1):
    /// - Endpoints para consultar índices satelitales persistidos en SQL
    /// 
    /// Automatización (Activepieces):
    /// - Listado de lotes pendientes de actualización con API key
    /// - Actualización satelital por lote con API key
    /// 
    /// Seguridad: toda comunicación con Copernicus es server-side.
    /// Las credenciales (client id/secret) NUNCA se exponen al frontend.
    /// </summary>
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [EnableRateLimiting("satelite")]
    [Route("satelite")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public class SateliteController : Controller
    {
        private readonly ISateliteService _sateliteService;
        private readonly ILoteService _loteService;
        private readonly ICampoService _campoService;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IMemoryCache _memoryCache;
        private readonly ILogger<SateliteController> _logger;
        private readonly IUserContext _userContext;
        private readonly IPlanLicenciaService _planLicenciaService;
        private readonly IApiKeyService? _apiKeyService;

        private static readonly TimeSpan IntervaloMinimoActualizacion = TimeSpan.FromSeconds(60);
        private const string MensajePlanSinSatelite =
            "Tu plan actual no incluye la funcionalidad satelital. Actualizá tu plan para acceder.";
        private const string CodigoServicioNoDisponible = "SERVICE_UNAVAILABLE";
        private const string MensajeServicioNoDisponible =
            "No se pudo verificar el plan en este momento. Intentá nuevamente.";

        public SateliteController(
            ISateliteService sateliteService,
            ILoteService loteService,
            ICampoService campoService,
            ITenantScopeAccessor tenantAccessor,
            IConfiguration configuration,
            IMemoryCache memoryCache,
            ILogger<SateliteController> logger,
            IUserContext userContext,
            IPlanLicenciaService planLicenciaService,
            IApiKeyService? apiKeyService = null)
        {
            _sateliteService = sateliteService;
            _loteService = loteService;
            _campoService = campoService;
            _tenantAccessor = tenantAccessor;
            _memoryCache = memoryCache;
            _logger = logger;
            _userContext = userContext;
            _planLicenciaService = planLicenciaService;
            _apiKeyService = apiKeyService;
        }

        private IActionResult RespuestaPlanLimit()
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                code = PlanLicenciaService.CodigoLimitePlan,
                message = MensajePlanSinSatelite
            });
        }

        private IActionResult RespuestaServicioNoDisponible()
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                success = false,
                code = CodigoServicioNoDisponible,
                message = MensajeServicioNoDisponible
            });
        }

        /// <summary>
        /// Devuelve null si el plan permite satélite; 403 si el plan no lo
        /// incluye; 503 si no se pudo verificar el plan (fail-closed).
        /// </summary>
        private IActionResult? RespuestaPlanSiNoPermite(OperationResult<bool> resultado)
        {
            if (!resultado.Success)
            {
                _logger.LogError(
                    "No se pudo verificar la capacidad satelital del plan: {ErrorCode}",
                    resultado.ErrorCode);
                return RespuestaServicioNoDisponible();
            }

            return resultado.Data ? null : RespuestaPlanLimit();
        }

        private async Task<IActionResult?> ValidarPlanSateliteCookieAsync()
        {
            var idLicencia = _userContext.IdLicencia;
            if (!idLicencia.HasValue)
                return RespuestaPlanLimit();

            return RespuestaPlanSiNoPermite(await _planLicenciaService.PermiteSateliteAsync(idLicencia.Value));
        }

        private async Task<IActionResult?> ValidarPlanSateliteApiKeyAsync(int idLicencia)
        {
            using (_tenantAccessor.BeginSystemScope("validación de plan satelital (api key)"))
            {
                return RespuestaPlanSiNoPermite(await _planLicenciaService.PermiteSateliteAsync(idLicencia));
            }
        }

        /// <summary>
        /// Valida la API key por licencia usada por Activepieces y otros
        /// procesos externos. La clave se resuelve contra la tabla de claves
        /// (hash SHA-256 en tiempo constante); nunca se acepta una clave
        /// global de automatización para datos de una licencia.
        /// </summary>
        private async Task<OperationResult<ApiKeyValidadaDto>> ValidarApiKeyAsync()
        {
            if (_apiKeyService == null)
            {
                _logger.LogError("No hay servicio de API keys configurado para el endpoint satelital.");
                return OperationResult<ApiKeyValidadaDto>.Failure(
                    "API key inválida.", "API_KEY_UNAVAILABLE");
            }

            var recibida = Request.Headers["x-api-key"].ToString();
            return await _apiKeyService.ValidarAsync(recibida);
        }

        private IActionResult RespuestaApiKeyFallida(OperationResult<ApiKeyValidadaDto> validacion)
        {
            if (validacion.ErrorCode is "DATABASE_ERROR" or "API_KEY_UNAVAILABLE")
            {
                _logger.LogError(
                    "No se pudo validar la API key por un error interno: {ErrorCode}",
                    validacion.ErrorCode);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    success = false,
                    message = "Servicio de autenticación no disponible. Reintente más tarde."
                });
            }

            return Unauthorized(new { success = false, message = "API key inválida." });
        }

        /// <summary>
        /// Valida el rol del usuario autenticado por cookie antes de una escritura
        /// administrativa. SuperAdmin siempre pasa (incluso simulando una licencia).
        /// El filtro [Authorize] de la clase garantiza la autenticación; acá se
        /// valida además el rol y se rechaza un rol ausente o inválido.
        /// </summary>
        private void ValidarAutorizacion(Roles[] rolesPermitidos)
        {
            if (HttpContext.User.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no está autenticado");

            var valorRol = HttpContext.User.FindFirst(ClaimTypes.Role)?.Value;

            if (!int.TryParse(valorRol, out var rolNumerico) ||
                !Enum.IsDefined(typeof(Roles), rolNumerico))
            {
                _logger.LogError(
                    "Acceso denegado: Usuario {UserName} sin rol válido intentó acceder a {Path}",
                    HttpContext.User.Identity.Name, HttpContext.Request.Path);
                throw new AccessViolationException("USUARIO CON PERMISOS INSUFICIENTES");
            }

            var rol = (Roles)rolNumerico;
            if (rol == Roles.SuperAdmin || rolesPermitidos.Contains(rol))
                return;

            _logger.LogError(
                "Acceso denegado: Usuario {UserName} intentó acceder a {Path}",
                HttpContext.User.Identity.Name, HttpContext.Request.Path);
            throw new AccessViolationException("USUARIO CON PERMISOS INSUFICIENTES");
        }

        /// <summary>
        /// Evita que un mismo lote dispare llamadas a Copernicus en ráfaga.
        /// </summary>
        private bool PermitirActualizacion(int idLote)
        {
            var key = $"satelite:actualizar:{idLote}";

            if (_memoryCache.TryGetValue(key, out _))
                return false;

            _memoryCache.Set(key, true, IntervaloMinimoActualizacion);
            return true;
        }

        // ============================================================
        // TILES WMTS (FASE 0)
        // ============================================================

        /// <summary>
        /// Obtiene un tile de mapa satelital para un índice y fecha específicos.
        /// Los tiles se cachean en disco y se sirven con Cache-Control: public, max-age=604800 (7 días).
        /// </summary>
        /// <param name="z">Zoom level (0-19)</param>
        /// <param name="x">Tile X coordinate</param>
        /// <param name="y">Tile Y coordinate</param>
        /// <param name="indice">Índice: "NDVI" o "NDWI"</param>
        /// <param name="fecha">Fecha en formato YYYY-MM-DD (explícita, obligatoria)</param>
        [HttpGet("tiles/{z}/{x}/{y}.png")]
        [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any, VaryByQueryKeys = ["indice", "fecha"])]
        public async Task<IActionResult> GetTile(
            int z,
            int x,
            int y,
            [FromQuery] string indice,
            [FromQuery] string fecha)
        {
            // Validar fecha explícita
            if (string.IsNullOrWhiteSpace(fecha) || !DateOnly.TryParseExact(fecha, "yyyy-MM-dd", out _))
            {
                return BadRequest(new { error = "El parámetro 'fecha' es obligatorio y debe ser YYYY-MM-DD explícito." });
            }

            // Validar índice
            var indicesValidos = new[] { "NDVI", "NDWI" };
            if (string.IsNullOrWhiteSpace(indice) || !indicesValidos.Contains(indice.ToUpperInvariant()))
            {
                return BadRequest(new { error = $"Índice inválido. Valores permitidos: {string.Join(", ", indicesValidos)}." });
            }

            try
            {
                var errorPlan = await ValidarPlanSateliteCookieAsync();
                if (errorPlan != null)
                    return errorPlan;

                var tileBytes = await _sateliteService.GetTileAsync(z, x, y, indice.ToUpperInvariant(), fecha);

                if (tileBytes == null)
                {
                    _logger.LogWarning("Tile no disponible: {Indice} {Fecha} z={Z} x={X} y={Y}",
                        indice, fecha, z, x, y);
                    return NotFound();
                }

                // Cache-Control: 7 días (el TTL en disco ya maneja la expiración)
                Response.Headers["Cache-Control"] = "public, max-age=604800";
                Response.Headers["X-Tile-Source"] = "agroform-proxy";
                Response.Headers["X-Tile-Indice"] = indice.ToUpperInvariant();
                Response.Headers["X-Tile-Fecha"] = fecha;

                return File(tileBytes, "image/png");
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error sirviendo tile satelital: {Indice} {Fecha}", indice, fecha);
                return StatusCode(500, new { error = "Error interno al procesar tile satelital." });
            }
        }

        // ============================================================
        // DATOS ANALÍTICOS (FASE 1)
        // ============================================================

        /// <summary>
        /// Obtiene los índices satelitales persistidos para un lote específico.
        /// </summary>
        /// <param name="idLote">ID del lote</param>
        /// <param name="idCampania">Campaña para filtrar (opcional)</param>
        [HttpGet("indices/lote/{idLote}")]
        public async Task<IActionResult> GetIndicesLote(int idLote, [FromQuery] int? idCampania = null)
        {
            try
            {
                var errorPlan = await ValidarPlanSateliteCookieAsync();
                if (errorPlan != null)
                    return errorPlan;

                // Validar pertenencia: el query filter resuelve la licencia activa.
                var lote = await _loteService.GetByIdAsync(idLote);
                if (!lote.Success)
                {
                    return Ok(new GenericResponse<IndicesSatelitalesLoteDto>
                    {
                        Success = false,
                        Message = "No hay datos satelitales para este lote. Los datos se poblarán con el próximo ciclo de actualización.",
                        Object = null
                    });
                }

                var indices = await _sateliteService.GetIndicesLoteAsync(idLote, idCampania);
                if (indices == null)
                {
                    return Ok(new GenericResponse<IndicesSatelitalesLoteDto>
                    {
                        Success = false,
                        Message = "No hay datos satelitales para este lote. Los datos se poblarán con el próximo ciclo de actualización.",
                        Object = null
                    });
                }

                return Ok(new GenericResponse<IndicesSatelitalesLoteDto>
                {
                    Success = true,
                    Object = indices,
                    Message = "Datos satelitales obtenidos correctamente"
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener índices satelitales del lote {IdLote}", idLote);
                return StatusCode(500, new GenericResponse<IndicesSatelitalesLoteDto>
                {
                    Success = false,
                    Message = "Error interno al obtener datos satelitales"
                });
            }
        }

        /// <summary>
        /// Obtiene los índices satelitales promedio para un campo completo.
        /// </summary>
        /// <param name="idCampo">ID del campo</param>
        /// <param name="idCampania">Campaña para filtrar (opcional)</param>
        [HttpGet("indices/campo/{idCampo}")]
        public async Task<IActionResult> GetIndicesCampo(int idCampo, [FromQuery] int? idCampania = null)
        {
            try
            {
                var errorPlan = await ValidarPlanSateliteCookieAsync();
                if (errorPlan != null)
                    return errorPlan;

                // Validar pertenencia: el query filter resuelve la licencia activa.
                var campo = await _campoService.GetByIdAsync(idCampo);
                if (!campo.Success)
                {
                    return Ok(new GenericResponse<IndicesSatelitalesLoteDto>
                    {
                        Success = false,
                        Message = "No hay datos satelitales para este campo.",
                        Object = null
                    });
                }

                var indices = await _sateliteService.GetIndicesCampoAsync(idCampo, idCampania);
                if (indices == null)
                {
                    return Ok(new GenericResponse<IndicesSatelitalesLoteDto>
                    {
                        Success = false,
                        Message = "No hay datos satelitales para este campo.",
                        Object = null
                    });
                }

                return Ok(new GenericResponse<IndicesSatelitalesLoteDto>
                {
                    Success = true,
                    Object = indices,
                    Message = "Datos satelitales del campo obtenidos correctamente"
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener índices satelitales del campo {IdCampo}", idCampo);
                return StatusCode(500, new GenericResponse<IndicesSatelitalesLoteDto>
                {
                    Success = false,
                    Message = "Error interno al obtener datos satelitales"
                });
            }
        }

        /// <summary>
        /// Obtiene la lista de lotes pendientes de actualización satelital.
        /// Usado por Activepieces para orquestar actualizaciones batch.
        /// </summary>
        /// <param name="diasSinActualizar">Días sin actualizar para considerar pendiente. Default: 5</param>
        /// <param name="idLicencia">Opcional con API key: si llega, debe coincidir con la licencia de la clave.</param>
        [HttpGet("pendientes")]
        [AllowAnonymous]
        public async Task<IActionResult> GetLotesPendientes(
            [FromQuery] int diasSinActualizar = 5,
            [FromQuery] int? idLicencia = null)
        {
            try
            {
                List<LotePendienteActualizacionDto> pendientes;

                if (User.Identity?.IsAuthenticated == true)
                {
                    var errorPlan = await ValidarPlanSateliteCookieAsync();
                    if (errorPlan != null)
                        return errorPlan;

                    pendientes = await _sateliteService.GetLotesPendientesAsync(diasSinActualizar);
                }
                else
                {
                    var validacionKey = await ValidarApiKeyAsync();
                    if (!validacionKey.Success)
                        return RespuestaApiKeyFallida(validacionKey);

                    var licenciaKey = validacionKey.Data!.IdLicencia;
                    if (idLicencia.HasValue && idLicencia.Value != licenciaKey)
                        return BadRequest(new
                        {
                            success = false,
                            message = "El parámetro 'idLicencia' no coincide con la licencia de la API key."
                        });

                    var errorPlan = await ValidarPlanSateliteApiKeyAsync(licenciaKey);
                    if (errorPlan != null)
                        return errorPlan;

                    // El scheduler no tiene tenant propio: opera en scope de sistema
                    // acotado a la licencia resuelta desde la API key.
                    using (_tenantAccessor.BeginSystemScope("scheduler satelital (api key)"))
                    {
                        pendientes = await _sateliteService.GetLotesPendientesAsync(diasSinActualizar, licenciaKey);
                    }
                }

                return Ok(new GenericResponse<List<LotePendienteActualizacionDto>>
                {
                    Success = true,
                    Object = pendientes,
                    Message = $"Se encontraron {pendientes.Count} lotes pendientes de actualización"
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener lotes pendientes de actualización satelital");
                return StatusCode(500, new GenericResponse<List<LotePendienteActualizacionDto>>
                {
                    Success = false,
                    Message = "Error al obtener lotes pendientes"
                });
            }
        }

        /// <summary>
        /// Valida ModelState y consistencia del rango de fechas recibido por body.
        /// </summary>
        private IActionResult? ValidarRequestActualizacion(IndicesSatelitalesRequest? request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Parámetros inválidos. Revise las fechas (formato YYYY-MM-DD)."
                });
            }

            if (request?.FechaDesde.HasValue == true &&
                request.FechaHasta.HasValue &&
                request.FechaDesde.Value.Date > request.FechaHasta.Value.Date)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "La fecha desde no puede ser posterior a la fecha hasta."
                });
            }

            return null;
        }

        private IActionResult RespuestaErrorActualizacion(
            int idLote, OperationResult<int> resultado, bool esApiKey)
        {
            _logger.LogWarning(
                "No se pudo actualizar el lote {IdLote}{Origen}: {ErrorCode} {ErrorMessage}",
                idLote, esApiKey ? " (api key)" : string.Empty,
                resultado.ErrorCode, resultado.ErrorMessage);

            var statusCode = resultado.ErrorCode == "NOT_FOUND"
                ? StatusCodes.Status404NotFound
                : resultado.ErrorCode == "GEOMETRY_MISSING"
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status502BadGateway;

            return StatusCode(statusCode, new
            {
                success = false,
                message = resultado.ErrorMessage
            });
        }

        /// <summary>
        /// Actualiza bajo demanda los índices satelitales de un lote.
        /// Consulta Copernicus Statistical API y persiste en SQL.
        /// </summary>
        /// <param name="idLote">ID del lote a actualizar</param>
        /// <param name="request">Parámetros opcionales (fecha desde/hasta)</param>
        [HttpPost("actualizar/{idLote}")]
        public async Task<IActionResult> ActualizarIndicesLote(
            int idLote,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] IndicesSatelitalesRequest? request = null)
        {
            // Escritura administrativa con cookie: solo Administrador/SuperAdmin.
            ValidarAutorizacion(new[] { Roles.Administrador });

            var errorPlan = await ValidarPlanSateliteCookieAsync();
            if (errorPlan != null)
                return errorPlan;

            var validacion = ValidarRequestActualizacion(request);
            if (validacion != null)
                return validacion;

            try
            {
                var licenciaActual = _userContext.IdLicencia;
                if (!licenciaActual.HasValue)
                    return RespuestaPlanLimit();

                // Validar pertenencia antes de disparar llamadas a Copernicus.
                var lote = await _loteService.GetByIdAsync(idLote);
                if (!lote.Success || lote.Data == null || lote.Data.IdLicencia != licenciaActual.Value)
                    return NotFound(new { success = false, message = "Lote no encontrado." });

                if (!PermitirActualizacion(idLote))
                    return StatusCode(429, new { success = false, message = "Actualización en curso o solicitada recientemente. Intentá nuevamente en un minuto." });

                var resultado = await _sateliteService.ActualizarIndicesLoteAsync(
                    idLote,
                    licenciaActual.Value,
                    request?.FechaDesde,
                    request?.FechaHasta);

                if (!resultado.Success)
                    return RespuestaErrorActualizacion(idLote, resultado, esApiKey: false);

                var registrosInsertados = resultado.Data;
                return Ok(new
                {
                    success = true,
                    message = $"Actualización completada. {registrosInsertados} registros insertados.",
                    registrosInsertados
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar índices satelitales del lote {IdLote}", idLote);
                return StatusCode(500, new
                {
                    success = false,
                    message = "Error al actualizar el lote."
                });
            }
        }

        /// <summary>
        /// Variante para Activepieces: autenticación por API key por licencia en
        /// lugar de cookie + antiforgery. La licencia se deriva de la propia API
        /// key y el lote debe pertenecer a esa licencia.
        /// </summary>
        [HttpPost("api/actualizar/{idLote}")]
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> ActualizarIndicesLoteApi(
            int idLote,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] IndicesSatelitalesRequest? request = null)
        {
            var validacionKey = await ValidarApiKeyAsync();
            if (!validacionKey.Success)
                return RespuestaApiKeyFallida(validacionKey);

            var licenciaKey = validacionKey.Data!.IdLicencia;

            var errorPlan = await ValidarPlanSateliteApiKeyAsync(licenciaKey);
            if (errorPlan != null)
                return errorPlan;

            var validacion = ValidarRequestActualizacion(request);
            if (validacion != null)
                return validacion;

            try
            {
                // Validar la existencia y pertenencia del lote antes del rate
                // limit para no penalizar un id inexistente o ajeno y
                // devolver 404 en lugar de 500.
                using (_tenantAccessor.BeginSystemScope("scheduler satelital (api key)"))
                {
                    var lote = await _loteService.GetByIdAsync(idLote);
                    if (!lote.Success || lote.Data == null || lote.Data.IdLicencia != licenciaKey)
                        return NotFound(new { success = false, message = "Lote no encontrado." });
                }

                if (!PermitirActualizacion(idLote))
                    return StatusCode(429, new { success = false, message = "Actualización en curso o solicitada recientemente. Intentá nuevamente en un minuto." });

                OperationResult<int> resultado;

                // El job no tiene tenant propio: scope de sistema explícito. Se
                // pasa la licencia de la API key como licencia esperada para que
                // el servicio no pueda operar sobre un lote de otra licencia.
                using (_tenantAccessor.BeginSystemScope("scheduler satelital (api key)"))
                {
                    resultado = await _sateliteService.ActualizarIndicesLoteAsync(
                        idLote,
                        licenciaKey,
                        request?.FechaDesde,
                        request?.FechaHasta);
                }

                if (!resultado.Success)
                    return RespuestaErrorActualizacion(idLote, resultado, esApiKey: true);

                var registrosInsertados = resultado.Data;
                return Ok(new
                {
                    success = true,
                    message = $"Actualización completada. {registrosInsertados} registros insertados.",
                    registrosInsertados
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar índices satelitales del lote {IdLote} (api key)", idLote);
                return StatusCode(500, new
                {
                    success = false,
                    message = "Error al actualizar lote."
                });
            }
        }

        // ============================================================
        // HEALTH CHECK
        // ============================================================
        /// <summary>
        /// Verifica la salud del servicio satelital probando conexión OAuth con Copernicus Data Space Ecosystem.
        /// </summary>
        [HttpGet("health")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicies.SateliteHealth)]
        public async Task<IActionResult> Health()
        {
            var ok = await _sateliteService.HealthCheckAsync();

            return Ok(new
            {
                status = ok ? "healthy" : "unhealthy",
                service = "satelite",
                timestamp = TimeHelper.GetArgentinaTime(),
                copernicusConnected = ok
            });
        }
    }
}
