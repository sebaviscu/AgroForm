using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Guardas estáticas de T1.6 (XSS residual en front-end): verifican que
    /// layout.js no vuelva a interpolar datos del servidor en HTML ni a pasar
    /// mensajes del servidor crudos a toastr, y que el serializador JSON de
    /// System.Text.Json escape payloads de cierre de script.
    /// </summary>
    public class FrontendSecurityTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;

        [Fact]
        public void LayoutJs_NoInterpolaNombreDeMonedaCrudoEnHtml()
        {
            var layout = LeerJs("layout.js");

            Assert.DoesNotContain("${moneda.nombre}", layout);
            Assert.DoesNotMatch(
                new Regex(@"\.append\(\s*`[^`]*moneda\.", RegexOptions.Singleline),
                layout);

            // La opción debe construirse con DOM/jQuery (.text) o con escapeHtml.
            var usaDomSeguro = Regex.IsMatch(
                layout,
                @"\$\(['""]<option>['""]\)\s*\.val\(moneda\.id\)\s*\.text\(moneda\.nombre\)");
            var usaEscape = layout.Contains("escapeHtml(moneda.nombre)", StringComparison.Ordinal);

            Assert.True(usaDomSeguro || usaEscape,
                "layout.js debe construir la opción de moneda con DOM seguro o escapeHtml(moneda.nombre).");
        }

        [Fact]
        public void LayoutJs_MensajesDelServidorUsanHelperQueEscapaHtml()
        {
            var layout = LeerJs("layout.js");

            Assert.DoesNotMatch(
                new Regex(@"toastr\.(?:success|error|info|warning)\(\s*response\.message"),
                layout);
            Assert.DoesNotMatch(
                new Regex(@"toastr\.(?:success|error|info|warning)\([^\r\n;]*responseJSON"),
                layout);

            Assert.Contains("mostrarMensaje(response.message, 'success')", layout);
            Assert.Contains("mostrarMensaje(response.message, 'error')", layout);
            Assert.Contains("mostrarMensaje('Error al detener simulación: '", layout);
        }

        [Fact]
        public void JsonSerializer_EscapaPayloadDeCierreDeScript()
        {
            const string payload = "</script><script>alert(1)</script>";

            var json = JsonSerializer.Serialize(payload);

            Assert.Contains("\\u003C", json);
            Assert.Contains("\\u003E", json);
            Assert.DoesNotContain("</script>", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<script>", json, StringComparison.OrdinalIgnoreCase);

            var jsonObjeto = JsonSerializer.Serialize(new { nombre = payload });
            Assert.DoesNotContain("</script>", jsonObjeto, StringComparison.OrdinalIgnoreCase);
        }

        private static string LeerJs(string archivo)
        {
            var ruta = Path.Combine(Raiz, "AgroForm.Web", "wwwroot", "js", archivo);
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
