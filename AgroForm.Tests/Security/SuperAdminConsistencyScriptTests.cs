using Xunit;

namespace AgroForm.Tests.Security
{
    public class SuperAdminConsistencyScriptTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
        private static readonly string Script =
            File.ReadAllText(Path.Combine(Raiz, "Script SQL", "verificar_superadmin_consistencia.sql"));

        [Fact]
        public void Script_ExisteYEsSoloLectura()
        {
            Assert.Contains("SuperAdmin = 1 AND", Script, StringComparison.Ordinal);
            Assert.Contains("Rol <> 2", Script, StringComparison.Ordinal);
            Assert.Contains("SuperAdmin = 0 AND", Script, StringComparison.Ordinal);
            Assert.Contains("Rol = 2", Script, StringComparison.Ordinal);

            var sentenciasActivas = Script
                .Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("--", StringComparison.Ordinal))
                .ToList();

            Assert.DoesNotContain(sentenciasActivas, l =>
                l.StartsWith("UPDATE ", StringComparison.OrdinalIgnoreCase)
                || l.StartsWith("DELETE ", StringComparison.OrdinalIgnoreCase)
                || l.StartsWith("INSERT ", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(sentenciasActivas, l => l.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase));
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
