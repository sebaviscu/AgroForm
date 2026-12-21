using AgroForm.Business.Contracts;
using AgroForm.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;

namespace AgroForm.Web.Controllers
{
    /// <summary>
    /// Flujo público de registro y activación de cuenta. Todas las escrituras
    /// tienen antiforgery global y rate limit por IP.
    /// </summary>
    public class RegistroController : Controller
    {
        private const string MensajeReenvioGenerico =
            "Si el correo está registrado y pendiente de activación, te enviamos un nuevo enlace.";
        private const string MensajeRegistroEnviado =
            "Te enviamos un correo para activar tu cuenta. Revisá tu bandeja de entrada y seguí el enlace.";

        private readonly IRegistroService _registroService;
        private readonly IMemoryCache _cache;
        private readonly ILogger<RegistroController> _logger;

        public RegistroController(
            IRegistroService registroService,
            IMemoryCache cache,
            ILogger<RegistroController> logger)
        {
            _registroService = registroService;
            _cache = cache;
            _logger = logger;
        }

        [HttpGet]
        [Route("Access/Registro")]
        public IActionResult Registro()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            return View(new RegistroVM());
        }

        [HttpPost]
        [Route("Access/Registro")]
        [EnableRateLimiting("registro")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Registro(RegistroVM model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                var result = await _registroService.RegistrarAsync(new RegistroUsuarioRequest
                {
                    Nombre = model.Nombre,
                    Email = model.Email,
                    Password = model.Password,
                    RazonSocial = model.RazonSocial,
                    Telefono = model.Telefono,
                    AceptaTerminos = model.AceptaTerminos
                });

                // Anti-enumeración: email ya registrado responde igual que un alta nueva.
                if (!result.Success && result.ErrorCode == "EMAIL_ALREADY_EXISTS")
                {
                    ViewBag.Email = model.Email.Trim();
                    ViewBag.Mensaje = MensajeRegistroEnviado;
                    return View("RegistroEnviado");
                }

                if (!result.Success)
                {
                    if (result.ErrorCode == "VALIDATION_ERROR")
                        ModelState.AddModelError(string.Empty, result.ErrorMessage);
                    else
                        ViewBag.Error = result.ErrorMessage;

                    return View(model);
                }

                ViewBag.Email = model.Email.Trim();
                ViewBag.Mensaje = MensajeRegistroEnviado;
                return View("RegistroEnviado");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado al procesar el registro público");
                ViewBag.Error = "No se pudo completar el registro. Intentá nuevamente más tarde.";
                return View(model);
            }
        }

        [HttpGet]
        [Route("Access/Activar")]
        [EnableRateLimiting("activacion")]
        public IActionResult Activar(string? token)
        {
            ViewBag.Token = token ?? string.Empty;
            if (string.IsNullOrWhiteSpace(token))
                ViewBag.Error = "El enlace de activación no es válido o expiró.";

            return View();
        }

        [HttpPost]
        [Route("Access/Activar")]
        [EnableRateLimiting("activacion")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmarActivacion(string? token)
        {
            try
            {
                var result = await _registroService.ActivarCuentaAsync(token);
                if (result.Success)
                    return RedirectToAction("Login", "Access", new { activada = "1" });

                ViewBag.Token = token ?? string.Empty;
                ViewBag.Error = result.ErrorMessage;
                return View("Activar");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado al activar una cuenta");
                ViewBag.Token = token ?? string.Empty;
                ViewBag.Error = "No se pudo activar la cuenta. Intentá nuevamente más tarde.";
                return View("Activar");
            }
        }

        [HttpGet]
        [Route("Access/ReenviarActivacion")]
        public IActionResult ReenviarActivacion()
        {
            return View();
        }

        [HttpPost]
        [Route("Access/ReenviarActivacion")]
        [EnableRateLimiting("reenvio")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReenviarActivacion(string? email)
        {
            var normalizado = (email ?? string.Empty).Trim().ToLowerInvariant();
            ViewBag.Email = normalizado;

            if (string.IsNullOrWhiteSpace(normalizado))
            {
                ViewBag.Error = "Ingresá tu email.";
                return View();
            }

            try
            {
                // Cooldown por email para evitar reenvíos repetidos por la misma cuenta.
                var cacheKey = $"ReenvioActivacion_{normalizado}";
                if (_cache.TryGetValue(cacheKey, out _))
                {
                    ViewBag.Success = MensajeReenvioGenerico;
                    return View();
                }

                var result = await _registroService.ReenviarActivacionAsync(normalizado);

                if (!result.Success)
                {
                    if (result.ErrorCode == "VALIDATION_ERROR")
                        ViewBag.Error = result.ErrorMessage;
                    else
                        ViewBag.Error = "No se pudo procesar la solicitud. Intentá nuevamente más tarde.";

                    return View();
                }

                _cache.Set(cacheKey, true, TimeSpan.FromMinutes(2));
                ViewBag.Success = MensajeReenvioGenerico;
                return View();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado al reenviar la activación");
                ViewBag.Error = "No se pudo procesar la solicitud. Intentá nuevamente más tarde.";
                return View();
            }
        }
    }
}
