using System.Security.Claims;
using System.Threading.RateLimiting;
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
        public const string Automatizacion = "automation";

        public const int ReportesPermitLimit = 120;
        public const int SatelitePermitLimit = 600;
        public const int AutomatizacionPermitLimit = 120;
        public const string ApiKeyHeader = "x-api-key";

        public static RateLimitPartition<string> PartitionReportes(HttpContext context) =>
            CrearPorUsuario(Reportes, context, ReportesPermitLimit, TimeSpan.FromMinutes(1));

        public static RateLimitPartition<string> PartitionSatelite(HttpContext context) =>
            CrearPorUsuario(Satelite, context, SatelitePermitLimit, TimeSpan.FromMinutes(1));

        public static RateLimitPartition<string> PartitionAutomatizacion(HttpContext context)
        {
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
