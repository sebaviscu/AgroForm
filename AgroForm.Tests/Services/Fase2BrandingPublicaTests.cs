using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class Fase2BrandingPublicaTests
    {
        private static readonly string Raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;

        [Theory]
        [InlineData(null, null)]
        [InlineData("", null)]
        [InlineData("   ", null)]
        [InlineData("#abc", "#AABBCC")]
        [InlineData(" #0d6efd ", "#0D6EFD")]
        [InlineData("#12345", null)]
        [InlineData("rojo", null)]
        [InlineData("#GGGGGG", null)]
        [InlineData("#0D6EFD; color:red", null)]
        public void NormalizarColorHex_AceptaSoloHexValido(string? entrada, string? esperado)
        {
            Assert.Equal(esperado, MarcaAsesorBranding.NormalizarColorHex(entrada));
        }

        [Fact]
        public void NormalizarColorHexVisual_DescartaColoresSinContrasteSuficiente()
        {
            Assert.Equal("#0D6EFD", MarcaAsesorBranding.NormalizarColorHexVisual("#0d6efd"));
            Assert.Equal("#336699", MarcaAsesorBranding.NormalizarColorHexVisual("#369"));
            Assert.Null(MarcaAsesorBranding.NormalizarColorHexVisual("#FFFFFF"));
            Assert.Null(MarcaAsesorBranding.NormalizarColorHexVisual("#FFFF00"));
            Assert.Null(MarcaAsesorBranding.NormalizarColorHexVisual("url(javascript:alert(1))"));
        }

        [Fact]
        public void NormalizarTextoPie_LimpiaControlesYLimitaLongitud()
        {
            Assert.Null(MarcaAsesorBranding.NormalizarTextoPie(null));
            Assert.Null(MarcaAsesorBranding.NormalizarTextoPie("   "));
            Assert.Equal("Pie del asesor", MarcaAsesorBranding.NormalizarTextoPie("  Pie\tdel\nasesor  "));

            var largo = new string('x', MarcaAsesorBranding.MaxTextoPie + 50);
            var limpio = MarcaAsesorBranding.NormalizarTextoPie(largo);
            Assert.NotNull(limpio);
            Assert.Equal(MarcaAsesorBranding.MaxTextoPie, limpio!.Length);
        }

        [Fact]
        public void ObtenerColorTextoContraste_EligeBlancoUOscuroSegunLuminancia()
        {
            Assert.Equal("#FFFFFF", MarcaAsesorBranding.ObtenerColorTextoContraste("#0D6EFD"));
            Assert.Equal("#1F2933", MarcaAsesorBranding.ObtenerColorTextoContraste("#20C997"));
            Assert.Equal("#FFFFFF", MarcaAsesorBranding.ObtenerColorTextoContraste("invalido"));
        }

        [Theory]
        [InlineData("Portal", "Ver.cshtml")]
        [InlineData("ReporteCompartido", "Ver.cshtml")]
        public void VistasPublicas_ValidanMarcaEnServidorYNoUsanHtmlRawNiHandlersInline(string carpeta, string archivo)
        {
            var ruta = Path.Combine(Raiz, "AgroForm.Web", "Views", carpeta, archivo);
            var contenido = File.ReadAllText(ruta);

            Assert.Contains("MarcaAsesorBranding.NormalizarColorHexVisual", contenido);
            Assert.Contains("MarcaAsesorBranding.NormalizarTextoPie", contenido);
            Assert.Contains("rc-brand", contenido);
            Assert.DoesNotContain("@Html.Raw", contenido);
            Assert.False(Regex.IsMatch(contenido, @"<script\b", RegexOptions.IgnoreCase));
            Assert.False(Regex.IsMatch(contenido, @"\son[a-z]+\s*=\s*[""']", RegexOptions.IgnoreCase));
        }

        [Fact]
        public void LandingCss_DefineVariablesDeMarcaConFallbackRindeCampo()
        {
            var css = File.ReadAllText(Path.Combine(Raiz, "AgroForm.Web", "wwwroot", "css", "landing.css"));

            Assert.Contains(".rc-brand", css);
            Assert.Contains("--rc-brand-primary: var(--rc-primary)", css);
            Assert.Contains("--rc-brand-secondary: var(--rc-primary)", css);
            Assert.Contains("--rc-brand-primary-contrast", css);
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
