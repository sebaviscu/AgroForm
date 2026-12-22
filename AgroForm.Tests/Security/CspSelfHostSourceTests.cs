using System.Text.RegularExpressions;
using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Guardas de la migración a assets self-host y CSP enforcement:
    /// no debe quedar ningún script ejecutable inline, handler on* ni CDN
    /// externa en vistas, HTML estático o JS propio.
    /// </summary>
    public class CspSelfHostSourceTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
        private static readonly string WebRoot = Path.Combine(Raiz, "AgroForm.Web");
        private static readonly string[] HostsCdn =
        {
            "cdn.jsdelivr.net",
            "unpkg.com",
            "code.jquery.com",
            "cdnjs.cloudflare.com",
            "cdn.datatables.net"
        };

        [Fact]
        public void VistasHtmlYJsPropios_NoUsanScriptsInlineHandlersOnNiCdn()
        {
            var archivos = new List<string>();
            archivos.AddRange(Directory.GetFiles(
                Path.Combine(WebRoot, "Views"), "*.cshtml", SearchOption.AllDirectories));
            archivos.AddRange(Directory.GetFiles(
                Path.Combine(WebRoot, "wwwroot"), "*.html", SearchOption.TopDirectoryOnly));
            archivos.AddRange(Directory.GetFiles(
                Path.Combine(WebRoot, "wwwroot", "js"), "*.js", SearchOption.AllDirectories));

            var infracciones = new List<string>();

            foreach (var archivo in archivos)
            {
                var contenido = File.ReadAllText(archivo);
                var relativo = Path.GetRelativePath(Raiz, archivo);
                var esJs = archivo.EndsWith(".js", StringComparison.OrdinalIgnoreCase);

                if (Regex.IsMatch(
                    contenido,
                    @"\son[a-z]+\s*=\s*[""']",
                    RegexOptions.IgnoreCase))
                {
                    infracciones.Add($"{relativo}: atributo on* inline");
                }

                foreach (var host in HostsCdn)
                {
                    if (contenido.Contains(host, StringComparison.OrdinalIgnoreCase))
                    {
                        infracciones.Add($"{relativo}: referencia a CDN {host}");
                    }
                }

                if (esJs)
                    continue;

                if (Regex.IsMatch(
                    contenido,
                    @"<script\b(?![^>]*\bsrc\s*=)(?![^>]*\btype\s*=\s*[""']application/ld\+json[""'])[^>]*>",
                    RegexOptions.IgnoreCase))
                {
                    infracciones.Add($"{relativo}: script inline ejecutable");
                }

                if (Regex.IsMatch(
                    contenido,
                    @"<script\b[^>]*\bsrc\s*=\s*[""']https?://",
                    RegexOptions.IgnoreCase))
                {
                    infracciones.Add($"{relativo}: <script> externo");
                }

                foreach (Match link in Regex.Matches(contenido, @"<link\b[^>]*>", RegexOptions.IgnoreCase))
                {
                    var etiqueta = link.Value;
                    if (Regex.IsMatch(etiqueta, @"rel\s*=\s*[""']stylesheet[""']", RegexOptions.IgnoreCase)
                        && Regex.IsMatch(etiqueta, @"href\s*=\s*[""']https?://", RegexOptions.IgnoreCase))
                    {
                        infracciones.Add($"{relativo}: <link rel=stylesheet> externo");
                    }
                }
            }

            Assert.True(infracciones.Count == 0,
                "Infracciones CSP/self-host: " + string.Join("; ", infracciones));
        }

        [Fact]
        public void ReferenciasLocales_ExistenYLosAssetsEnVistasUsanVersionado()
        {
            var archivos = new List<string>();
            archivos.AddRange(Directory.GetFiles(
                Path.Combine(WebRoot, "Views"), "*.cshtml", SearchOption.AllDirectories));
            archivos.AddRange(Directory.GetFiles(
                Path.Combine(WebRoot, "wwwroot"), "*.html", SearchOption.TopDirectoryOnly));

            var faltantes = new List<string>();
            var sinVersion = new List<string>();

            foreach (var archivo in archivos)
            {
                var contenido = File.ReadAllText(archivo);
                var relativo = Path.GetRelativePath(Raiz, archivo);

                foreach (Match referencia in Regex.Matches(contenido, @"(?:~/|/)(?:lib|js)/[^""'\s>]+"))
                {
                    var rutaWeb = referencia.Value.TrimStart('~', '/');
                    var rutaFisica = Path.Combine(WebRoot, "wwwroot", rutaWeb.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(rutaFisica))
                    {
                        faltantes.Add($"{relativo}: {referencia.Value}");
                    }
                }

                if (!archivo.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase))
                    continue;

                var lineas = File.ReadAllLines(archivo);
                for (var i = 0; i < lineas.Length; i++)
                {
                    var linea = lineas[i];
                    if (Regex.IsMatch(linea, @"(?:src|href)=""~\/(?:lib|js)\/[^""]+""")
                        && !linea.Contains("asp-append-version=\"true\"", StringComparison.Ordinal))
                    {
                        sinVersion.Add($"{relativo}:{i + 1}");
                    }
                }
            }

            Assert.True(faltantes.Count == 0,
                "Referencias locales inexistentes: " + string.Join("; ", faltantes));
            Assert.True(sinVersion.Count == 0,
                "Assets locales sin asp-append-version: " + string.Join("; ", sinVersion));
            Assert.True(File.Exists(Path.Combine(WebRoot, "wwwroot", "lib", "README.md")),
                "Falta wwwroot/lib/README.md con el inventario de librerías self-host.");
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
