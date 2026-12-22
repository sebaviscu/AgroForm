namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Headers de seguridad HTTP y política de caché de estáticos.
    /// La CSP se envía en modo enforcement: los scripts solo pueden cargarse
    /// desde el propio origen y no se permiten handlers inline. Las librerías
    /// front-end están self-hosteadas en wwwroot/lib y los datos del servidor
    /// se pasan por atributos data-*.
    /// Deuda residual: style-src mantiene 'unsafe-inline' por la gran cantidad
    /// de estilos y atributos style inline existentes en las vistas/plugins.
    /// </summary>
    public static class SecurityHeadersPolicy
    {
        public const string ContentSecurityPolicy =
            "default-src 'self'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'; object-src 'none'; " +
            "script-src 'self'; script-src-attr 'none'; " +
            "style-src 'self' 'unsafe-inline'; " +
            "img-src 'self' data: blob: https://server.arcgisonline.com https://*.tile.openstreetmap.org " +
            "https://mt0.google.com https://mt1.google.com https://mt2.google.com https://mt3.google.com; " +
            "font-src 'self' data:; " +
            "connect-src 'self'; worker-src 'self'; manifest-src 'self'; media-src 'self'";

        public const string PermissionsPolicy =
            "camera=(), microphone=(), geolocation=(self), payment=(), usb=()";

        public static void Apply(Microsoft.AspNetCore.Http.IHeaderDictionary headers)
        {
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = PermissionsPolicy;
            headers["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";
            headers["Content-Security-Policy"] = ContentSecurityPolicy;
        }

        /// <summary>
        /// HTML, landing, manifest, service worker y archivos SEO deben
        /// revalidarse siempre para no quedar fijados un año en caché.
        /// Assets con <c>asp-append-version</c> pueden cachearse largo tiempo.
        /// </summary>
        public static string CacheControlFor(string? pathOrFileName)
        {
            var name = Path.GetFileName(pathOrFileName ?? string.Empty).ToLowerInvariant();
            if (name.EndsWith(".html", StringComparison.Ordinal)
                || name is "manifest.json" or "sw.js" or "robots.txt" or "sitemap.xml" or "llms.txt")
            {
                return "no-cache, must-revalidate";
            }

            return "public,max-age=31536000";
        }
    }
}
