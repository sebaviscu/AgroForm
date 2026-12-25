using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using System.Security.Claims;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class SimulacionController : Controller
    {
        private const string SimLicenciaSessionKey = "SimulacionLicenciaId";
        private const string SimCampaniaSessionKey = "SimulacionCampaniaId";
        private const string OriginalLicenciaSessionKey = "SimulacionOriginalLicenciaId";
        private const string OriginalCampaniaSessionKey = "SimulacionOriginalCampaniaId";
        private const string OriginalGuardadaSessionKey = "SimulacionOriginalGuardada";
        private const string OriginalLicenciaClaimType = "SimulacionOriginalLicencia";
        private const string OriginalCampaniaClaimType = "SimulacionOriginalCampania";

        private readonly IUserContext _userContext;
        private readonly ICampaniaService _campaniaService;
        private readonly ILicenciaService _licenciaService;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IDataProtector _protector;

        public SimulacionController(IUserContext userContext, ICampaniaService campaniaService, ILicenciaService licenciaService, IDataProtectionProvider protectionProvider, ITenantScopeAccessor tenantAccessor)
        {
            _userContext = userContext;
            _campaniaService = campaniaService;
            _licenciaService = licenciaService;
            _tenantAccessor = tenantAccessor;
            _protector = protectionProvider.CreateProtector("AgroForm.Simulation");
        }

        [HttpPost]
        public async Task<IActionResult> SimularLicencia([FromBody] int licenciaId)
        {
            try
            {
                if (!_userContext.IsSuperAdmin)
                {
                    return Json(new { success = false, message = "Acceso denegado. Solo los Super Admin pueden simular licencias." });
                }

                // Validar que la licencia existe antes de simular
                var licenciaResult = await _licenciaService.GetByIdAsync(licenciaId);
                if (!licenciaResult.Success || licenciaResult.Data == null)
                {
                    return Json(new { success = false, message = "La licencia especificada no existe." });
                }

                // Guardar el estado original (incluso ausente) en sesión y en
                // claims de la cookie. La cookie sobrevive a la pérdida de la
                // sesión en memoria; el marcador de sesión distingue "original
                // ausente" de "no hay simulación previa". Si había una
                // simulación activa (sesión o cookie), no se pisan los
                // originales; si sólo quedó un marcador residual sin simulación
                // activa, se descarta y se guarda el estado real actual.
                var habiaSimulacion = HaySimulacionActiva();
                string? originalLicencia;
                string? originalCampania;
                if (!habiaSimulacion)
                {
                    originalLicencia = User.FindFirst("Licencia")?.Value;
                    originalCampania = User.FindFirst("Campania")?.Value;
                    GuardarOriginalEnSesion(OriginalLicenciaSessionKey, originalLicencia);
                    GuardarOriginalEnSesion(OriginalCampaniaSessionKey, originalCampania);
                }
                else
                {
                    originalLicencia = LeerOriginalDeSesionOCookie(OriginalLicenciaSessionKey, OriginalLicenciaClaimType);
                    originalCampania = LeerOriginalDeSesionOCookie(OriginalCampaniaSessionKey, OriginalCampaniaClaimType);
                }
                HttpContext.Session.SetString(OriginalGuardadaSessionKey, "1");

                _userContext.SetSimulatedLicencia(licenciaId);

                // Guardar en sesión encriptado para persistir durante login
                HttpContext.Session.SetString(SimLicenciaSessionKey, _protector.Protect(licenciaId.ToString()));

                // Determinar campaña actual de la licencia simulada y persistirla también.
                // Si la nueva licencia no tiene campaña, hay que limpiar la anterior:
                // de lo contrario quedaría una campaña de otra licencia en contexto.
                // Se abre un scope explícito de la licencia simulada (autorizado
                // sólo para SuperAdmin, ya validado arriba) para que la búsqueda
                // de campaña no dependa de un scope de sistema.
                OperationResult<Campania> campaniaResult;
                using (var simulacionScope = _tenantAccessor.BeginScope(new TenantScope(
                    licenciaId,
                    idCampania: null,
                    _userContext.IdUsuario,
                    _userContext.UserName ?? string.Empty,
                    esSuperAdmin: true)))
                {
                    campaniaResult = await _campaniaService.GetCurrentByLicencia(licenciaId);
                }
                int? campaniaIdToSet = null;
                if (campaniaResult.Success && campaniaResult.Data != null)
                {
                    var campaniaId = campaniaResult.Data.Id;
                    campaniaIdToSet = campaniaId;
                    _userContext.SetSimulatedCampania(campaniaId);
                    HttpContext.Session.SetString(SimCampaniaSessionKey, _protector.Protect(campaniaId.ToString()));
                }
                else
                {
                    _userContext.SetSimulatedCampania(null);
                    HttpContext.Session.Remove(SimCampaniaSessionKey);
                }

                // Actualizar claims de contexto y persistir marca/originales en la cookie.
                await UpdateClaimsAsync(
                    ("Licencia", licenciaId.ToString()),
                    ("Campania", campaniaIdToSet?.ToString()),
                    (UserContext.SimulacionActivaClaimType, "1"),
                    (OriginalLicenciaClaimType, originalLicencia),
                    (OriginalCampaniaClaimType, originalCampania));

                return Json(new {
                    success = true,
                    message = $"Simulando licencia {licenciaId}. Ahora verás el sistema como si fueras un usuario de esa licencia.",
                    isSimulating = true,
                    licenciaId = licenciaId,
                    redirectUrl = Url.Action("Index", "Home")
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return Json(new { success = false, message = "Ocurrió un error al simular la licencia." });
            }
        }

        [HttpPost]
        public async Task<IActionResult> DetenerSimulacion()
        {
            try
            {
                if (!_userContext.IsSuperAdmin)
                {
                    return Json(new { success = false, message = "Acceso denegado." });
                }

                // Se considera simulación activa si existe estado en sesión,
                // en la marca de la cookie o en los originales guardados. El
                // marcador de sesión aislado no alcanza: si quedó residual sin
                // simulación real no debe tocarse los claims propios.
                var habiaSimulacion = HaySimulacionActiva()
                    || !string.IsNullOrWhiteSpace(HttpContext.Session.GetString(OriginalLicenciaSessionKey))
                    || !string.IsNullOrWhiteSpace(HttpContext.Session.GetString(OriginalCampaniaSessionKey))
                    || User.FindFirst(OriginalLicenciaClaimType) != null
                    || User.FindFirst(OriginalCampaniaClaimType) != null;

                if (habiaSimulacion)
                {
                    var originalLicencia = LeerOriginalDeSesionOCookie(OriginalLicenciaSessionKey, OriginalLicenciaClaimType);
                    var originalCampania = LeerOriginalDeSesionOCookie(OriginalCampaniaSessionKey, OriginalCampaniaClaimType);

                    await UpdateClaimsAsync(
                        ("Licencia", originalLicencia),
                        ("Campania", originalCampania),
                        (UserContext.SimulacionActivaClaimType, null),
                        (OriginalLicenciaClaimType, null),
                        (OriginalCampaniaClaimType, null));
                }

                _userContext.ClearSimulation();

                // Limpiar la sesión
                HttpContext.Session.Remove(SimLicenciaSessionKey);
                HttpContext.Session.Remove(SimCampaniaSessionKey);
                HttpContext.Session.Remove(OriginalLicenciaSessionKey);
                HttpContext.Session.Remove(OriginalCampaniaSessionKey);
                HttpContext.Session.Remove(OriginalGuardadaSessionKey);

                return Json(new {
                    success = true,
                    message = "Simulación detenida. Ahora tienes vista de Super Admin nuevamente.",
                    isSimulating = false,
                    redirectUrl = Url.Action("Index", "Administrador")
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return Json(new { success = false, message = "Ocurrió un error al detener la simulación." });
            }
        }

        [HttpGet]
        public IActionResult GetEstadoSimulacion()
        {
            try
            {
                return Json(new {
                    isSimulating = _userContext.IsSimulating,
                    isSuperAdmin = _userContext.IsSuperAdmin,
                    licenciaActual = _userContext.IdLicencia
                });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return Json(new { success = false, message = "Ocurrió un error al obtener el estado." });
            }
        }

        private bool HaySimulacionActiva()
        {
            return _userContext.IsSimulating
                || string.Equals(
                    User.FindFirst(UserContext.SimulacionActivaClaimType)?.Value,
                    "1",
                    StringComparison.Ordinal)
                || !string.IsNullOrWhiteSpace(HttpContext.Session.GetString(SimLicenciaSessionKey))
                || !string.IsNullOrWhiteSpace(HttpContext.Session.GetString(SimCampaniaSessionKey));
        }

        private void GuardarOriginalEnSesion(string sessionKey, string? originalValue)
        {
            if (string.IsNullOrWhiteSpace(originalValue))
                HttpContext.Session.Remove(sessionKey);
            else
                HttpContext.Session.SetString(sessionKey, _protector.Protect(originalValue));
        }

        private string? LeerOriginalDeSesionOCookie(string sessionKey, string claimType)
        {
            var encrypted = HttpContext.Session.GetString(sessionKey);
            if (!string.IsNullOrWhiteSpace(encrypted))
            {
                try
                {
                    var descifrado = _protector.Unprotect(encrypted);
                    if (!string.IsNullOrWhiteSpace(descifrado))
                        return descifrado;
                }
                catch
                {
                    // Si falla la desencriptación, se intenta el respaldo en cookie.
                }
            }

            var claim = User.FindFirst(claimType)?.Value;
            return string.IsNullOrWhiteSpace(claim) ? null : claim;
        }

        private async Task UpdateClaimsAsync(params (string ClaimType, string? Value)[] updates)
        {
            var user = HttpContext.User;
            if (user?.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no está autenticado.");

            var tiposActualizados = new HashSet<string>(
                updates.Select(u => u.ClaimType),
                StringComparer.Ordinal);
            var claims = user.Claims.Where(c => !tiposActualizados.Contains(c.Type)).ToList();
            foreach (var (claimType, value) in updates)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    claims.Add(new Claim(claimType, value));
            }

            var claimsIdentity = new ClaimsIdentity(claims, "AgroFormAuth");
            var claimsPrincipal = new ClaimsPrincipal(claimsIdentity);

            var properties = new AuthenticationProperties
            {
                AllowRefresh = true,
                IsPersistent = (HttpContext.Request.Cookies["AgroFormAuth"] != null)
            };

            await HttpContext.SignInAsync("AgroFormAuth", claimsPrincipal, properties);
            HttpContext.User = claimsPrincipal;
        }
    }
}
