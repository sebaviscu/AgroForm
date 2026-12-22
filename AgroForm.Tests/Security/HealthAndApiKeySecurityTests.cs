using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class HealthAndApiKeySecurityTests
    {
        private static string Raiz =>
            Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;

        private static string ProgramCs =>
            File.ReadAllText(Path.Combine(Raiz, "AgroForm.Web", "Program.cs"));

        private static string SateliteControllerCs =>
            File.ReadAllText(Path.Combine(Raiz, "AgroForm.Web", "Controllers", "SateliteController.cs"));

        private static IConfiguration ConfiguracionConSql(string? sql)
        {
            var valores = new Dictionary<string, string?>();
            if (sql != null)
                valores["ConnectionStrings:SQL"] = sql;
            return new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        }

        // ============================================================
        // /health
        // ============================================================

        [Fact]
        public async Task HealthCheck_SinConnectionString_DevuelveUnhealthyRapido()
        {
            var check = new SqlConnectivityHealthCheck(ConfiguracionConSql(null));
            var sw = Stopwatch.StartNew();

            var result = await check.CheckHealthAsync(new HealthCheckContext());

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.Contains("ConnectionStrings:SQL", result.Description);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2));
        }

        [Fact]
        public async Task HealthCheck_ConexionInaccesible_DevuelveUnhealthySinExponerCredenciales()
        {
            const string password = "ClaveSuperSecreta_123!";
            var check = new SqlConnectivityHealthCheck(
                ConfiguracionConSql(
                    $"Server=127.0.0.1,1;Database=master;User Id=usuario_test;Password={password};TrustServerCertificate=True;Encrypt=False;Connect Timeout=30"),
                connectTimeoutSeconds: 1);
            var sw = Stopwatch.StartNew();

            var result = await check.CheckHealthAsync(new HealthCheckContext());

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.DoesNotContain(password, result.Description ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain("127.0.0.1", result.Description ?? string.Empty, StringComparison.Ordinal);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(6),
                $"El health check tardó {sw.Elapsed}; debe respetar el timeout acotado.");
        }

        [Fact]
        public async Task HealthCheck_ConnectionStringMalformada_DevuelveUnhealthy()
        {
            var check = new SqlConnectivityHealthCheck(ConfiguracionConSql("esto-no-es-una-cadena"));

            var result = await check.CheckHealthAsync(new HealthCheckContext());

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
        }

        [Fact]
        public async Task HealthCheck_ConTokenCancelado_PropagaCancelacion()
        {
            var check = new SqlConnectivityHealthCheck(
                ConfiguracionConSql(
                    "Server=127.0.0.1,1;Database=master;User Id=x;Password=y;TrustServerCertificate=True;Encrypt=False"));
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => check.CheckHealthAsync(new HealthCheckContext(), cts.Token));
        }

        [Fact]
        public void ApiKeyPrefixRegistry_IgnoraValoresVaciosYConoceRegistrados()
        {
            ApiKeyPrefixRegistry.Registrar(null);
            ApiKeyPrefixRegistry.Registrar("");
            ApiKeyPrefixRegistry.Registrar("   ");

            Assert.False(ApiKeyPrefixRegistry.Conocer(null));
            Assert.False(ApiKeyPrefixRegistry.Conocer(""));
            Assert.False(ApiKeyPrefixRegistry.Conocer("   "));
            Assert.False(ApiKeyPrefixRegistry.Conocer("NOEXISTE12345678"));

            const string prefijo = "1234567890ABCDEF";
            ApiKeyPrefixRegistry.Registrar(prefijo);
            Assert.True(ApiKeyPrefixRegistry.Conocer(prefijo));
        }

        [Fact]
        public void Program_UsaUnUnicoHealthCheckSqlSinEfNiEndpointDuplicado()
        {
            Assert.Contains("AddCheck<SqlConnectivityHealthCheck>(\"sql\")", ProgramCs, StringComparison.Ordinal);
            Assert.DoesNotContain("AddDbContextCheck", ProgramCs, StringComparison.Ordinal);

            var mapHealth = ProgramCs.Split("MapHealthChecks(\"/health\"").Length - 1;
            Assert.Equal(1, mapHealth);
            Assert.DoesNotContain("MapGet(\"/health\"", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void StartupPolicy_PermiteConsolaApiKeySoloEnRutasExactas()
        {
            Assert.True(global::AgroForm.Web.Utilities.StartupPolicy.EsRutaAdminPermitida(new PathString("/ApiKey")));
            Assert.True(global::AgroForm.Web.Utilities.StartupPolicy.EsRutaAdminPermitida(new PathString("/ApiKey/Crear")));
            Assert.True(global::AgroForm.Web.Utilities.StartupPolicy.EsRutaAdminPermitida(new PathString("/ApiKey/Listar")));
            Assert.False(global::AgroForm.Web.Utilities.StartupPolicy.EsRutaAdminPermitida(new PathString("/ApiKeyOtraCosa")));
        }

        // ============================================================
        // Rate limiting por API key / salud satelital
        // ============================================================

        [Fact]
        public void Program_RegistraPoliticaDeSaludSatelitalYPermiteLogsDeAuditoriaDeApiKeys()
        {
            Assert.Contains("AddPolicy(RateLimitPolicies.SateliteHealth", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("AgroForm.Business.Services.ApiKeyService", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("LogEventLevel.Information", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void RateLimitPolicies_SateliteConApiKeyConocida_ParticionaPorPrefijo()
        {
            const string prefijo = "ABCDEF0123456789";
            ApiKeyPrefixRegistry.Registrar(prefijo);
            var contexto = new DefaultHttpContext();
            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] =
                $"agf_{prefijo}_" + new string('x', 43);

            var particion = RateLimitPolicies.PartitionSatelite(contexto);

            Assert.Equal("satelite:key:" + prefijo, particion.PartitionKey);
            Assert.DoesNotContain(new string('x', 43), particion.PartitionKey, StringComparison.Ordinal);
        }

        [Fact]
        public void RateLimitPolicies_SateliteConPrefijoDesconocidoOCualquierHeader_CaeAlLimitePorIp()
        {
            var contexto = new DefaultHttpContext();
            contexto.Connection.RemoteIpAddress = IPAddress.Parse("10.9.8.7");
            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] =
                "agf_FFFFFFFFFFFFFFFF_" + new string('x', 43);

            Assert.Equal("satelite:10.9.8.7", RateLimitPolicies.PartitionSatelite(contexto).PartitionKey);

            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] = "basura";
            Assert.Equal("satelite:10.9.8.7", RateLimitPolicies.PartitionSatelite(contexto).PartitionKey);

            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] =
                "agf_ZZZZZZZZZZZZZZZZ_" + new string('x', 43);
            Assert.Equal("satelite:10.9.8.7", RateLimitPolicies.PartitionSatelite(contexto).PartitionKey);
        }

        [Fact]
        public void RateLimitPolicies_SateliteConUsuarioSinKey_ParticionaPorUsuario()
        {
            var contexto = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "42")
                }, "AgroFormAuth"))
            };

            Assert.Equal("satelite:42", RateLimitPolicies.PartitionSatelite(contexto).PartitionKey);
        }

        [Fact]
        public void RateLimitPolicies_SaludSatelital_LimitaPorIp()
        {
            var contexto = new DefaultHttpContext();
            contexto.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.5");
            var particion = RateLimitPolicies.PartitionSateliteHealth(contexto);

            Assert.Equal("satelite-health:10.0.0.5", particion.PartitionKey);
            Assert.Equal(10, RateLimitPolicies.SateliteHealthPermitLimit);

            using var limiter = particion.Factory(particion.PartitionKey);
            var leases = new List<RateLimitLease>();
            for (var i = 0; i < RateLimitPolicies.SateliteHealthPermitLimit; i++)
            {
                var lease = limiter.AttemptAcquire(1);
                Assert.True(lease.IsAcquired);
                leases.Add(lease);
            }

            using var excedido = limiter.AttemptAcquire(1);
            Assert.False(excedido.IsAcquired);
            foreach (var lease in leases)
                lease.Dispose();
        }

        [Fact]
        public void SateliteController_NoUsaLaApiKeyGlobalDeAutomation()
        {
            Assert.DoesNotContain("Automation:ApiKey", SateliteControllerCs, StringComparison.Ordinal);
            Assert.DoesNotContain("ApiKeyComparer", SateliteControllerCs, StringComparison.Ordinal);
            Assert.Contains("_apiKeyService.ValidarAsync", SateliteControllerCs, StringComparison.Ordinal);
            var attr = typeof(AgroForm.Web.Controllers.SateliteController)
                .GetMethod(nameof(AgroForm.Web.Controllers.SateliteController.Health))!
                .GetCustomAttributes(typeof(Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute), false)
                .Cast<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()
                .Single();
            Assert.Equal(RateLimitPolicies.SateliteHealth, attr.PolicyName);
        }

        private static string BuscarArchivo(string nombre)
        {
            var actual = new DirectoryInfo(AppContext.BaseDirectory);
            while (actual != null)
            {
                var candidato = Path.Combine(actual.FullName, nombre);
                if (File.Exists(candidato))
                    return candidato;

                actual = actual.Parent;
            }

            throw new FileNotFoundException("No se encontró el archivo esperado: " + nombre);
        }
    }
}
