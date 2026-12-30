using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Guardas estáticas de configuración web en Program.cs que no se pueden
    /// ejercitar unitariamente sin levantar el host completo.
    /// </summary>
    public class WebHardeningSourceTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
        private static readonly string ProgramCs =
            File.ReadAllText(Path.Combine(Raiz, "AgroForm.Web", "Program.cs"));

        [Fact]
        public void Program_DefinePoliticasDeRateLimitParaEndpointsCostosos()
        {
            Assert.Contains("AddPolicy(RateLimitPolicies.Reportes", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("AddPolicy(RateLimitPolicies.Satelite", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("AddPolicy(RateLimitPolicies.Automatizacion", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("StatusCodes.Status429TooManyRequests", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void Program_AplicaRateLimiterDespuesDeAutenticacionYAutorizacion()
        {
            var autenticacion = ProgramCs.IndexOf("app.UseAuthentication();", StringComparison.Ordinal);
            var autorizacion = ProgramCs.IndexOf("app.UseAuthorization();", StringComparison.Ordinal);
            var rateLimiter = ProgramCs.IndexOf("app.UseRateLimiter();", StringComparison.Ordinal);

            Assert.True(autenticacion >= 0);
            Assert.True(autorizacion > autenticacion);
            Assert.True(rateLimiter > autorizacion);
        }

        [Fact]
        public void Program_PermiteLogInformationDelInterceptorParaAuditarSystemScope()
        {
            Assert.Contains("TenantSessionContextInterceptor", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("Serilog.Events.LogEventLevel.Information", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void Program_UsaKeyRingFailClosedYHeadersDeSeguridad()
        {
            Assert.Contains("DataProtectionKeyRingPolicy.ResolveKeysPath", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("IncludeSubDomains = true", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("SecurityHeadersPolicy.Apply", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("SecurityHeadersPolicy.CacheControlFor", ProgramCs, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR EN LA KEY", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void Program_ReejecutaStatusCodesUnaSolaVezAntesDeRouting()
        {
            var statusCodes = ProgramCs.IndexOf("app.UseStatusCodePagesWithReExecute(\"/404\");", StringComparison.Ordinal);
            var routing = ProgramCs.IndexOf("app.UseRouting();", StringComparison.Ordinal);
            Assert.True(statusCodes >= 0);
            Assert.True(routing > statusCodes);
            Assert.Equal(1, ProgramCs.Split("UseStatusCodePagesWithReExecute").Length - 1);
            Assert.DoesNotContain("UseStatusCodePagesWithReExecute(\"/Home/Error\"", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void ReenviarActivacion_DeclaraFaviconLocal()
        {
            var vista = File.ReadAllText(Path.Combine(Raiz, "AgroForm.Web", "Views", "Registro", "ReenviarActivacion.cshtml"));
            Assert.Contains("rel=\"shortcut icon\"", vista, StringComparison.Ordinal);
            Assert.Contains("/images/favicon.ico", vista, StringComparison.Ordinal);
        }

        [Fact]
        public void Program_RechazaAllowedHostsWildcardEnProduccion()
        {
            Assert.Contains("AllowedHosts debe configurarse con dominios", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("!builder.Environment.IsDevelopment()", ProgramCs, StringComparison.Ordinal);
            Assert.Contains("allowedHostsConfig.Contains('*'", ProgramCs, StringComparison.Ordinal);
        }

        [Fact]
        public void Program_CorsLocalhostSoloQuedaHabilitadoEnDesarrollo()
        {
            var indiceCors = ProgramCs.IndexOf("else if (builder.Environment.IsDevelopment())", StringComparison.Ordinal);
            Assert.True(indiceCors >= 0);
            var bloque = ProgramCs.Substring(indiceCors, Math.Min(500, ProgramCs.Length - indiceCors));
            Assert.Contains("SetIsOriginAllowed(origin => new Uri(origin).Host == \"localhost\")", bloque, StringComparison.Ordinal);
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
