namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Headers de seguridad HTTP y política de caché de estáticos.
    /// La CSP se envía primero en Report-Only para inventariar violaciones sin
    /// romper la UI existente (incluye scripts inline heredados).
    /// </summary>
    public static class SecurityHeadersPolicy
    {
        public const string ContentSecurityPolicyReportOnly =
            "default-src 'self'; base-uri 'self'; frame-ancestors 'none'; object-src 'none'; " +
            "script-src 'self' 'unsafe-inline' https://code.jquery.com https://cdn.jsdelivr.net " +
            "https://cdnjs.cloudflare.com https://cdn.datatables.net https://unpkg.com; " +
            "style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://cdnjs.cloudflare.com " +
            "https://cdn.datatables.net https://unpkg.com; " +
            "img-src 'self' data: blob: https:; font-src 'self' data: https:; " +
            "connect-src 'self'; worker-src 'self'; manifest-src 'self'; media-src 'self'";

        public const string PermissionsPolicy =
            "camera=(), microphone=(), geolocation=(), payment=(), usb=()";

        public static void Apply(Microsoft.AspNetCore.Http.IHeaderDictionary headers)
        {
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = PermissionsPolicy;
            headers["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";
            headers["Content-Security-Policy-Report-Only"] = ContentSecurityPolicyReportOnly;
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
