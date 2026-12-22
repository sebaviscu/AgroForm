using Xunit;

namespace AgroForm.Tests.Security
{
    public class CiHardeningTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
        private static readonly string Ci =
            File.ReadAllText(Path.Combine(Raiz, ".github", "workflows", "ci.yml"));

        [Fact]
        public void Ci_GitleaksEstaFijadoSinLatest()
        {
            Assert.Contains("zricethezav/gitleaks:v8.30.1", Ci, StringComparison.Ordinal);
            Assert.DoesNotContain("gitleaks:latest", Ci, StringComparison.Ordinal);
        }

        [Fact]
        public void Ci_ElGateDeVulnerabilidadesFallaAnteHallazgos()
        {
            Assert.Contains("--vulnerable --format json", Ci, StringComparison.Ordinal);
            Assert.Contains("select(has(\"vulnerabilities\"))", Ci, StringComparison.Ordinal);
            Assert.Contains("exit 1", Ci, StringComparison.Ordinal);
        }

        [Fact]
        public void Dependabot_ConfiguraAccionesNuGetYNpm()
        {
            var ruta = Path.Combine(Raiz, ".github", "dependabot.yml");
            Assert.True(File.Exists(ruta));
            var dependabot = File.ReadAllText(ruta);
            Assert.Contains("package-ecosystem: \"github-actions\"", dependabot, StringComparison.Ordinal);
            Assert.Contains("package-ecosystem: \"nuget\"", dependabot, StringComparison.Ordinal);
            Assert.Contains("package-ecosystem: \"npm\"", dependabot, StringComparison.Ordinal);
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
