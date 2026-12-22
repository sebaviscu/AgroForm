using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Guardas estáticas contra regresiones del XSS almacenado (P0.2 de
    /// docs/seguridad/auditoria-2026-12.md). No ejecuta JavaScript: verifica que
    /// los sinks corregidos sigan escapando los datos dinámicos con el helper
    /// global de site.js.
    /// </summary>
    public class XssSourceTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;

        [Fact]
        public void SiteJs_ExponeEscapeHtmlParaLosSeisCaracteresPeligrosos()
        {
            var site = LeerJs("site.js");

            Assert.Contains("function escapeHtml(valor)", site);
            foreach (var entidad in new[] { "&amp;", "&lt;", "&gt;", "&quot;", "&#39;", "&#96;" })
            {
                Assert.Contains(entidad, site);
            }
        }

        [Fact]
        public void ScriptsDeVista_NoRedeclaranEscapeHtmlSinGuardas()
        {
            var carpeta = Path.Combine(Raiz, "AgroForm.Web", "wwwroot", "js", "views");
            var infractores = Directory.GetFiles(carpeta, "*.js")
                .Where(archivo =>
                {
                    var texto = File.ReadAllText(archivo);
                    var redefine = texto.Contains("function escapeHtml(", StringComparison.Ordinal)
                        || texto.Contains("window.escapeHtml = function", StringComparison.Ordinal);
                    var tieneGuarda = texto.Contains("typeof escapeHtml !== 'function'", StringComparison.Ordinal);

                    return redefine && !tieneGuarda;
                })
                .Select(archivo => Path.GetFileName(archivo))
                .OrderBy(nombre => nombre)
                .ToList();

            Assert.True(infractores.Count == 0,
                "Estos scripts pisan el escapeHtml global sin guarda: " + string.Join(", ", infractores));
        }

        [Fact]
        public void Campania_EscapaNombreYUbicacionEnLosTemplates()
        {
            var campania = LeerJs(Path.Combine("views", "campania.js"));

            Assert.Contains("{{campoNombre}}/g, escapeHtml(item.campo.nombre)", campania);
            Assert.Contains("{{campoUbicacion}}/g, escapeHtml(item.campo.ubicacion", campania);
            Assert.Contains("{{nombre}}/g, escapeHtml(lote.nombre)", campania);
            Assert.Contains("data-nombre=\"${escapeHtml(row.nombre)}\"", campania);
            Assert.DoesNotContain("{{campoNombre}}/g, item.campo.nombre", campania);
            Assert.DoesNotContain("{{nombre}}/g, lote.nombre", campania);
        }

        [Fact]
        public void ReporteCampos_EscapaTimelineAlertasYComparativa()
        {
            var reporte = LeerJs(Path.Combine("views", "reporteCampos.js"));

            Assert.Contains("${escapeHtml(evt.descripcion)}", reporte);
            Assert.Contains("${escapeHtml(evt.responsable)}", reporte);
            Assert.Contains("${escapeHtml(a.mensaje)}", reporte);
            Assert.Contains("${escapeHtml(a.recomendacion)}", reporte);
            Assert.Contains("${escapeHtml(p.nombre)}", reporte);
            Assert.DoesNotContain("${evt.descripcion}", reporte);
            Assert.DoesNotContain("${a.mensaje}", reporte);
        }

        [Fact]
        public void VistasCorregidas_UsanEscapeHtmlOTextoDeDataTables()
        {
            Assert.Contains("escapeHtml(ciclo.lote?.nombre || '-')", LeerJs(Path.Combine("views", "cicloCultivo.js")));
            Assert.Contains("${escapeHtml(descripcion)}", LeerJs(Path.Combine("views", "gasto.js")));
            Assert.Contains("escapeHtml(cultivo.nombre)", LeerJs(Path.Combine("views", "configuracion.js")));
            Assert.Contains("${escapeHtml(data.nombreContacto || 'N/A')}", LeerJs(Path.Combine("views", "administradorLicencias.js")));
            Assert.Contains("${escapeHtml(a.cultivo || a.Cultivo || '-')}", LeerJs(Path.Combine("views", "reporteAplicaciones.js")));
            Assert.Contains("${escapeHtml(kpi.valor)}", LeerJs(Path.Combine("views", "reporteAplicaciones.js")));
            Assert.Contains("DataTable.render.text()", LeerJs(Path.Combine("views", "campo.js")));
            Assert.Contains("DataTable.render.text()", LeerJs(Path.Combine("views", "usuario.js")));
        }

        [Fact]
        public void Vistas_ReferencianScriptsLocalesConVersionado()
        {
            // Los estáticos se sirven con max-age de un año. Sin asp-append-version
            // un navegador puede seguir ejecutando el JS viejo (con XSS) después
            // de desplegar el fix.
            var vistas = Directory.GetFiles(
                Path.Combine(Raiz, "AgroForm.Web", "Views"),
                "*.cshtml",
                SearchOption.AllDirectories);

            var infractores = new List<string>();

            foreach (var vista in vistas)
            {
                var lineas = File.ReadAllLines(vista);
                for (var i = 0; i < lineas.Length; i++)
                {
                    var linea = lineas[i];
                    if (linea.Contains("src=\"~/js/", StringComparison.Ordinal)
                        && linea.Contains(".js\"", StringComparison.Ordinal)
                        && !linea.Contains("asp-append-version=\"true\"", StringComparison.Ordinal))
                    {
                        infractores.Add($"{Path.GetFileName(vista)}:{i + 1}");
                    }
                }
            }

            Assert.True(infractores.Count == 0,
                "Scripts locales sin asp-append-version: " + string.Join(", ", infractores));
        }

        [Fact]
        public void ComponentesCompartidos_NoInterpolanDatosDeServidorEnHtml()
        {
            // Los view components del Home también reciben datos de servidor.
            // Esta guarda evita que vuelvan los sinks de HTML/template strings.
            var carpeta = Path.Combine(Raiz, "AgroForm.Web", "Views", "Shared", "Components");
            var infractores = new List<string>();

            var archivos = Directory.GetFiles(carpeta, "*.cshtml", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(
                    Path.Combine(Raiz, "AgroForm.Web", "wwwroot", "js", "components"),
                    "*.js", SearchOption.TopDirectoryOnly));

            foreach (var archivo in archivos)
            {
                var texto = File.ReadAllText(archivo);
                if (texto.Contains("data-bs-html=\"true\"", StringComparison.Ordinal))
                    infractores.Add($"{Path.GetFileName(archivo)}: data-bs-html");

                foreach (var patron in new[] { "${actividad.", "${campo.", "${lote.", "${ciclo.", "${descripcion" })
                {
                    if (texto.Contains(patron, StringComparison.Ordinal))
                        infractores.Add($"{Path.GetFileName(archivo)}: {patron}");
                }
            }

            Assert.True(infractores.Count == 0,
                "Sinks de view components sin escapar: " + string.Join(", ", infractores));
        }

        [Fact]
        public void TablaGastos_UsaTextoParaLaDescripcion()
        {
            var component = File.ReadAllText(Path.Combine(
                Raiz, "AgroForm.Web", "wwwroot", "js", "components", "tablaGastos.js"));

            Assert.Contains("text: descripcion", component);
            Assert.DoesNotContain("${descripcion}", component);
            Assert.Contains("$(\"#txtGastos\").text(totalGastos)", component);
        }

        [Fact]
        public void ActividadReciente_EscapaTipoResponsableLoteYPopover()
        {
            var component = File.ReadAllText(Path.Combine(
                Raiz, "AgroForm.Web", "wwwroot", "js", "components", "actividadReciente.js"));

            Assert.Contains("text: actividad.tipoActividad || 'Actividad'", component);
            Assert.Contains("text: actividad.responsable || 'Sin responsable'", component);
            Assert.Contains("text: actividad.lote || 'Sin lote'", component);
            Assert.Contains(".attr('data-bs-content', textoDetalle)", component);
            Assert.DoesNotContain("data-bs-html=\"true\"", component);
        }

        [Fact]
        public void VistasRazor_NoUsanDataBsHtmlNiInterpolacionDeCampos()
        {
            var vistas = Directory.GetFiles(
                Path.Combine(Raiz, "AgroForm.Web", "Views"),
                "*.cshtml",
                SearchOption.AllDirectories);

            var infractores = new List<string>();

            foreach (var vista in vistas)
            {
                var texto = File.ReadAllText(vista);
                if (texto.Contains("data-bs-html=\"true\"", StringComparison.Ordinal))
                    infractores.Add($"{Path.GetFileName(vista)}: data-bs-html");

                foreach (var patron in new[] { "${campo.", "${lote.", "${actividad.", "${ciclo." })
                {
                    if (texto.Contains(patron, StringComparison.Ordinal))
                        infractores.Add($"{Path.GetFileName(vista)}: {patron}");
                }
            }

            Assert.True(infractores.Count == 0,
                "Vistas con sinks HTML/interpolación sin escapar: " + string.Join(", ", infractores));
        }

        [Fact]
        public void ScriptsJs_NoUsanElHeaderCsrfIncorrecto()
        {
            var carpeta = Path.Combine(Raiz, "AgroForm.Web", "wwwroot", "js");
            var infractores = Directory.GetFiles(carpeta, "*.js", SearchOption.AllDirectories)
                .Where(archivo => File.ReadAllText(archivo).Contains("'RequestVerificationToken':", StringComparison.Ordinal))
                .Select(archivo => Path.GetFileName(archivo))
                .OrderBy(nombre => nombre)
                .ToList();

            Assert.True(infractores.Count == 0,
                "Scripts con header CSRF incorrecto: " + string.Join(", ", infractores));
        }

        private static string LeerJs(params string[] partes)
        {
            var ruta = Path.Combine(new[] { Raiz, "AgroForm.Web", "wwwroot", "js" }.Concat(partes).ToArray());
            Assert.True(File.Exists(ruta), "No se encontró el script esperado: " + ruta);
            return File.ReadAllText(ruta);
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
