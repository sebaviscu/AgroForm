using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public abstract class BaseController<TEntity, TDto, TService> : Controller
    where TEntity : EntityBase
    where TService : IServiceBase<TEntity>
    {
        protected readonly ILogger _logger;
        protected readonly TService _service;
        protected readonly GenericResponse<TDto> gResponse = new GenericResponse<TDto>();
        protected string CurrentUser => HttpContext?.User?.Identity?.Name ?? "Anonimo";

        public BaseController(ILogger logger, TService service)
        {
            _logger = logger;
            _service = service;
        }

        protected TDest Map<TSource, TDest>(TSource source)
        {
            return source.Adapt<TDest>();
        }

        /// <summary>
        /// Mapea el DTO de entrada a la entidad descartando los valores que
        /// controla el servidor: identidad en altas, licencia y auditoría. El
        /// write guard y <c>AppDbContext.AplicarAuditoria</c> los completan.
        /// </summary>
        protected TEntity MapEntradaSegura(TDto dto, bool esAlta)
        {
            var entity = Map<TDto, TEntity>(dto);

            if (esAlta)
                entity.Id = 0;

            // Un payload no puede fijar la auditoría.
            entity.RegistrationDate = null;
            entity.RegistrationUser = null;
            entity.ModificationDate = null;
            entity.ModificationUser = null;

            // La licencia y la auditoría de entidades anidadas (por ejemplo
            // Lotes dentro de CampoVM/CampaniaVM) tampoco pueden venir del payload.
            NestedEntitySanitizer.Sanitize(entity);

            // La licencia sale de IUserContext/claims, nunca del DTO.
            switch (entity)
            {
                case ITenantEntity tenant:
                    tenant.IdLicencia = null;
                    break;
                case IOptionalTenantEntity optional:
                    optional.IdLicencia = null;
                    break;
            }

            return entity;
        }

        [HttpGet]
        public virtual async Task<IActionResult> GetAllDataTable()
        {
            ValidarAutorizacion(PermisosRol.Lectura);

            var result = await _service.GetAllAsync();
            if (!result.Success)
                return BadRequest(result.ErrorMessage);

            var dataVM = Map<List<TEntity>, List<TDto>>(result.Data);

            return Json(new
            {
                success = true,
                data = dataVM
            });
        }

        [HttpGet]
        public virtual async Task<IActionResult> GetAll()
        {
            ValidarAutorizacion(PermisosRol.Lectura);

            var result = await _service.GetAllAsync();
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.ListObject = Map<List<TEntity>, List<TDto>>(result.Data);
            gResponse.Message = "Datos obtenidos correctamente";
            return Ok(gResponse);
        }

        [HttpGet]
        public virtual async Task<IActionResult> GetAllWithDetailsAsync()
        {
            ValidarAutorizacion(PermisosRol.Lectura);

            var result = await _service.GetAllWithDetailsAsync();
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.ListObject = Map<List<TEntity>, List<TDto>>(result.Data);
            gResponse.Message = "Datos obtenidos correctamente";
            return Ok(gResponse);
        }


        [HttpGet("{id}")]
        public virtual async Task<IActionResult> GetById(int id)
        {
            ValidarAutorizacion(PermisosRol.Lectura);
            
            var result = await _service.GetByIdAsync(id);
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return NotFound(gResponse);
            }

            gResponse.Success = true;
            gResponse.Object = Map<TEntity, TDto>(result.Data);
            gResponse.Message = "Registro encontrado";
            return Ok(gResponse);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Create([FromBody] TDto dto)
        {
            // Las escrituras genéricas son administrativas. Las acciones
            // específicas que necesiten otro rol deben sobrescribir y validar
            // antes de llamar a base. Así un controller nuevo falla cerrado.
            ValidarAutorizacion(PermisosRol.Administracion);

            var entity = MapEntradaSegura(dto, esAlta: true);
            var result = await _service.CreateAsync(entity);

            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.Object = Map<TEntity, TDto>(result.Data);
            gResponse.Message = "Registro creado correctamente";
            return Ok(gResponse);
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Update([FromBody] TDto dto)
        {
            ValidarAutorizacion(PermisosRol.Administracion);

            var entity = MapEntradaSegura(dto, esAlta: false);
            var result = await _service.UpdateAsync(entity);

            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.Object = Map<TEntity, TDto>(result.Data);
            gResponse.Message = "Registro actualizado correctamente";
            return Ok(gResponse);
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public virtual async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(PermisosRol.Administracion);

            var result = await _service.DeleteAsync(id);

            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.Message = "Registro eliminado correctamente";
            return Ok(gResponse);
        }



        public override void OnActionExecuting(ActionExecutingContext context)
        {
            if (!HttpContext.User.Identity?.IsAuthenticated ?? false)
            {
                var isAjax = HttpContext.Request.Headers["X-Requested-With"] == "XMLHttpRequest"
                    || HttpContext.Request.Headers["Accept"].ToString().Contains("application/json");

                if (isAjax)
                {
                    context.Result = new UnauthorizedResult();
                }
                else
                {
                    context.Result = new RedirectToActionResult("Login", "Access", null);
                }
                return;
            }

            base.OnActionExecuting(context);
        }

        protected UserAuth ValidarAutorizacion(Roles[]? rolesPermitidos = null)
        {
            if (!HttpContext.User.Identity.IsAuthenticated)
                throw new UnauthorizedAccessException("El usuario no esta autenticado");

            // Sin lista explícita el endpoint es de lectura: cualquier rol
            // definido alcanza, pero un claim ausente o inválido falla cerrado.
            rolesPermitidos ??= PermisosRol.Lectura;

            var claimUser = HttpContext.User;

            var userName = UtilidadService.GetClaimValue<string>(claimUser, ClaimTypes.Name) ?? string.Empty;

            // Un claim de rol ausente o inválido no puede interpretarse como
            // Administrador (Roles.Administrador == 0 es el default del enum).
            // GetClaimValue<Roles?> devuelve null en ese caso.
            var rol = UtilidadService.GetClaimValue<Roles?>(claimUser, ClaimTypes.Role);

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

            if (rolesPermitidos != null)
            {
                // SuperAdmin siempre tiene acceso (incluso cuando "simula" una licencia).
                // Sin rol válido la autorización falla cerrada.
                userAuth.Result = rol == Roles.SuperAdmin
                    || (rol.HasValue && rolesPermitidos.Contains(rol.Value));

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

            if (ex is AccessViolationException)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new GenericResponse<object>
                {
                    Success = false,
                    Message = errorMessage
                });
            }

            var gResponse = new GenericResponse<object>
            {
                Success = false,
                // El detalle técnico queda en el log; al cliente solo el mensaje
                // funcional (no exponer SQL, rutas ni stack traces).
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

            if (model != null)
            {
                try
                {
                    logParams["ModelRequest"] = SerializarModeloRedactado(model);
                }
                catch (Exception e)
                {
                    logParams["ModelRequest"] = $"Error al serializar model: {e.Message}";
                }
            }

            if (additionalData != null)
            {
                foreach (var data in additionalData)
                {
                    logParams[data.Key] = JsonConvert.SerializeObject(data.Value);
                }
            }

            var controllerName = GetType().Name;
            var logTemplate = $" - - - - - - ❌ - - - - - - Usuario: {CurrentUser}. [Controller: {controllerName}]  Endpint: {endpint}";

            foreach (var key in logParams.Keys.Where(k => k != "ErrorMessage"))
            {
                logTemplate += $", {key}: {{{key}}}";
            }

            logTemplate += " - - - - - - ❌ - - - - - - ";

            // Pasar los valores en el mismo orden que los placeholders permite
            // que el logger estándar (tests, otros hosts) formatee el mensaje;
            // con Serilog siguen saliendo como propiedades estructuradas.
            var valoresLog = logParams
                .Where(kv => kv.Key != "ErrorMessage")
                .Select(kv => kv.Value)
                .ToArray();

            _logger.LogError(ex, logTemplate, valoresLog);

            return StatusCode(StatusCodes.Status500InternalServerError, gResponse);
        }

        /// <summary>
        /// Serializa el modelo para el log redactando credenciales y secretos.
        /// El detalle técnico del error sigue disponible en el log, pero un
        /// body con contraseñas nunca se escribe en claro.
        /// </summary>
        private static string SerializarModeloRedactado(object model)
        {
            var token = JToken.FromObject(model);
            RedactarPropiedadesSensibles(token);
            return token.ToString(Formatting.None);
        }

        private static void RedactarPropiedadesSensibles(JToken token)
        {
            switch (token)
            {
                case JObject objeto:
                    foreach (var propiedad in objeto.Properties())
                    {
                        if (EsPropiedadSensible(propiedad.Name))
                        {
                            if (propiedad.Value.Type != JTokenType.Null)
                                propiedad.Value = "***REDACTED***";
                        }
                        else
                        {
                            RedactarPropiedadesSensibles(propiedad.Value);
                        }
                    }
                    break;

                case JArray arreglo:
                    foreach (var item in arreglo)
                        RedactarPropiedadesSensibles(item);
                    break;
            }
        }

        private static bool EsPropiedadSensible(string nombre)
        {
            var normalizado = nombre.Replace("_", string.Empty).Replace("-", string.Empty);

            return normalizado.Contains("password", StringComparison.OrdinalIgnoreCase)
                || normalizado.Contains("contrasena", StringComparison.OrdinalIgnoreCase)
                || normalizado.Contains("contraseña", StringComparison.OrdinalIgnoreCase)
                || normalizado.Contains("secret", StringComparison.OrdinalIgnoreCase)
                || normalizado.Contains("apikey", StringComparison.OrdinalIgnoreCase)
                || normalizado.Contains("token", StringComparison.OrdinalIgnoreCase)
                || normalizado.Contains("connectionstring", StringComparison.OrdinalIgnoreCase);
        }

        // No es una acción HTTP: con la ruta [controller]/[action] cualquier
        // autenticado podía invocarla y reemitir la cookie con otro claim.
        // Solo la usan los controllers derivados con claims de configuración.
        [NonAction]
        protected Task UpdateClaimAsync(string claimType, string? newValue = null)
            => UpdateClaimsAsync((claimType, newValue));

        [NonAction]
        protected async Task UpdateClaimsAsync(params (string ClaimType, string? NewValue)[] updates)
        {
            var user = HttpContext.User;

            if (!user.Identity.IsAuthenticated)
                throw new UnauthorizedAccessException("El usuario no está autenticado.");

            var claims = user.Claims.ToList();
            foreach (var (claimType, newValue) in updates)
            {
                claims.RemoveAll(c => c.Type == claimType);
                if (newValue != null)
                    claims.Add(new Claim(claimType, newValue));
            }

            var claimsIdentity = new ClaimsIdentity(claims, "AgroFormAuth");
            var claimsPrincipal = new ClaimsPrincipal(claimsIdentity);

            // Actualiza la cookie una sola vez para todos los claims modificados
            var properties = new AuthenticationProperties
            {
                AllowRefresh = true,
                IsPersistent = (HttpContext.Request.Cookies["AgroFormAuth"] != null)
            };
            await HttpContext.SignInAsync("AgroFormAuth", claimsPrincipal, properties);

            // Actualiza el HttpContext.User
            HttpContext.User = claimsPrincipal;
        }
    }
}
