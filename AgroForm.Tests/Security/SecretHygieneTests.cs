using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Guardas de higiene de secretos (T0.2 de
    /// plans/plan-seguridad-2026-12-21.md). Evita que vuelvan al árbol
    /// archivos con credenciales o valores sensibles sin redactar.
    /// </summary>
    public class SecretHygieneTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;

        private static readonly string[] ArchivosProhibidos =
        {
            "repomix-output.xml",
            "debug_log.txt"
        };

        [Fact]
        public void ArchivosSensibles_NoDebenExistirEnLaRaizDelRepo()
        {
            var presentes = ArchivosProhibidos
                .Where(nombre => File.Exists(Path.Combine(Raiz, nombre)))
                .ToList();

            Assert.True(presentes.Count == 0,
                "Estos archivos no deben estar en la raíz del repo: " + string.Join(", ", presentes));
        }

        [Fact]
        public void DocsAiDatabase_DebeUsarPlaceholdersYNoCredencialesSqlReales()
        {
            var ruta = Path.Combine(Raiz, "docs", "ai", "database.md");
            Assert.True(File.Exists(ruta), "No se encontró docs/ai/database.md");

            var contenido = File.ReadAllText(ruta);

            Assert.Contains("Password=[REDACTADO]", contenido, StringComparison.Ordinal);
            Assert.Contains("User ID=[REDACTADO]", contenido, StringComparison.Ordinal);

            var credenciales = Regex.Matches(
                    contenido,
                    @"(?i)\b(?:Password|Pwd|User ID|Uid)\s*=\s*(?<valor>[^;""'\s]+)")
                .Cast<Match>()
                .Select(m => m.Groups["valor"].Value)
                .ToList();

            Assert.NotEmpty(credenciales);
            Assert.True(
                credenciales.All(EsPlaceholder),
                "docs/ai/database.md contiene una credencial SQL sin redactar; usá [REDACTADO].");
        }

        [Fact]
        public void AppSettingsJson_NoDebeTenerClientSecretNiApiKeyNoVacios()
        {
            var ruta = Path.Combine(Raiz, "AgroForm.Web", "appsettings.json");
            Assert.True(File.Exists(ruta), "No se encontró AgroForm.Web/appsettings.json");

            using var documento = JsonDocument.Parse(
                File.ReadAllText(ruta),
                new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });

            var infracciones = new List<string>();
            BuscarCredencialesNoVacias(documento.RootElement, string.Empty, infracciones);

            Assert.True(infracciones.Count == 0,
                "appsettings.json tiene secretos con valor no vacío: " + string.Join(", ", infracciones));
        }

        private static bool EsPlaceholder(string valor)
        {
            return valor.StartsWith('[') && valor.EndsWith(']');
        }

        private static void BuscarCredencialesNoVacias(
            JsonElement elemento,
            string ruta,
            List<string> infracciones)
        {
            switch (elemento.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var propiedad in elemento.EnumerateObject())
                    {
                        var rutaActual = string.IsNullOrEmpty(ruta)
                            ? propiedad.Name
                            : ruta + ":" + propiedad.Name;

                        var esSensible = propiedad.Name.Equals("ClientSecret", StringComparison.OrdinalIgnoreCase)
                            || propiedad.Name.Equals("ApiKey", StringComparison.OrdinalIgnoreCase);

                        if (esSensible)
                        {
                            var vacio = propiedad.Value.ValueKind switch
                            {
                                JsonValueKind.String => string.IsNullOrWhiteSpace(propiedad.Value.GetString()),
                                JsonValueKind.Null => true,
                                _ => false
                            };

                            if (!vacio)
                                infracciones.Add(rutaActual);
                        }

                        BuscarCredencialesNoVacias(propiedad.Value, rutaActual, infracciones);
                    }
                    break;

                case JsonValueKind.Array:
                    var indice = 0;
                    foreach (var item in elemento.EnumerateArray())
                    {
                        BuscarCredencialesNoVacias(item, $"{ruta}[{indice}]", infracciones);
                        indice++;
                    }
                    break;
            }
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
