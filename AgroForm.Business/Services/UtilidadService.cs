using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class UtilidadService
    {
        /// <summary>
        /// Prefijo de la entrada de IMemoryCache donde se guarda el resultado de
        /// revalidar una sesión durante un minuto.
        /// </summary>
        public const string SessionCacheKeyPrefix = "SesionValidada:";

        /// <summary>
        /// Construye la clave de IMemoryCache usada para revalidar la sesión de
        /// un usuario, sin duplicar el formato en los llamadores.
        /// </summary>
        public static string ObtenerClaveCacheSesion(int idUsuario)
            => SessionCacheKeyPrefix + idUsuario.ToString(CultureInfo.InvariantCulture);

        // La cookie puede llegar a OnValidatePrincipal en cada request. Se
        // revalida contra la base como máximo una vez por minuto por usuario:
        // el resto de los requests usan la foto cacheada (usuario, rol,
        // licencia y prueba).
        private static readonly TimeSpan SessionCacheDuration = TimeSpan.FromMinutes(1);

        public static T GetClaimValue<T>(ClaimsPrincipal user, string claimType)
        {
            var claim = user.Claims.FirstOrDefault(c => c.Type == claimType);
            if (claim == null)
                return default;

            try
            {
                var targetType = typeof(T);
                if (Nullable.GetUnderlyingType(targetType) != null)
                {
                    targetType = Nullable.GetUnderlyingType(targetType);
                }

                if (targetType.IsEnum)
                {
                    // Enum.TryParse acepta valores numéricos no definidos
                    // (por ejemplo "99"); IsDefined evita que un rol
                    // inventado se trate como un rol válido.
                    if (Enum.TryParse(targetType, claim.Value, out var result)
                        && result != null
                        && Enum.IsDefined(targetType, result))
                    {
                        return (T)result;
                    }
                    return default;
                }

                return (T)Convert.ChangeType(claim.Value, targetType);
            }
            catch
            {
                return default;
            }
        }

        /// <summary>
        /// Lee el rol del principal sin convertir la ausencia (o un valor
        /// inválido) en <see cref="Roles.Administrador"/>, que es el valor 0
        /// del enum. Devuelve null y el llamador debe rechazar la sesión.
        /// </summary>
        public static Roles? GetRol(ClaimsPrincipal user)
        {
            var claim = user?.Claims.FirstOrDefault(c => c.Type == ClaimTypes.Role);
            if (claim == null || string.IsNullOrWhiteSpace(claim.Value))
                return null;

            if (!Enum.TryParse<Roles>(claim.Value, ignoreCase: true, out var rol))
                return null;

            return Enum.IsDefined(typeof(Roles), rol) ? rol : null;
        }

        /// <summary>
        /// Revalida la cookie de autenticación contra la base. Es la lógica de
        /// <c>CookieAuthenticationEvents.OnValidatePrincipal</c>:
        ///   - el usuario existe y está activo;
        ///   - si no es SuperAdmin, tiene licencia activa y, si es de prueba,
        ///     no está vencida;
        ///   - el rol del claim coincide con el rol actual de la base;
        ///   - la licencia del claim sigue siendo la del usuario.
        /// Cualquier falla devuelve false para que el caller rechace el
        /// principal y cierre la sesión.
        /// </summary>
        /// <remarks>
        /// Corre antes del middleware que abre el scope del tenant, por eso
        /// abre un <see cref="ITenantScopeAccessor.BeginSystemScope"/> explícito
        /// y acotado únicamente a las consultas de esta validación.
        /// </remarks>
        public static async Task<bool> ValidarSesionAsync(
            ClaimsPrincipal? principal,
            IUsuarioService usuarioService,
            ILicenciaService licenciaService,
            ITenantScopeAccessor tenantAccessor,
            IMemoryCache cache,
            ILogger logger,
            DateTime? ahora = null,
            ISuscripcionVigenciaService? suscripcionVigenciaService = null)
        {
            if (principal?.Identity?.IsAuthenticated != true)
                return false;

            var idClaim = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(idClaim, out var idUsuario) || idUsuario <= 0)
            {
                logger.LogWarning("Sesión rechazada: falta el identificador de usuario en la cookie");
                return false;
            }

            var rolClaim = GetRol(principal);
            if (!rolClaim.HasValue)
            {
                logger.LogWarning("Sesión rechazada: rol ausente o inválido para el usuario {IdUsuario}", idUsuario);
                return false;
            }

            try
            {
                var cacheKey = ObtenerClaveCacheSesion(idUsuario);

                var datos = await cache.GetOrCreateAsync<DatosSesionUsuario?>(cacheKey, async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = SessionCacheDuration;

                    // OnValidatePrincipal corre antes de que el request abra el
                    // scope del tenant: la consulta del usuario necesita un scope
                    // de sistema explícito y acotado a esta validación.
                    Usuario? usuario;
                    using (tenantAccessor.BeginSystemScope("revalidación de sesión"))
                    {
                        var usuarioResult = await usuarioService.GetByIdAsync(idUsuario);
                        if (!usuarioResult.Success)
                        {
                            logger.LogWarning(
                                "Sesión rechazada: no se pudo leer el usuario {IdUsuario} ({ErrorCode})",
                                idUsuario,
                                usuarioResult.ErrorCode);
                            return null;
                        }

                        usuario = usuarioResult.Data;
                        if (usuario is null)
                        {
                            logger.LogWarning("Sesión rechazada: el usuario {IdUsuario} no existe", idUsuario);
                            return null;
                        }
                    }

                    if (!usuario.Activo)
                        return new DatosSesionUsuario(false, usuario.Rol, false, usuario.IdLicencia, false, false, null, null);

                    // El SuperAdmin puede operar sin licencia propia (simula una).
                    // La única fuente de verdad del rol privilegiado es Roles.SuperAdmin;
                    // el flag booleano histórico no debe saltar la validación de licencia.
                    if (usuario.Rol == Roles.SuperAdmin)
                        return new DatosSesionUsuario(true, usuario.Rol, true, usuario.IdLicencia, true, false, null, null);

                    if (!usuario.IdLicencia.HasValue)
                        return new DatosSesionUsuario(true, usuario.Rol, false, null, false, false, null, null);

                    if (suscripcionVigenciaService != null)
                        await suscripcionVigenciaService.EvaluarLicenciaAsync(usuario.IdLicencia.Value);

                    // Lectura de la licencia propia con un scope explícito de esa
                    // licencia (la RLS de Licencias sólo permite la fila propia o
                    // el scope de sistema). Se evita GetByIdAsync porque acá no
                    // hay claims de IUserContext todavía.
                    OperationResult<Licencia> licenciaResult;
                    using (tenantAccessor.BeginScope(new TenantScope(
                        usuario.IdLicencia.Value,
                        null,
                        usuario.Id,
                        usuario.Nombre ?? string.Empty,
                        esSuperAdmin: false)))
                    {
                        licenciaResult = await licenciaService.ObtenerParaLoginAsync(usuario.IdLicencia.Value);
                    }
                    var licencia = licenciaResult.Success ? licenciaResult.Data : null;

                    var idClienteAsesor = PermisosRol.EsSoloLectura(usuario.Rol)
                        ? usuario.IdClienteAsesor
                        : null;

                    return new DatosSesionUsuario(
                        true,
                        usuario.Rol,
                        false,
                        usuario.IdLicencia,
                        licencia?.Activo == true,
                        licencia?.EsPrueba == true,
                        licencia?.FechaFinPrueba,
                        idClienteAsesor);
                });

                if (datos is null)
                    return false;

                if (!datos.Activo)
                {
                    logger.LogWarning("Sesión rechazada: el usuario {IdUsuario} está inactivo", idUsuario);
                    return false;
                }

                if (datos.Rol != rolClaim.Value)
                {
                    logger.LogWarning("Sesión rechazada: el rol del usuario {IdUsuario} cambió", idUsuario);
                    return false;
                }

                if (datos.EsSuperAdmin)
                    return true;

                // La cookie debe seguir apuntando a la licencia actual del
                // usuario; si se reasignó, hace falta un login nuevo.
                var licenciaClaim = GetClaimValue<int?>(principal, "Licencia");
                if (licenciaClaim != datos.IdLicencia)
                {
                    logger.LogWarning("Sesión rechazada: la licencia del usuario {IdUsuario} cambió", idUsuario);
                    return false;
                }

                // El alcance por cliente también debe coincidir con la base:
                // si el administrador reasignó el cliente, la cookie vieja se rechaza.
                var clienteClaim = GetClaimValue<int?>(principal, "ClienteAsesor");
                if (clienteClaim != datos.IdClienteAsesor)
                {
                    logger.LogWarning("Sesión rechazada: el cliente asignado del usuario {IdUsuario} cambió", idUsuario);
                    return false;
                }

                if (!datos.LicenciaActiva)
                {
                    logger.LogWarning("Sesión rechazada: la licencia {IdLicencia} está inactiva", datos.IdLicencia);
                    return false;
                }

                if (datos.LicenciaEsPrueba && datos.LicenciaFechaFinPrueba.HasValue)
                {
                    var hoy = (ahora ?? TimeHelper.GetArgentinaTime()).Date;
                    if (datos.LicenciaFechaFinPrueba.Value.Date <= hoy)
                    {
                        logger.LogWarning("Sesión rechazada: la licencia de prueba {IdLicencia} expiró", datos.IdLicencia);
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                // Fail-closed: si no se puede revalidar, se fuerza un login.
                logger.LogError(ex, "Error al revalidar la sesión del usuario {IdUsuario}", idUsuario);
                return false;
            }
        }

        public static decimal? CalcularCostoARS(decimal? costo, bool esDolar, decimal tipoCambioUSD)
        {
            if (costo == null) return null;
            return esDolar ? costo * tipoCambioUSD : costo;
        }

        public static decimal? CalcularCostoUSD(decimal? costo, bool esDolar, decimal tipoCambioUSD)
        {
            if (costo == null) return null;
            return esDolar ? costo : costo / tipoCambioUSD;
        }

        /// <summary>
        /// Foto de los datos que autorizan la sesión, cacheada por un minuto
        /// para no consultar la base en cada request.
        /// </summary>
        private sealed record DatosSesionUsuario(
            bool Activo,
            Roles Rol,
            bool EsSuperAdmin,
            int? IdLicencia,
            bool LicenciaActiva,
            bool LicenciaEsPrueba,
            DateTime? LicenciaFechaFinPrueba,
            int? IdClienteAsesor);
    }
}
