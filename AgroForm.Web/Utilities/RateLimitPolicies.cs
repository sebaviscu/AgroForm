using System.Security.Claims;
using System.Threading.RateLimiting;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Políticas de rate limiting de endpoints costosos. Se centralizan acá
    /// para poder probar la partición y los límites sin levantar el host.
    /// </summary>
    public static class RateLimitPolicies
    {
        public const string Reportes = "reportes";
        public const string Satelite = "satelite";
        public const string SateliteHealth = "satelite-health";
        public const string Automatizacion = "automation";
        public const string Portal = "portal";

        public const int ReportesPermitLimit = 120;
        public const int SatelitePermitLimit = 600;
        public const int SateliteHealthPermitLimit = 10;
        public const int AutomatizacionPermitLimit = 120;
        public const int PortalPermitLimit = 60;
        public const string ApiKeyHeader = "x-api-key";

        public static RateLimitPartition<string> PartitionReportes(HttpContext context) =>
            CrearPorUsuario(Reportes, context, ReportesPermitLimit, TimeSpan.FromMinutes(1));

        public static RateLimitPartition<string> PartitionSatelite(HttpContext context)
        {
            // Sólo una clave completa ya validada en esta instancia obtiene
            // bucket por key/licencia. Un prefijo público con secreto inválido
            // no coincide con la huella registrada y cae al límite por
            // usuario/IP, evitando agotar la cuota de una key legítima.
            var provided = context.Request.Headers[ApiKeyHeader].ToString().Trim();
            if (ApiKeyPrefixRegistry.TryObtenerPrefijo(provided, out var prefijo))
            {
                return CrearVentanaFija(
                    "satelite:key:" + prefijo,
                    SatelitePermitLimit,
                    TimeSpan.FromMinutes(1));
            }

            return CrearPorUsuario(Satelite, context, SatelitePermitLimit, TimeSpan.FromMinutes(1));
        }

        public static RateLimitPartition<string> PartitionSateliteHealth(HttpContext context) =>
            CrearVentanaFija(
                "satelite-health:" + (context.Connection.RemoteIpAddress?.ToString() ?? "anon"),
                SateliteHealthPermitLimit,
                TimeSpan.FromMinutes(1));

        public static RateLimitPartition<string> PartitionPortal(HttpContext context)
        {
            var ip = context.Connection.RemoteIpAddress?.ToString() ?? "anon";
            var token = context.Request.RouteValues["token"]?.ToString() ?? string.Empty;
            var tokenKey = string.IsNullOrEmpty(token) ? "sin-token" : ApiKeyComparer.Fingerprint(token);
            return CrearVentanaFija(
                "portal:" + ip + ":" + tokenKey,
                PortalPermitLimit,
                TimeSpan.FromMinutes(1));
        }

        public static RateLimitPartition<string> PartitionAutomatizacion(HttpContext context)        {
            var expected = context.RequestServices?
                .GetService<IConfiguration>()?["Automation:ApiKey"];
            var provided = context.Request.Headers[ApiKeyHeader].ToString();

            var partitionKey = ApiKeyComparer.IsMatch(provided, expected)
                ? "automation:key:" + ApiKeyComparer.Fingerprint(provided)
                : "automation:ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "anon");

            return CrearVentanaFija(partitionKey, AutomatizacionPermitLimit, TimeSpan.FromMinutes(1));
        }

        private static RateLimitPartition<string> CrearPorUsuario(
            string policyName,
            HttpContext context,
            int permitLimit,
            TimeSpan window)
        {
            var usuarioOIp = context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "anon";

            return CrearVentanaFija(policyName + ":" + usuarioOIp, permitLimit, window);
        }

        private static RateLimitPartition<string> CrearVentanaFija(
            string partitionKey,
            int permitLimit,
            TimeSpan window)
        {
            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitLimit,
                    Window = window,
                    QueueLimit = 0
                });
        }
    }
}
