using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class OfflineController : Controller
    {
        // Fallbacks documentados para cuando no existe configuración de
        // CamposLaborUnidad: Hectárea (6), Kg/Ha (1), Lt/Ha (3), Kg (2),
        // Tn/Ha (7). Volumen y dosis de pulverización usan Lt/Ha (3); la dosis
        // de fertilización usa Kg/Ha (1).
        private static readonly UnidadOfflineDto UnidadSuperficieFallback =
            new() { Id = 6, Nombre = "Hectárea", Sigla = "Ha" };
        private static readonly UnidadOfflineDto UnidadDensidadFallback =
            new() { Id = 1, Nombre = "Kilogramo por Hectárea", Sigla = "Kg/Ha" };
        private static readonly UnidadOfflineDto UnidadVolumenFallback =
            new() { Id = 3, Nombre = "Litro por Hectárea", Sigla = "Lt/Ha" };
        private static readonly UnidadOfflineDto UnidadDosisPulverizacionFallback =
            new() { Id = 3, Nombre = "Litro por Hectárea", Sigla = "Lt/Ha" };
        private static readonly UnidadOfflineDto UnidadDosisFertilizacionFallback =
            new() { Id = 1, Nombre = "Kilogramo por Hectárea", Sigla = "Kg/Ha" };
        private static readonly UnidadOfflineDto UnidadCantidadFallback =
            new() { Id = 2, Nombre = "Kilogramo", Sigla = "Kg" };
        private static readonly UnidadOfflineDto UnidadRendimientoFallback =
            new() { Id = 7, Nombre = "Tonelada por Hectárea", Sigla = "Tn/Ha" };
        private static readonly UnidadOfflineDto UnidadSuperficieCosechadaFallback =
            new() { Id = 6, Nombre = "Hectárea", Sigla = "Ha" };

        private readonly ILogger<OfflineController> _logger;
        private readonly ICampaniaService _campaniaService;
        private readonly ILoteService _loteService;
        private readonly ICicloCultivoService _cicloCultivoService;
        private readonly ICultivoService _cultivoService;
        private readonly ICatalogoService _catalogoService;
        private readonly IUnidadMedidaService _unidadMedidaService;
        private readonly IAntiforgery _antiforgery;
        private readonly IOfflineRecentService _offlineRecentService;

        public OfflineController(
            ILogger<OfflineController> logger,
            ICampaniaService campaniaService,
            ILoteService loteService,
            ICicloCultivoService cicloCultivoService,
            ICultivoService cultivoService,
            ICatalogoService catalogoService,
            IUnidadMedidaService unidadMedidaService,
            IAntiforgery antiforgery,
            IOfflineRecentService offlineRecentService)
        {
            _logger = logger;
            _campaniaService = campaniaService;
            _loteService = loteService;
            _cicloCultivoService = cicloCultivoService;
            _cultivoService = cultivoService;
            _catalogoService = catalogoService;
            _unidadMedidaService = unidadMedidaService;
            _antiforgery = antiforgery;
            _offlineRecentService = offlineRecentService;
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            ActualizarCookieIdentidadOffline();
            return View();
        }

        private void ActualizarCookieIdentidadOffline()
        {
            var userContext = HttpContext.RequestServices?.GetService(typeof(IUserContext)) as IUserContext;
            if (userContext != null)
            {
                OfflineIdentityCookie.Escribir(
                    HttpContext,
                    userContext.IdLicencia,
                    userContext.IdUsuario,
                    userContext.IdCampaña);
                return;
            }

            OfflineIdentityCookie.EscribirDesdeUsuario(HttpContext, User);
        }

        [HttpGet]
        public async Task<IActionResult> Datos()
        {
            var user = ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                Response.Headers["Cache-Control"] = "no-store";
                Response.Headers["Pragma"] = "no-cache";

                if (!user.IdLicencia.HasValue)
                {
                    return BadRequest(new GenericResponse<OfflineDatosVM>
                    {
                        Success = false,
                        Message = "No hay una licencia activa para cargar datos sin conexión."
                    });
                }

                var campaniaResult = await _campaniaService.GetCurrent();
                if (!campaniaResult.Success)
                {
                    return BadRequest(new GenericResponse<OfflineDatosVM>
                    {
                        Success = false,
                        Message = campaniaResult.ErrorMessage
                    });
                }

                var campania = campaniaResult.Data!;
                if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                    || campania.EstadosCampania == EstadosCamapaña.Cancelada)
                {
                    return BadRequest(new GenericResponse<OfflineDatosVM>
                    {
                        Success = false,
                        Message = "La campaña activa está finalizada o cancelada; no se pueden cargar datos sin conexión."
                    });
                }

                var lotesResult = await _loteService.GetAllWithDetailsAsync();
                if (!lotesResult.Success)
                {
                    return BadRequest(new GenericResponse<OfflineDatosVM>
                    {
                        Success = false,
                        Message = lotesResult.ErrorMessage
                    });
                }

                var ciclosActivosPorLote = new Dictionary<int, CicloCultivo>();
                if (lotesResult.Data.Count > 0)
                {
                    var ciclosResult = await _cicloCultivoService.ObtenerCiclosActivosAsync();
                    if (!ciclosResult.Success)
                    {
                        return BadRequest(new GenericResponse<OfflineDatosVM>
                        {
                            Success = false,
                            Message = ciclosResult.ErrorMessage
                        });
                    }

                    ciclosActivosPorLote = ciclosResult.Data
                        .GroupBy(c => c.IdLote)
                        .ToDictionary(g => g.Key, g => g.First());
                }

                var lotes = new List<LoteOfflineDto>();
                foreach (var lote in lotesResult.Data)
                {
                    ciclosActivosPorLote.TryGetValue(lote.Id, out var cicloActivo);
                    lotes.Add(new LoteOfflineDto
                    {
                        Id = lote.Id,
                        Nombre = lote.Nombre,
                        CampoNombre = lote.Campo?.Nombre ?? string.Empty,
                        IdCicloActivo = cicloActivo?.Id,
                        IdCultivoActivo = cicloActivo?.IdCultivo
                    });
                }

                var cultivosResult = await _cultivoService.GetVisibleByLicenseAsync();
                if (!cultivosResult.Success)
                {
                    return BadRequest(new GenericResponse<OfflineDatosVM>
                    {
                        Success = false,
                        Message = cultivosResult.ErrorMessage
                    });
                }

                var operacionesResult = await CargarOperacionesAsync();
                if (!operacionesResult.Success)
                {
                    return BadRequest(new GenericResponse<OfflineDatosVM>
                    {
                        Success = false,
                        Message = operacionesResult.ErrorMessage
                    });
                }

                var recientesResult = await _offlineRecentService.ObtenerRecientesAsync(
                    campania.Id, HttpContext.RequestAborted);
                if (!recientesResult.Success)
                {
                    return BadRequest(new GenericResponse<OfflineDatosVM>
                    {
                        Success = false,
                        Message = recientesResult.ErrorMessage
                    });
                }

                var unidades = await CargarUnidadesAsync();
                var csrfToken = _antiforgery.GetAndStoreTokens(HttpContext).RequestToken ?? string.Empty;

                var datos = new OfflineDatosVM
                {
                    IdLicencia = user.IdLicencia.Value,
                    IdUsuario = user.IdUsuario,
                    Campania = new CampaniaOfflineDto
                    {
                        Id = campania.Id,
                        Nombre = campania.Nombre,
                        Estado = campania.EstadosCampania.GetDisplayName()
                    },
                    Lotes = lotes,
                    Cultivos = cultivosResult.Data
                        .Select(c => new CultivoOfflineDto { Id = c.Id, Nombre = c.Nombre })
                        .ToList(),
                    Unidades = unidades,
                    Operaciones = operacionesResult.Data!,
                    OperacionesRecientes = recientesResult.Data ?? new List<OperacionRecienteOfflineDto>(),
                    FechaServidor = TimeHelper.GetArgentinaTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    EsDolarDefault = user.Moneda == Monedas.DolarOficial,
                    CsrfToken = csrfToken
                };

                OfflineIdentityCookie.Escribir(
                    HttpContext,
                    datos.IdLicencia,
                    datos.IdUsuario,
                    datos.Campania.Id);

                return Ok(new GenericResponse<OfflineDatosVM>
                {
                    Success = true,
                    Object = datos,
                    Message = "Datos sin conexión obtenidos correctamente."
                });
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los datos sin conexión.", "Datos");
            }
        }

        private async Task<UnidadesOfflineDto> CargarUnidadesAsync()
        {
            var siembra = await _unidadMedidaService.GetConfigUnidadesAsync((int)TipoActividadEnum.Siembra);
            var pulverizacion = await _unidadMedidaService.GetConfigUnidadesAsync((int)TipoActividadEnum.Pulverizacion);
            var fertilizacion = await _unidadMedidaService.GetConfigUnidadesAsync((int)TipoActividadEnum.Fertilizado);
            var cosecha = await _unidadMedidaService.GetConfigUnidadesAsync((int)TipoActividadEnum.Cosecha);

            return new UnidadesOfflineDto
            {
                Superficie = ObtenerUnidadPredeterminada(siembra, "Superficie", "Superficie", UnidadSuperficieFallback),
                Densidad = ObtenerUnidadPredeterminada(siembra, "Densidad", "Densidad", UnidadDensidadFallback),
                Volumen = ObtenerUnidadPredeterminada(pulverizacion, "Volumen", "Volumen", UnidadVolumenFallback),
                DosisPulverizacion = ObtenerUnidadPredeterminada(
                    pulverizacion, "Dosis", "Dosis", UnidadDosisPulverizacionFallback),
                DosisFertilizacion = ObtenerUnidadPredeterminada(
                    fertilizacion, "Dosis", "Dosis", UnidadDosisFertilizacionFallback),
                Cantidad = ObtenerUnidadPredeterminada(fertilizacion, "Cantidad", "Cantidad", UnidadCantidadFallback),
                Rendimiento = ObtenerUnidadPredeterminada(cosecha, "Rendimiento", "Rendimiento", UnidadRendimientoFallback),
                SuperficieCosechada = ObtenerUnidadPredeterminada(
                    cosecha, "Superficie", "SuperficieCosechada", UnidadSuperficieCosechadaFallback)
            };
        }

        private static UnidadOfflineDto ObtenerUnidadPredeterminada(
            List<CampoUnidadConfigDto>? configuracion,
            string nombreCampo,
            string nombrePropiedad,
            UnidadOfflineDto fallback)
        {
            var campo = configuracion?.FirstOrDefault(c =>
                string.Equals(c.NombreCampo, nombreCampo, StringComparison.OrdinalIgnoreCase)
                && string.Equals(c.NombrePropiedad, nombrePropiedad, StringComparison.OrdinalIgnoreCase));

            if (campo == null)
                return fallback;

            var unidad = campo.Unidades.FirstOrDefault(u => u.Id == campo.IdUnidadPredeterminada);

            return unidad == null
                ? fallback
                : new UnidadOfflineDto { Id = unidad.Id, Nombre = unidad.Nombre, Sigla = unidad.Sigla };
        }

        private async Task<OperationResult<OperacionesOfflineDto>> CargarOperacionesAsync()
        {
            var tiposCatalogo = new[]
            {
                TipoCatalogoEnum.MetodoSiembra,
                TipoCatalogoEnum.ProductoAgroquimico,
                TipoCatalogoEnum.Nutriente,
                TipoCatalogoEnum.TipoFertilizante,
                TipoCatalogoEnum.MetodoAplicacion
            };

            var opciones = new Dictionary<TipoCatalogoEnum, List<OpcionOfflineDto>>();

            foreach (var tipo in tiposCatalogo)
            {
                var resultado = await _catalogoService.GetByTipoForLicenseAsync(tipo);
                if (!resultado.Success)
                {
                    return OperationResult<OperacionesOfflineDto>.Failure(
                        resultado.ErrorMessage, resultado.ErrorCode);
                }

                opciones[tipo] = resultado.Data
                    .Where(c => c.Activo)
                    .Select(c => new OpcionOfflineDto { Id = c.Id, Nombre = c.Nombre })
                    .ToList();
            }

            return OperationResult<OperacionesOfflineDto>.SuccessResult(new OperacionesOfflineDto
            {
                Siembra = new SiembraOfflineDto
                {
                    IdTipoActividad = (int)TipoActividadEnum.Siembra,
                    MetodosSiembra = opciones[TipoCatalogoEnum.MetodoSiembra]
                },
                Pulverizacion = new PulverizacionOfflineDto
                {
                    IdTipoActividad = (int)TipoActividadEnum.Pulverizacion,
                    Productos = opciones[TipoCatalogoEnum.ProductoAgroquimico]
                },
                Fertilizacion = new FertilizacionOfflineDto
                {
                    IdTipoActividad = (int)TipoActividadEnum.Fertilizado,
                    Nutrientes = opciones[TipoCatalogoEnum.Nutriente],
                    TiposFertilizante = opciones[TipoCatalogoEnum.TipoFertilizante],
                    MetodosAplicacion = opciones[TipoCatalogoEnum.MetodoAplicacion]
                },
                Cosecha = new CosechaOfflineDto
                {
                    IdTipoActividad = (int)TipoActividadEnum.Cosecha
                },
                Gasto = new GastoOfflineDto
                {
                    TiposGasto = Enum.GetValues<TipoGastoEnum>()
                        .Select(t => new OpcionOfflineDto { Id = (int)t, Nombre = t.GetDisplayName() })
                        .ToList()
                }
            });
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

            _logger.LogError(ex, "Error en OfflineController.{Endpoint}: {Message}", endpoint, errorMessage);

            return StatusCode(StatusCodes.Status500InternalServerError, new GenericResponse<object>
            {
                Success = false,
                Message = errorMessage
            });
        }
    }
}
