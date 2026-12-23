namespace AgroForm.Tests.Security
{
    public class LandingPageTests
    {
        private static string BuscarArchivo(params string[] partes)
        {
            foreach (var inicio in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
            {
                var actual = new DirectoryInfo(inicio);
                while (actual != null)
                {
                    var candidato = Path.Combine(new[] { actual.FullName }.Concat(partes).ToArray());
                    if (File.Exists(candidato))
                        return candidato;

                    actual = actual.Parent;
                }
            }

            throw new FileNotFoundException("No se encontró el archivo esperado: " + string.Join("/", partes));
        }

        [Fact]
        public void LandingPage_IndexHtmlExisteEnWwwroot()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var indexPath = Path.Combine(raiz, "AgroForm.Web", "wwwroot", "index.html");

            Assert.True(File.Exists(indexPath), "Debe existir AgroForm.Web/wwwroot/index.html.");
            var html = File.ReadAllText(indexPath);
            Assert.Contains("<html", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("RindeCampo", html, StringComparison.Ordinal);
        }

        [Fact]
        public void RecursosSeoYPublicos_ExistenYEstanEnlazados()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var wwwroot = Path.Combine(raiz, "AgroForm.Web", "wwwroot");
            var index = File.ReadAllText(Path.Combine(wwwroot, "index.html"));
            var robots = File.ReadAllText(Path.Combine(wwwroot, "robots.txt"));
            var sitemap = File.ReadAllText(Path.Combine(wwwroot, "sitemap.xml"));
            var llms = File.ReadAllText(Path.Combine(wwwroot, "llms.txt"));
            var ia = File.ReadAllText(Path.Combine(wwwroot, "ia", "index.html"));
            var privacidad = File.ReadAllText(Path.Combine(wwwroot, "privacidad.html"));

            Assert.Contains("RindeCampo", index, StringComparison.Ordinal);
            Assert.Contains("/Access/Login", index, StringComparison.Ordinal);
            Assert.Contains("/Access/Registro", index, StringComparison.Ordinal);
            Assert.Contains("/privacidad.html", index, StringComparison.Ordinal);
            Assert.Contains("/ia/", index, StringComparison.Ordinal);
            Assert.Contains("Sitemap:", robots, StringComparison.Ordinal);
            Assert.Contains("https://www.rindecampo.com.ar/", sitemap, StringComparison.Ordinal);
            Assert.Contains("/ia/", sitemap, StringComparison.Ordinal);
            Assert.Contains("RindeCampo", llms, StringComparison.Ordinal);
            Assert.Contains("offline", llms, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("RindeCampo", ia, StringComparison.Ordinal);
            Assert.Contains("index, follow", ia, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("RindeCampo", privacidad, StringComparison.Ordinal);
        }

        [Fact]
        public void Program_UseDefaultFilesSeAplicaSiempreAntesDeStaticFiles()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var program = File.ReadAllText(Path.Combine(raiz, "AgroForm.Web", "Program.cs"))
                .Replace("\r\n", "\n");

            var indiceDefault = program.IndexOf("app.UseDefaultFiles();", StringComparison.Ordinal);
            var indiceStatic = program.IndexOf("app.UseStaticFiles(", StringComparison.Ordinal);

            Assert.True(indiceDefault > 0, "Program.cs debe llamar a app.UseDefaultFiles().");
            Assert.True(indiceStatic > indiceDefault, "UseStaticFiles debe ejecutarse después de UseDefaultFiles.");

            var bloque = program.Substring(indiceDefault, Math.Min(250, program.Length - indiceDefault));
            Assert.Contains("app.UseStaticFiles", bloque, StringComparison.Ordinal);

            // No debe quedar condicionado a Production/!IsDevelopment.
            var antes = program.Substring(Math.Max(0, indiceDefault - 220), Math.Min(220, indiceDefault));
            Assert.DoesNotContain("if (!app.Environment.IsDevelopment())", antes, StringComparison.Ordinal);
        }
    }
}
