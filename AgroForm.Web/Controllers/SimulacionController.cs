using AgroForm.Model;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using AgroForm.Business.Contracts;
using System.Security.Claims;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class SimulacionController : Controller
    {
        private readonly IUserContext _userContext;
        private readonly ICampaniaService _campaniaService;
        private readonly ILicenciaService _licenciaService;
        private readonly IDataProtector _protector;

        public SimulacionController(IUserContext userContext, ICampaniaService campaniaService, ILicenciaService licenciaService, IDataProtectionProvider protectionProvider)
        {
            _userContext = userContext;
            _campaniaService = campaniaService;
            _licenciaService = licenciaService;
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

                _userContext.SetSimulatedLicencia(licenciaId);
                
                // Guardar en sesión encriptado para persistir durante login
                HttpContext.Session.SetString("SimulacionLicenciaId", _protector.Protect(licenciaId.ToString()));

                // Determinar campaña actual de la licencia simulada y persistirla también.
                // Si la nueva licencia no tiene campaña, hay que limpiar la anterior:
                // de lo contrario quedaría una campaña de otra licencia en contexto.
                var campaniaResult = await _campaniaService.GetCurrentByLicencia(licenciaId);
                int? campaniaIdToSet = null;
                if (campaniaResult.Success && campaniaResult.Data != null)
                {
                    var campaniaId = campaniaResult.Data.Id;
                    campaniaIdToSet = campaniaId;
                    _userContext.SetSimulatedCampania(campaniaId);
                    HttpContext.Session.SetString("SimulacionCampaniaId", _protector.Protect(campaniaId.ToString()));
                }
                else
                {
                    _userContext.SetSimulatedCampania(null);
                    HttpContext.Session.Remove("SimulacionCampaniaId");
                }

                // Guardar valores originales para restaurar al detener simulación.
                // Solo la primera simulación guarda los valores reales; si se
                // simula otra licencia encima, no hay que pisarlos con la anterior.
                var originalLicencia = User.FindFirst("Licencia")?.Value;
                var originalCampania = User.FindFirst("Campania")?.Value;
                if (string.IsNullOrWhiteSpace(HttpContext.Session.GetString("SimulacionOriginalLicenciaId"))
                    && !string.IsNullOrWhiteSpace(originalLicencia))
                    HttpContext.Session.SetString("SimulacionOriginalLicenciaId", _protector.Protect(originalLicencia));
                if (string.IsNullOrWhiteSpace(HttpContext.Session.GetString("SimulacionOriginalCampaniaId"))
                    && !string.IsNullOrWhiteSpace(originalCampania))
                    HttpContext.Session.SetString("SimulacionOriginalCampaniaId", _protector.Protect(originalCampania));

                // Actualizar claims para que la UI (selector campañas) refleje el contexto simulado
                await UpdateClaimAsync("Licencia", licenciaId.ToString());
                await UpdateClaimAsync("Campania", campaniaIdToSet?.ToString() ?? string.Empty);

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

                // Restaurar claims originales si existen
                var encryptedOriginalLicencia = HttpContext.Session.GetString("SimulacionOriginalLicenciaId");
                if (!string.IsNullOrWhiteSpace(encryptedOriginalLicencia))
                {
                    try
                    {
                        var originalLicencia = _protector.Unprotect(encryptedOriginalLicencia);
                        await UpdateClaimAsync("Licencia", originalLicencia);
                    }
                    catch
                    {
                        // Si falla desencriptación, ignorar
                    }
                }
                var encryptedOriginalCampania = HttpContext.Session.GetString("SimulacionOriginalCampaniaId");
                if (!string.IsNullOrWhiteSpace(encryptedOriginalCampania))
                {
                    try
                    {
                        var originalCampania = _protector.Unprotect(encryptedOriginalCampania);
                        await UpdateClaimAsync("Campania", originalCampania);
                    }
                    catch { }
                }

                _userContext.ClearSimulation();

                // Limpiar la sesión
                HttpContext.Session.Remove("SimulacionLicenciaId");
                HttpContext.Session.Remove("SimulacionCampaniaId");
                HttpContext.Session.Remove("SimulacionOriginalLicenciaId");
                HttpContext.Session.Remove("SimulacionOriginalCampaniaId");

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

        private async Task UpdateClaimAsync(string claimType, string newValue)
        {
            var user = HttpContext.User;
            if (user?.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("El usuario no está autenticado.");

            var claims = user.Claims.ToList();
            var claimToRemove = claims.FirstOrDefault(c => c.Type == claimType);
            if (claimToRemove != null)
            {
                claims.Remove(claimToRemove);
            }
            claims.Add(new Claim(claimType, newValue));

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
