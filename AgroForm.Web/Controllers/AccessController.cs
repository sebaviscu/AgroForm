using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using AgroForm.Model.Configuracion;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    public class AccessController : Controller
    {
        private readonly ILogger<AccessController> _logger;
        private readonly IUsuarioService _userService;
        private readonly ICampaniaService _campaniaService;
        private readonly ILicenciaService _licenciaService;
        private readonly IUserContext _userContext;
        private readonly IWebHostEnvironment _env;
        private readonly IMemoryCache _cache;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly ISuscripcionVigenciaService? _suscripcionVigenciaService;

        // Lockout por cuenta: 3 intentos fallidos bloquean 15 minutos. Vive en
        // IMemoryCache (no en la sesión) para que borrar la cookie o cambiar de
        // navegador no reinicie el contador. Además se limita la cantidad de
        // POST de login por cuenta para complementar el rate limit por IP.
        private const int MaxIntentosFallidos = 3;
        private const int MaxSolicitudesDeCuentaPorMinuto = 10;
        private static readonly TimeSpan DuracionBloqueo = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan DuracionVentanaSolicitudes = TimeSpan.FromMinutes(1);

        public AccessController(
            ILogger<AccessController> logger,
            IUsuarioService userService,
            ICampaniaService campaniaService,
            ILicenciaService licenciaService,
            IUserContext userContext,
            IWebHostEnvironment env,
            IMemoryCache cache,
            ITenantScopeAccessor tenantAccessor,
            ISuscripcionVigenciaService? suscripcionVigenciaService = null)
        {
            _logger = logger;
            _userService = userService;
            _campaniaService = campaniaService;
            _licenciaService = licenciaService;
            _userContext = userContext;
            _env = env;
            _cache = cache;
            _tenantAccessor = tenantAccessor;
            _suscripcionVigenciaService = suscripcionVigenciaService;
        }

        protected async Task<UserAuth> ValidarAutorizacion(Roles[]? rolesPermitidos = null)
        {
            if (!HttpContext.User.Identity.IsAuthenticated)
                throw new UnauthorizedAccessException("El usuario no esta autenticado");

            var claimUser = HttpContext.User;

            var userName = UtilidadService.GetClaimValue<string>(claimUser, ClaimTypes.Name) ?? string.Empty;

            // Un rol ausente o inválido no puede interpretarse como
            // Roles.Administrador (valor 0 del enum): se rechaza la sesión.
            var rol = UtilidadService.GetRol(claimUser);
            if (!rol.HasValue)
            {
                _logger.LogError("Sesión sin rol válido para el usuario {UserName}", userName);
                throw new UnauthorizedAccessException("La sesión no tiene un rol válido. Vuelva a iniciar sesión.");
            }

            var userAuth = new UserAuth
            {
                UserName = userName,
                IdLicencia = UtilidadService.GetClaimValue<int?>(claimUser, "Licencia"),
                IdCampaña = UtilidadService.GetClaimValue<int?>(claimUser, "Campania"),
                IdClienteAsesor = UtilidadService.GetClaimValue<int?>(claimUser, "ClienteAsesor"),
                IdUsuario = UtilidadService.GetClaimValue<int>(claimUser, ClaimTypes.NameIdentifier),
                IdRol = rol,
                Moneda = UtilidadService.GetClaimValue<Monedas>(claimUser, "Moneda")
            };

            // Validar licencia (excepto para SuperAdmin)
            if (userAuth.IdRol != Roles.SuperAdmin)
            {
                if (!userAuth.IdLicencia.HasValue)
                {
                    _logger.LogError("Usuario {UserName} sin licencia asignada", userName);
                    throw new UnauthorizedAccessException("Usuario sin licencia asignada. Contacte al administrador.");
                }

                var licenciaResult = await _licenciaService.GetByIdAsync(userAuth.IdLicencia.Value);

                if (!licenciaResult.Success || licenciaResult.Data == null || !licenciaResult.Data.Activo)
                {
                    _logger.LogError("Licencia {IdLicencia} del usuario {UserName} esta deshabilitada o no existe", userAuth.IdLicencia, userName);
                    throw new UnauthorizedAccessException("Su licencia está deshabilitada. Contacte al administrador.");
                }

                // Validar que la licencia de prueba no haya expirado
                if (licenciaResult.Data.EsPrueba && licenciaResult.Data.FechaFinPrueba.HasValue)
                {
                    if (licenciaResult.Data.FechaFinPrueba.Value.Date <= TimeHelper.GetArgentinaTime().Date)
                    {
                        _logger.LogError("Licencia de prueba {IdLicencia} del usuario {UserName} ha expirado el {FechaExpiracion:yyyy-MM-dd}", userAuth.IdLicencia, userName, licenciaResult.Data.FechaFinPrueba.Value);
                        throw new UnauthorizedAccessException("Su licencia de prueba ha expirado. Contacte al administrador.");
                    }
                }
            }

            if (rolesPermitidos != null)
            {
                // SuperAdmin siempre tiene acceso (incluso cuando "simula" una licencia)
                userAuth.Result = userAuth.IdRol == Roles.SuperAdmin || rolesPermitidos.Contains(rol.Value);

                if (!userAuth.Result)
                {
                    var controller = ControllerContext.ActionDescriptor.ControllerName;
                    var action = ControllerContext.ActionDescriptor.ActionName;
                    var fullUrl = HttpContext.Request.Path + HttpContext.Request.QueryString;

                    _logger.LogError("Acceso denegado: Usuario {UserName} intento acceder a {Controller}/{Action} ({Url})", userName, controller, action, fullUrl);

                    throw new AccessViolationException($" * * * * {userName} USUARIO CON PERMISOS INSUFICIENTES * * * * ");
                }
            }

            return userAuth;
        }

        protected IActionResult HandleException(
            Exception? ex,
            string errorMessage,
            string endpint = "",
            object model = null,
            params (string Key, object Value)[] additionalData)
        {
            if (ex is UnauthorizedAccessException)
            {
                return RedirectToAction("Login", "Access");
            }

            var gResponse = new GenericResponse<object>
            {
                Success = false,
                // El detalle técnico queda en el log; al cliente solo el mensaje
                // funcional.
                Message = errorMessage
            };

            var logParams = new Dictionary<string, object>
            {
                { "ErrorMessage", errorMessage },
                { "ExceptionMessage", ex?.Message ?? "null" },
                { "ExceptionType", ex?.GetType().FullName ?? "null" },
                { "StackTrace", ex?.StackTrace ?? "null" },
                { "Source", ex?.Source ?? "null" },
                { "HResult", ex?.HResult.ToString() ?? "null" },
                { "TargetSite", ex?.TargetSite?.ToString() ?? "null" },
                { "RequestPath", HttpContext?.Request?.Path.ToString() ?? "null" }
            };

            var controllerName = GetType().Name;
            var logTemplate = $" - - - - - - ❌ - - - - - - Usuario: {HttpContext.User?.Identity?.Name}. [Controller: {controllerName}]  Endpint: {endpint}";

            _logger.LogError(ex, logTemplate, logParams);

            return StatusCode(StatusCodes.Status500InternalServerError, gResponse);
        }

        [HttpGet]
        public async Task<IActionResult> Login()
        {
            try
            {
                ClaimsPrincipal claimuser = HttpContext.User;
                if (claimuser.Identity.IsAuthenticated)
                {
                    var userAuth = await ValidarAutorizacion();
                    
                    if (userAuth.IdRol == Roles.SuperAdmin)
                    {
                        return RedirectToAction("Index", "Administrador");
                    }

                    return RedirectToAction("Index", "Home");
                }

                if (HttpContext?.Request?.Query["activada"].ToString() == "1")
                    ViewBag.Success = "¡Cuenta activada! Ya podés iniciar sesión.";
                else if (HttpContext?.Request?.Query["reenviado"].ToString() == "1")
                    ViewBag.Success = "Si el correo está registrado y pendiente de activación, te enviamos un nuevo enlace.";

                return View();

            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al mostrar el formulario de login");
                ViewBag.Error = "Ocurrió un error al cargar el inicio de sesión.";
                return View();
            }
        }

        [HttpPost]
        [EnableRateLimiting("login")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string email, string password, bool rememberMe)
        {
            var normalizedEmail = (email ?? "").Trim().ToLowerInvariant();
            var lockoutKey = $"LoginLockout_{normalizedEmail}";
            var attemptKey = $"LoginAttempts_{normalizedEmail}";

            // Rate limit por cuenta (complementa el "login" por IP del
            // Program.cs). El contador también vive en IMemoryCache.
            if (!PermitirSolicitudDeCuenta(normalizedEmail))
            {
                _logger.LogWarning("Rate limit por cuenta alcanzado para {Email}", normalizedEmail);
                ViewBag.Error = "Demasiadas solicitudes de inicio de sesión. Espere un minuto e intente nuevamente.";
                return View();
            }

            // Verificar bloqueo por intentos fallidos
            if (EstaBloqueado(lockoutKey, attemptKey, out var minutosRestantes))
            {
                ViewBag.Error = $"Demasiados intentos fallidos. Espere {Math.Max(1, minutosRestantes)} minuto(s) e intente nuevamente.";
                return View();
            }

            var user = await _userService.GetUserByEmailAsync(normalizedEmail);

            // Verificar siempre la contraseña (incluso inactivo o usuario inexistente):
            // el servicio ejecuta PBKDF2 dummy si la cuenta no existe para no
            // filtrar existencia o estado por tiempos de respuesta.
            var passwordValida = await _userService.ValidateUserAsync(normalizedEmail, password);

            if (user == null)
            {
                RegistrarIntentoFallido(attemptKey, lockoutKey, normalizedEmail);
                ViewBag.Error = "Email o contraseña incorrectos.";
                return View();
            }

            // La contraseña se valida antes de revelar el estado de la cuenta o
            // de la licencia. Un usuario inactivo tampoco puede iniciar sesión.
            if (!user.Activo || !passwordValida)
            {
                RegistrarIntentoFallido(attemptKey, lockoutKey, normalizedEmail);
                ViewBag.Error = "Email o contraseña incorrectos.";
                return View();
            }

            // Un rol fuera del enum no es una sesión válida: no se emite cookie.
            if (!PermisosRol.EsRolDefinido(user.Rol))
            {
                RegistrarIntentoFallido(attemptKey, lockoutKey, normalizedEmail);
                ViewBag.Error = "Email o contraseña incorrectos.";
                return View();
            }

            // Cuenta creada por registro público sin confirmar el email: no se
            // crea cookie hasta que consuma el enlace. SuperAdmin no pasa por
            // el flujo de activación.
            if (user.Rol != Roles.SuperAdmin && !user.EmailConfirmed)
            {
                ViewBag.Error = "Tu cuenta aún no está activada. Revisá tu correo o pedí un nuevo enlace de activación.";
                ViewBag.MostrarReenviar = true;
                ViewBag.EmailNoConfirmado = normalizedEmail;
                return View();
            }

            // Un usuario normal sin licencia no puede iniciar sesión.
            if (user.Rol != Roles.SuperAdmin && !user.IdLicencia.HasValue)
            {
                RegistrarIntentoFallido(attemptKey, lockoutKey, normalizedEmail);
                ViewBag.Error = "Usuario sin licencia asignada. Contacte al administrador.";
                return View();
            }

            // Scope explícito de la licencia candidata, abierto sólo después de
            // validar credenciales/estado/email y acotado a la validación de
            // licencia y a la búsqueda de campaña. La RLS sobre Licencias exige
            // este contexto (o un scope de sistema) para leer la fila propia.
            OperationResult<Campania> campaniaResult;
            using (var licenciaScope = user.IdLicencia.HasValue
                ? _tenantAccessor.BeginScope(new TenantScope(
                    user.IdLicencia.Value,
                    null,
                    user.Id,
                    user.Nombre ?? string.Empty,
                    esSuperAdmin: user.Rol == Roles.SuperAdmin))
                : null)
            {
                // Validar que la licencia esté activa (excepto para SuperAdmin)
                if (user.Rol != Roles.SuperAdmin)
                {
                    if (_suscripcionVigenciaService != null)
                        await _suscripcionVigenciaService.EvaluarLicenciaAsync(user.IdLicencia!.Value);

                    var licenciaResult = await _licenciaService.ObtenerParaLoginAsync(user.IdLicencia!.Value);
                    if (!licenciaResult.Success || licenciaResult.Data == null || !licenciaResult.Data.Activo)
                    {
                        RegistrarIntentoFallido(attemptKey, lockoutKey, normalizedEmail);
                        ViewBag.Error = "Su licencia está deshabilitada. Contacte al administrador.";
                        return View();
                    }

                    // Validar que la licencia de prueba no haya expirado
                    if (licenciaResult.Data.EsPrueba && licenciaResult.Data.FechaFinPrueba.HasValue)
                    {
                        if (licenciaResult.Data.FechaFinPrueba.Value.Date <= TimeHelper.GetArgentinaTime().Date)
                        {
                            RegistrarIntentoFallido(attemptKey, lockoutKey, normalizedEmail);
                            ViewBag.Error = "Su licencia de prueba ha expirado. Contacte al administrador.";
                            return View();
                        }
                    }
                }

                // Buscar campaña actual
                _userContext.SetCampaniaActiva(null);
                campaniaResult = await _campaniaService.GetCurrentByLicencia(user.IdLicencia);
            }
            var idCampania = campaniaResult.Data?.Id.ToString() ?? string.Empty;

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user!.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Nombre),
                new Claim("Licencia", user.IdLicencia.ToString()),
                new Claim("Campania", idCampania),
                new Claim("Moneda", user.IdMonedaReferencia.HasValue ? ((int)Monedas.DolarOficial).ToString() : ((int)Monedas.Peso).ToString()),
                new Claim("IdMonedaReferencia", user.IdMonedaReferencia?.ToString() ?? ""),
                new Claim(ClaimTypes.Role, ((int)user.Rol).ToString())
            };

            // El alcance por ClienteAsesor sale del servidor y solo se emite para
            // usuarios de licencia Productor/Lectura con cliente asignado.
            if (user.Rol != Roles.SuperAdmin
                && PermisosRol.EsSoloLectura(user.Rol)
                && user.IdClienteAsesor.HasValue)
            {
                claims.Add(new Claim("ClienteAsesor", user.IdClienteAsesor.Value.ToString()));
            }

            await CreateAuthenticationCookie(claims, rememberMe);

            // Identidad para la carga offline: permite conservar la cola del
            // mismo usuario y limpiar/negar los datos si otro usuario inicia
            // sesión en este dispositivo (incluido el caso sin logout previo).
            OfflineIdentityCookie.Escribir(
                HttpContext,
                user.IdLicencia,
                user.Id,
                campaniaResult.Data?.Id);

            // Limpiar bloqueo por intentos fallidos tras login exitoso
            LimpiarIntentosFallidos(attemptKey, lockoutKey);

            // Un login nuevo invalida la foto cacheada de la sesión anterior
            // (por si cambió el rol o la licencia del usuario).
            _cache.Remove(UtilidadService.SessionCacheKeyPrefix + user.Id);

            // No se envía Clear-Site-Data en un login exitoso: la cola offline
            // del mismo usuario debe sobrevivir a un re-login. La identidad se
            // publica en cookie y el frontend limpia los datos cuando cambia
            // (idLicencia/idUsuario/idCampania); Logout sí limpia storage.

            if (user.Rol == Roles.SuperAdmin)
            {
                var simulacionActiva = HttpContext.Session.GetString("SimulacionLicenciaId");
                if (!string.IsNullOrEmpty(simulacionActiva))
                {
                    return RedirectToAction("Index", "Home");
                }
                
                return RedirectToAction("Index", "Administrador");
            }

            return RedirectToAction("Index", "Home");
        }
        
        private void RegistrarIntentoFallido(string attemptKey, string lockoutKey, string email)
        {
            var intentos = _cache.TryGetValue(attemptKey, out int previos) ? previos + 1 : 1;
            _cache.Set(attemptKey, intentos, DuracionBloqueo);

            if (intentos >= MaxIntentosFallidos)
            {
                _cache.Set(lockoutKey, DateTimeOffset.UtcNow.Add(DuracionBloqueo), DuracionBloqueo);
                _logger.LogWarning("Cuenta bloqueada por 15 min para {Email} tras {Attempts} intentos fallidos", email, intentos);
            }
        }

        private void LimpiarIntentosFallidos(string attemptKey, string lockoutKey)
        {
            _cache.Remove(attemptKey);
            _cache.Remove(lockoutKey);
        }

        private bool EstaBloqueado(string lockoutKey, string attemptKey, out int minutosRestantes)
        {
            minutosRestantes = 0;

            if (!_cache.TryGetValue(lockoutKey, out DateTimeOffset lockoutEnd))
                return false;

            var restante = lockoutEnd - DateTimeOffset.UtcNow;
            if (restante <= TimeSpan.Zero)
            {
                // El bloqueo venció: limpiar también el contador para que un
                // único fallo nuevo no vuelva a bloquear la cuenta de inmediato.
                _cache.Remove(lockoutKey);
                _cache.Remove(attemptKey);
                return false;
            }

            minutosRestantes = Math.Max(1, (int)Math.Ceiling(restante.TotalMinutes));
            return true;
        }

        /// <summary>
        /// Ventana fija de un minuto por cuenta. No reinicia el vencimiento con
        /// cada intento: si no, un atacante que espacia los requests nunca
        /// saldría de la ventana.
        /// </summary>
        private bool PermitirSolicitudDeCuenta(string normalizedEmail)
        {
            if (string.IsNullOrEmpty(normalizedEmail))
                return true;

            var key = $"LoginWindow_{normalizedEmail}";
            var ahora = DateTimeOffset.UtcNow;

            if (_cache.TryGetValue(key, out VentanaSolicitudes? ventana)
                && ventana != null
                && ahora < ventana.Inicio.Add(DuracionVentanaSolicitudes))
            {
                if (ventana.Total >= MaxSolicitudesDeCuentaPorMinuto)
                    return false;

                _cache.Set(
                    key,
                    ventana with { Total = ventana.Total + 1 },
                    ventana.Inicio.Add(DuracionVentanaSolicitudes));
                return true;
            }

            _cache.Set(key, new VentanaSolicitudes(1, ahora), ahora.Add(DuracionVentanaSolicitudes));
            return true;
        }

        private sealed record VentanaSolicitudes(int Total, DateTimeOffset Inicio);

        private async Task CreateAuthenticationCookie(List<Claim> claims, bool rememberMe)
        {
            var claimsIdentity = new ClaimsIdentity(claims, "AgroFormAuth");
        
            await HttpContext.SignInAsync(
                "AgroFormAuth",
                new ClaimsPrincipal(claimsIdentity),
                new AuthenticationProperties
                {
                    IsPersistent = rememberMe,
                    ExpiresUtc = rememberMe
                        ? DateTimeOffset.UtcNow.AddDays(30)
                        : DateTimeOffset.UtcNow.AddHours(1)
                }
            );
        }

        [HttpPost]
        [Authorize]
        [AgroForm.Web.Filters.PermiteLecturaAcotada]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            // La simulación y la campaña activa viven en sesión: limpiarlas
            // evita que un login posterior herede el contexto anterior.
            _userContext.ClearSimulation();
            _userContext.SetCampaniaActiva(null);
            await HttpContext.SignOutAsync("AgroFormAuth");

            // Limpia Cache Storage, IndexedDB y localStorage del navegador para
            // que la cola/datos offline de la licencia no queden en el equipo.
            OfflineIdentityCookie.Eliminar(HttpContext);
            Response.Headers["Clear-Site-Data"] = "\"cache\", \"storage\"";

            return RedirectToAction("Login", "Access");
        }

        public IActionResult AccessDenied()
        {
            return View();
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GetUserProfile(int id)
        {
            try
            {
                var userAuth = await ValidarAutorizacion();

                if (id != userAuth.IdUsuario)
                {
                    _logger.LogError("Usuario {UserId} intentó acceder al perfil de otro usuario {TargetId}", userAuth.IdUsuario, id);
                    return Json(new { success = false, message = "No tienes permiso para ver este perfil." });
                }
                
                var result = await _userService.GetByIdAsync(id);
                
                if (result.Success)
                {
                    var usuario = result.Data;
                    var userProfile = new UserProfileVM
                    {
                        Id = usuario.Id,
                        Nombre = usuario.Nombre,
                        Email = usuario.Email,
                        PhoneNumber = usuario.PhoneNumber
                    };
                    
                    return Json(new { success = true, data = userProfile });
                }
                else
                {
                    return Json(new { success = false, message = result.ErrorMessage });
                }
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return HandleException(ex, "Error al obtener el perfil del usuario");
            }
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateUserProfile([FromBody] UserProfileVM perfilData)
        {
            try
            {
                var userAuth = await ValidarAutorizacion();
                
                // El id sale siempre de la sesión/claims, nunca del payload.
                var result = await _userService.UpdateUserProfileAsync(
                    userAuth.IdUsuario,
                    perfilData.Nombre ?? string.Empty,
                    perfilData.Email ?? string.Empty,
                    perfilData.PhoneNumber ?? string.Empty);
                
                if (result.Success)
                {
                    return Json(new { success = true, message = "Perfil actualizado correctamente" });
                }
                else
                {
                    return Json(new { success = false, message = result.ErrorMessage });
                }
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return HandleException(ex, "Error al actualizar el perfil del usuario");
            }
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GetTrialLicenseInfo()
        {
            try
            {
                var userAuth = await ValidarAutorizacion();

                // SuperAdmin no tiene licencia de prueba
                if (userAuth.IdRol == Roles.SuperAdmin)
                {
                    return Json(new { success = true, esPrueba = false });
                }

                if (!userAuth.IdLicencia.HasValue)
                {
                    return Json(new { success = true, esPrueba = false });
                }

                var licenciaResult = await _licenciaService.GetByIdAsync(userAuth.IdLicencia.Value);
                if (!licenciaResult.Success || licenciaResult.Data == null)
                {
                    return Json(new { success = true, esPrueba = false });
                }

                var licencia = licenciaResult.Data;
                var today = TimeHelper.GetArgentinaTime().Date;
                var result = new
                {
                    success = true,
                    esPrueba = licencia.EsPrueba,
                    fechaFinPrueba = licencia.FechaFinPrueba?.ToString("yyyy-MM-dd"),
                    expirada = licencia.EsPrueba && licencia.FechaFinPrueba.HasValue
                        ? licencia.FechaFinPrueba.Value.Date <= today
                        : false,
                    diasRestantes = licencia.EsPrueba && licencia.FechaFinPrueba.HasValue
                        ? (int)(licencia.FechaFinPrueba.Value.Date - today).TotalDays
                        : 0
                };

                return Json(result);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return HandleException(ex, "Error al obtener información de licencia de prueba");
            }
        }
    }
}
