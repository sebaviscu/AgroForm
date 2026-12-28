using System.Diagnostics;
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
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
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(SqlConnectivityHealthCheck.OverallTimeoutSeconds + 2),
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
        public async Task HealthChecksRegistrados_SeEjecutanEnParalelo()
        {
            // DefaultHealthCheckService corre los checks en paralelo: si fuera
            // secuencial, el primer check esperaría 3 s al segundo y el total
            // superaría ese umbral. Así /health queda acotado por el timeout
            // individual (~5 s) y no por la suma.
            var iniciados = 0;
            var ambosIniciados = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            IHealthCheck CrearCheck() => new CheckParalelo(async ct =>
            {
                if (Interlocked.Increment(ref iniciados) == 2)
                    ambosIniciados.TrySetResult(true);

                await Task.WhenAny(ambosIniciados.Task, Task.Delay(TimeSpan.FromSeconds(3), ct));
            });

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHealthChecks()
                .AddCheck("primero", CrearCheck())
                .AddCheck("segundo", CrearCheck());
            using var provider = services.BuildServiceProvider();
            var healthService = provider.GetRequiredService<HealthCheckService>();
            var sw = Stopwatch.StartNew();

            var report = await healthService.CheckHealthAsync();

            sw.Stop();
            Assert.Equal(2, iniciados);
            Assert.Equal(HealthStatus.Healthy, report.Status);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2),
                $"Los health checks tardaron {sw.Elapsed}; DefaultHealthCheckService debe ejecutarlos en paralelo.");
        }

        private sealed class CheckParalelo : IHealthCheck
        {
            private readonly Func<CancellationToken, Task> _accion;

            public CheckParalelo(Func<CancellationToken, Task> accion) => _accion = accion;

            public async Task<HealthCheckResult> CheckHealthAsync(
                HealthCheckContext context, CancellationToken cancellationToken = default)
            {
                await _accion(cancellationToken);
                return HealthCheckResult.Healthy();
            }
        }

        [Fact]
        public void ApiKeyPrefixRegistry_SoloReconoceLaClaveCompletaRegistrada()
        {
            ApiKeyPrefixRegistry.RegistrarClaveValidada(null, "1234567890ABCDEF");
            ApiKeyPrefixRegistry.RegistrarClaveValidada("clave", null);
            ApiKeyPrefixRegistry.RegistrarClaveValidada("   ", "1234567890ABCDEF");

            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(null, out _));
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo("", out _));
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo("   ", out _));

            const string prefijo = "1234567890ABCDEF";
            var clave = $"agf_{prefijo}_" + new string('a', 43);
            var claveConSecretoInvalido = $"agf_{prefijo}_" + new string('b', 43);

            ApiKeyPrefixRegistry.RegistrarClaveValidada(clave, prefijo);

            Assert.True(ApiKeyPrefixRegistry.TryObtenerPrefijo(clave, out var encontrado));
            Assert.Equal(prefijo, encontrado);
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(claveConSecretoInvalido, out _));

            ApiKeyPrefixRegistry.QuitarPrefijo(prefijo);
            Assert.False(ApiKeyPrefixRegistry.TryObtenerPrefijo(clave, out _));
            ApiKeyPrefixRegistry.QuitarPrefijo(null);
            ApiKeyPrefixRegistry.QuitarPrefijo("   ");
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
        public void ApiKeyService_UsaLoggerDeSuCategoriaParaQueElOverrideDeSerilogLoPersista()
        {
            var parametros = typeof(ApiKeyService).GetConstructors().Single().GetParameters();

            Assert.Contains(parametros, p => p.ParameterType == typeof(ILogger<ApiKeyService>));
        }

        [Fact]
        public void Program_RegistraPoliticaDeSaludSatelitalYPermiteLogsDeAuditoriaDeApiKeys()
        {
            Assert.Contains("AddPolicy(RateLimitPolicies.SateliteHealth", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("AgroForm.Business.Services.ApiKeyService", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("LogEventLevel.Information", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void RateLimitPolicies_SateliteConApiKeyValidaConocida_ParticionaPorPrefijo()
        {
            const string prefijo = "ABCDEF0123456789";
            var clave = $"agf_{prefijo}_" + new string('x', 43);
            ApiKeyPrefixRegistry.RegistrarClaveValidada(clave, prefijo);
            var contexto = new DefaultHttpContext();
            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] = clave;

            var particion = RateLimitPolicies.PartitionSatelite(contexto);

            Assert.Equal("satelite:key:" + prefijo, particion.PartitionKey);
            Assert.DoesNotContain(new string('x', 43), particion.PartitionKey, StringComparison.Ordinal);
        }

        [Fact]
        public void RateLimitPolicies_SateliteConPrefijoConocidoPeroSecretoInvalido_CaeAlLimitePorIp()
        {
            const string prefijo = "ABCDF0123456789A";
            var clave = $"agf_{prefijo}_" + new string('x', 43);
            var claveFalsa = $"agf_{prefijo}_" + new string('y', 43);
            ApiKeyPrefixRegistry.RegistrarClaveValidada(clave, prefijo);
            var contexto = new DefaultHttpContext();
            contexto.Connection.RemoteIpAddress = IPAddress.Parse("10.9.8.7");
            contexto.Request.Headers[RateLimitPolicies.ApiKeyHeader] = claveFalsa;

            Assert.Equal("satelite:10.9.8.7", RateLimitPolicies.PartitionSatelite(contexto).PartitionKey);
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
        public void SoloAutomationControllerYRateLimitPolicies_LeenAutomationApiKey()
        {
            var raiz = Raiz;
            var archivos = new[] { "AgroForm.Web", "AgroForm.Business" }
                .SelectMany(carpeta => Directory.EnumerateFiles(
                    Path.Combine(raiz, carpeta), "*.cs", SearchOption.AllDirectories))
                .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                         && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .ToList();

            static string SinComentarios(string texto)
                => System.Text.RegularExpressions.Regex.Replace(
                    System.Text.RegularExpressions.Regex.Replace(
                        texto, @"/\*.*?\*/", string.Empty,
                        System.Text.RegularExpressions.RegexOptions.Singleline),
                    @"(?m)//.*$", string.Empty);

            static bool LeeConfigAutomation(string contenido)
                => LeeConfigAutomationDirecta(contenido)
                || LeeConfigAutomationIndirecta(contenido);

            var lectores = archivos
                .Where(a => LeeConfigAutomation(SinComentarios(File.ReadAllText(a))))
                .Select(a => Path.GetRelativePath(raiz, a).Replace('\\', '/'))
                .OrderBy(a => a, StringComparer.Ordinal)
                .ToList();

            Assert.Equal(
                new[]
                {
                    "AgroForm.Web/Controllers/AutomationController.cs",
                    "AgroForm.Web/Utilities/RateLimitPolicies.cs"
                },
                lectores);

            // Los controllers y servicios satelitales usan API keys por licencia
            // (IApiKeyService), nunca la credencial global de automatización.
            var satelite = archivos
                .Where(a => Path.GetFileName(a).StartsWith("Satelite", StringComparison.OrdinalIgnoreCase))
                .ToList();
            Assert.NotEmpty(satelite);
            foreach (var archivo in satelite)
            {
                var contenido = SinComentarios(File.ReadAllText(archivo));
                Assert.DoesNotContain("Automation:ApiKey", contenido, StringComparison.Ordinal);
                Assert.DoesNotContain("Automation", contenido, StringComparison.Ordinal);
            }
        }

        private static bool LeeConfigAutomationDirecta(string contenido)
            => contenido.Contains("Automation:ApiKey", StringComparison.Ordinal)
            || contenido.Contains("GetSection(\"Automation\")", StringComparison.Ordinal)
            || contenido.Contains("[\"Automation\"]", StringComparison.Ordinal);

        /// <summary>
        /// Detecta lecturas de la configuración Automation:ApiKey por literales
        /// equivalentes (GetValue/GetSection/indexer/case-insensitive), por
        /// concatenación de "Automation" con otro texto o por la variable de
        /// entorno Automation__ApiKey. No usa "Automation" suelto para evitar
        /// falsos positivos con el nombre del controller en Program.cs.
        /// </summary>
        private static bool LeeConfigAutomationIndirecta(string contenido)
        {
            if (contenido.Contains("Automation__ApiKey", StringComparison.OrdinalIgnoreCase))
                return true;

            var patronCadena = new System.Text.RegularExpressions.Regex(
                @"\$?""(?:\\.|""|[^""\\])*""|@""(?:""""|[^""])*""",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            foreach (System.Text.RegularExpressions.Match match in patronCadena.Matches(contenido))
            {
                var literal = match.Value;
                var inicioComillas = literal.IndexOf('"');
                if (inicioComillas < 0)
                    continue;

                var valor = literal[inicioComillas..].Trim('"').Replace("\"\"", "\"");
                if (valor.Equals("Automation", StringComparison.OrdinalIgnoreCase)
                    || valor.StartsWith("Automation:", StringComparison.OrdinalIgnoreCase)
                    || valor.StartsWith("Automation__", StringComparison.OrdinalIgnoreCase)
                    || valor.Contains("Automation__ApiKey", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        [Fact]
        public void Program_HabilitaAuditoriaDeInformacionDeAutomationController()
        {
            // Valida el encadenamiento completo del override de Serilog, no sólo
            // la presencia del nombre del controller en Program.cs.
            var patron = new System.Text.RegularExpressions.Regex(
                @"\.\s*MinimumLevel\s*\.\s*Override\s*\(\s*""AgroForm\.Web\.Controllers\.AutomationController""\s*,\s*(?:Serilog\.Events\.)?LogEventLevel\.Information\s*\)",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.Single(patron.Matches(ProgramCs).Cast<System.Text.RegularExpressions.Match>());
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
