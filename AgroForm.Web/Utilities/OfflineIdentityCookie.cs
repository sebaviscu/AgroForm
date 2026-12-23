using Microsoft.AspNetCore.Http;
using System.Globalization;
using System.Security.Claims;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Cookie no sensible (solo IDs numéricos) que permite a la vista offline
    /// saber a qué licencia/usuario/campaña corresponde la sesión actual aun
    /// sin conexión. No se usa para autorizar: la autorización sigue siendo la
    /// cookie de autenticación y los claims del servidor.
    /// </summary>
    public static class OfflineIdentityCookie
    {
        public const string Nombre = "rindecampo_offline_identity";
        private const int DiasVigencia = 30;

        public static void Escribir(HttpContext? context, int? idLicencia, int? idUsuario, int? idCampania)
        {
            if (context == null)
                return;

            if (!idLicencia.HasValue || idLicencia.Value <= 0
                || !idUsuario.HasValue || idUsuario.Value <= 0
                || !idCampania.HasValue || idCampania.Value <= 0)
            {
                Eliminar(context);
                return;
            }

            var valor = string.Create(
                CultureInfo.InvariantCulture,
                $"{idLicencia.Value}.{idUsuario.Value}.{idCampania.Value}");

            context.Response.Cookies.Append(Nombre, valor, new CookieOptions
            {
                HttpOnly = false,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                IsEssential = true,
                MaxAge = TimeSpan.FromDays(DiasVigencia)
            });
        }

        public static void EscribirDesdeUsuario(HttpContext? context, ClaimsPrincipal? user)
        {
            if (context == null)
                return;

            if (user == null)
            {
                Eliminar(context);
                return;
            }

            Escribir(
                context,
                ParsearClaimPositivo(user.FindFirst("Licencia")?.Value),
                ParsearClaimPositivo(user.FindFirst(ClaimTypes.NameIdentifier)?.Value),
                ParsearClaimPositivo(user.FindFirst("Campania")?.Value));
        }

        public static void Eliminar(HttpContext? context)
        {
            context?.Response.Cookies.Delete(Nombre, new CookieOptions
            {
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/"
            });
        }

        private static int? ParsearClaimPositivo(string? valor)
        {
            if (int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0)
                return id;
            return null;
        }
    }
}
