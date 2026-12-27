using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Utilities
{
    public class UserContext : IUserContext
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IDataProtector _protector;
        private UserAuth _user;
        private int? _simulatedLicenciaId;
        private int? _simulatedCampaniaId;
        private int? _campaniaActivaId;
        private bool _simulationLoaded;
        private bool _campaignLoaded;
        private bool _isInLoginProcess;

        private const string SimLicenciaSessionKey = "SimulacionLicenciaId";
        private const string SimCampaniaSessionKey = "SimulacionCampaniaId";
        private const string SimOriginalGuardadaSessionKey = "SimulacionOriginalGuardada";
        private const string CampaniaActivaSessionKey = "CampaniaActiva";
        public const string SimulacionActivaClaimType = "SimulacionActiva";

        public UserContext(IHttpContextAccessor httpContextAccessor, IDataProtectionProvider protectionProvider)
        {
            _httpContextAccessor = httpContextAccessor;
            _protector = protectionProvider.CreateProtector("AgroForm.Simulation");
        }

        public void SetLoginProcess(bool isInLogin)
        {
            _isInLoginProcess = isInLogin;
        }

        public int? IdLicencia 
        {
            get 
            {
                LoadSimulationFromSessionIfNeeded();
                
                // Si ya tenemos un valor simulado, retornarlo
                if (_simulatedLicenciaId.HasValue)
                    return _simulatedLicenciaId;
                
                // Si estamos en proceso de login, no usar fallback hardcoded
                if (_isInLoginProcess)
                    return null; // Dejar que el servicio maneje sin filtro de licencia
                
                // Retornar el ID real del usuario
                return User.IdLicencia;
            }
        }

        public int? IdCampaña
        {
            get
            {
                LoadSimulationFromSessionIfNeeded();
                LoadCampaignFromSessionIfNeeded();

                // La simulación de un SuperAdmin tiene prioridad.
                if (_simulatedCampaniaId.HasValue)
                    return _simulatedCampaniaId;

                // La campaña seleccionada en la sesión es la fuente para los
                // usuarios normales; el claim queda como fallback de login.
                if (_campaniaActivaId.HasValue)
                    return _campaniaActivaId;

                return User.IdCampaña;
            }
        }
        public int IdUsuario => User.IdUsuario;
        public int? IdClienteAsesor => User.IdClienteAsesor;
        public string UserName => User.UserName;
        public bool IsAuthenticated => _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated ?? false;
        public bool IsSuperAdmin => User.IdRol == Roles.SuperAdmin;
        
        public bool IsSimulating
        {
            get
            {
                LoadSimulationFromSessionIfNeeded();
                return IsSuperAdmin && (_simulatedLicenciaId.HasValue || _simulatedCampaniaId.HasValue);
            }
        }

        public UserAuth User
        {
            get
            {
                if (_user != null) return _user;

                var httpContext = _httpContextAccessor.HttpContext;
                if (httpContext != null && httpContext.User.Identity != null && httpContext.User.Identity.IsAuthenticated)
                {
                    var claimUser = httpContext.User;
                    _user = new UserAuth
                    {
                        UserName = UtilidadService.GetClaimValue<string>(claimUser, ClaimTypes.Name),
                        // int? para no convertir la ausencia de claim en 0
                        // (el filtro de tenant debe quedar fail-closed).
                        IdLicencia = UtilidadService.GetClaimValue<int?>(claimUser, "Licencia"),
                        IdCampaña = UtilidadService.GetClaimValue<int?>(claimUser, "Campania"),
                        IdClienteAsesor = UtilidadService.GetClaimValue<int?>(claimUser, "ClienteAsesor"),
                        IdUsuario = UtilidadService.GetClaimValue<int>(claimUser, ClaimTypes.NameIdentifier),
                        // Roles? para que un rol ausente/inválido no se
                        // interprete como Administrador.
                        IdRol = UtilidadService.GetClaimValue<Roles?>(claimUser, ClaimTypes.Role),
                        Moneda = UtilidadService.GetClaimValue<Monedas>(claimUser, "Moneda"),
                        IdMonedaReferencia = UtilidadService.GetClaimValue<int?>(claimUser, "IdMonedaReferencia")
                    };
                }
                else
                {
                    // Cuando no hay usuario autenticado, retornar valores nulos
                    _user = new UserAuth
                    {
                        IdLicencia = null,
                        IdCampaña = null,
                        UserName = null,
                        IdUsuario = 0
                    };
                }

                return _user;
            }
        }

        public void SetSimulatedLicencia(int? licenciaId)
        {
            if (IsSuperAdmin)
            {
                _simulatedLicenciaId = licenciaId;
                _simulationLoaded = true;
            }
        }

        public void SetSimulatedCampania(int? campaniaId)
        {
            if (IsSuperAdmin)
            {
                _simulatedCampaniaId = campaniaId;
                _simulationLoaded = true;
            }
        }

        public void SetCampaniaActiva(int? campaniaId)
        {
            _campaniaActivaId = campaniaId;
            _campaignLoaded = true;

            var session = _httpContextAccessor.HttpContext?
                .Features.Get<Microsoft.AspNetCore.Http.Features.ISessionFeature>()?.Session;
            if (session == null)
                return;

            if (campaniaId.HasValue)
                session.SetString(CampaniaActivaSessionKey, _protector.Protect(campaniaId.Value.ToString()));
            else
                session.Remove(CampaniaActivaSessionKey);
        }

        private void LoadCampaignFromSessionIfNeeded()
        {
            if (_campaignLoaded)
                return;

            var session = _httpContextAccessor.HttpContext?
                .Features.Get<Microsoft.AspNetCore.Http.Features.ISessionFeature>()?.Session;
            if (session == null)
            {
                _campaignLoaded = true;
                return;
            }

            var encrypted = session.GetString(CampaniaActivaSessionKey);
            if (!string.IsNullOrWhiteSpace(encrypted))
            {
                try
                {
                    if (int.TryParse(_protector.Unprotect(encrypted), out var id))
                        _campaniaActivaId = id;
                }
                catch
                {
                    session.Remove(CampaniaActivaSessionKey);
                }
            }

            _campaignLoaded = true;
        }

        public void ClearSimulation()
        {
            _simulatedLicenciaId = null;
            _simulatedCampaniaId = null;
            _simulationLoaded = true;

            // La sesión es la fuente que sobrevive al logout: limpiarla acá evita
            // que un usuario normal herede la simulación de un SuperAdmin.
            var session = _httpContextAccessor.HttpContext?
                .Features.Get<Microsoft.AspNetCore.Http.Features.ISessionFeature>()?.Session;
            if (session != null)
            {
                session.Remove(SimLicenciaSessionKey);
                session.Remove(SimCampaniaSessionKey);
                session.Remove("SimulacionOriginalLicenciaId");
                session.Remove("SimulacionOriginalCampaniaId");
                session.Remove(SimOriginalGuardadaSessionKey);
            }
        }

        private void LoadSimulationFromSessionIfNeeded()
        {
            if (_simulationLoaded)
                return;

            var httpContext = _httpContextAccessor.HttpContext;
            var session = httpContext?.Features.Get<Microsoft.AspNetCore.Http.Features.ISessionFeature>()?.Session;
            if (session == null)
            {
                _simulationLoaded = true;
                return;
            }

            // Solo un SuperAdmin puede operar con una licencia simulada. Si la
            // sesión trae una simulación de un login anterior (mismo navegador),
            // un usuario normal debe ignorarla y limpiarla.
            if (!IsSuperAdmin)
            {
                session.Remove(SimLicenciaSessionKey);
                session.Remove(SimCampaniaSessionKey);
                session.Remove("SimulacionOriginalLicenciaId");
                session.Remove("SimulacionOriginalCampaniaId");
                session.Remove(SimOriginalGuardadaSessionKey);
                _simulationLoaded = true;
                return;
            }

            var encryptedLicencia = session.GetString(SimLicenciaSessionKey);
            if (!string.IsNullOrWhiteSpace(encryptedLicencia))
            {
                try
                {
                    var decrypted = _protector.Unprotect(encryptedLicencia);
                    if (int.TryParse(decrypted, out var licenciaId))
                        _simulatedLicenciaId = licenciaId;
                }
                catch
                {
                    // Si falla la desencriptación, ignorar el valor corrupto
                    session.Remove(SimLicenciaSessionKey);
                }
            }

            var encryptedCampania = session.GetString(SimCampaniaSessionKey);
            if (!string.IsNullOrWhiteSpace(encryptedCampania))
            {
                try
                {
                    var decrypted = _protector.Unprotect(encryptedCampania);
                    if (int.TryParse(decrypted, out var campaniaId))
                        _simulatedCampaniaId = campaniaId;
                }
                catch
                {
                    session.Remove(SimCampaniaSessionKey);
                }
            }

            // La sesión puede perderse (reinicio/expiración) antes que la cookie
            // de autenticación. Si la cookie tiene la marca de simulación, se
            // mantiene la simulación de forma explícita usando los claims
            // simulados, y DetenerSimulacion restaura los originales desde la
            // propia cookie.
            if (!_simulatedLicenciaId.HasValue
                && !_simulatedCampaniaId.HasValue
                && string.Equals(
                    httpContext?.User?.FindFirst(SimulacionActivaClaimType)?.Value,
                    "1",
                    StringComparison.Ordinal))
            {
                _simulatedLicenciaId = User.IdLicencia;
                _simulatedCampaniaId = User.IdCampaña;
            }

            _simulationLoaded = true;
        }
    }
}
