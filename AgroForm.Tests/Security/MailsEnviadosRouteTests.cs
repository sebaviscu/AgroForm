using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;

namespace AgroForm.Tests.Security
{
    public class MailsEnviadosRouteTests
    {
        private static string BuscarArchivo(params string[] partes)
        {
            var actual = new DirectoryInfo(AppContext.BaseDirectory);
            while (actual != null)
            {
                var candidato = Path.Combine(new[] { actual.FullName }.Concat(partes).ToArray());
                if (File.Exists(candidato))
                    return candidato;

                actual = actual.Parent;
            }

            throw new FileNotFoundException("No se encontró el archivo esperado: " + string.Join("/", partes));
        }

        [Theory]
        [InlineData("/Administrador")]
        [InlineData("/Administrador/Index")]
        [InlineData("/Licencia")]
        [InlineData("/Access")]
        [InlineData("/MailsEnviados")]
        [InlineData("/MailsEnviados/Index")]
        [InlineData("/MailsEnviados/GetMailEnviado/1")]
        [InlineData("/Simulacion")]
        public void StartupPolicy_RutasAdminPermitidas_IncluyenMailsEnviados(string path)
        {
            Assert.True(StartupPolicy.EsRutaAdminPermitida(new PathString(path)));
        }

        [Theory]
        [InlineData("/Catalogo")]
        [InlineData("/Catalogo/GetAllDataTable")]
        [InlineData("/Catalogo/GetById/1")]
        [InlineData("/Cultivo")]
        [InlineData("/Cultivo/GetAllDataTable")]
        [InlineData("/Cultivo/GetById/1")]
        public void StartupPolicy_RutasAdminPermitidas_IncluyenCatalogoYCultivo(string path)
        {
            Assert.True(StartupPolicy.EsRutaAdminPermitida(new PathString(path)));
        }

        [Theory]
        [InlineData("/")]
        [InlineData("/Home")]
        [InlineData("/Usuario")]
        [InlineData("/MailsEnviadosOtraCosa")]
        [InlineData("/CatalogoOtraCosa")]
        [InlineData("/CultivoOtraCosa")]
        public void StartupPolicy_RutasNoAdmin_NoSePermitenComoConsolaGlobal(string path)
        {
            Assert.False(StartupPolicy.EsRutaAdminPermitida(new PathString(path)));
        }

        [Theory]
        [InlineData("/Plan/Index")]
        [InlineData("/Plan/GetAll")]
        [InlineData("/Plan/GetById/1")]
        [InlineData("/Plan/Create")]
        [InlineData("/Plan/Update")]
        [InlineData("/Plan/Deactivate")]
        [InlineData("/Plan/CambiarPlan")]
        public void StartupPolicy_RutasConsolaPlanes_SePermitenSinLicencia(string path)
        {
            Assert.True(StartupPolicy.EsRutaAdminPermitida(new PathString(path)));
        }

        [Theory]
        [InlineData("/Plan/MiPlan")]
        [InlineData("/Plan")]
        [InlineData("/PlanOtraCosa")]
        public void StartupPolicy_RutasPlanNoAdmin_NoSePermitenSinLicencia(string path)
        {
            Assert.False(StartupPolicy.EsRutaAdminPermitida(new PathString(path)));
        }

        [Fact]
        public void Program_UsaStartupPolicyParaRutasAdminYValidacionDePublicBaseUrl()
        {
            var raiz = Path.GetDirectoryName(BuscarArchivo("AgroForm.sln"))!;
            var program = File.ReadAllText(Path.Combine(raiz, "AgroForm.Web", "Program.cs"));

            Assert.Contains("StartupPolicy.EsRutaAdminPermitida(path)", program, StringComparison.Ordinal);
            Assert.Contains("context.Response.Redirect(\"/Administrador/Index\")", program, StringComparison.Ordinal);
            Assert.Contains("StartupPolicy.ValidarPublicBaseUrl(builder.Configuration[\"App:PublicBaseUrl\"])", program, StringComparison.Ordinal);
            Assert.Contains("!builder.Environment.IsDevelopment()", program, StringComparison.Ordinal);
            Assert.Contains("AddPolicy(\"registro\"", program, StringComparison.Ordinal);
            Assert.Contains("AddPolicy(\"activacion\"", program, StringComparison.Ordinal);
            Assert.Contains("AddPolicy(\"reenvio\"", program, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("app.tudominio.com")]
        [InlineData("/relativa")]
        [InlineData("http://app.tudominio.com")]
        [InlineData("ftp://app.tudominio.com")]
        public void StartupPolicy_ValidarPublicBaseUrl_InvalidaLanzaExcepcion(string? url)
        {
            Assert.Throws<InvalidOperationException>(() => StartupPolicy.ValidarPublicBaseUrl(url));
        }

        [Theory]
        [InlineData("https://app.tudominio.com")]
        [InlineData("https://app.tudominio.com/")]
        [InlineData("https://localhost:7001")]
        public void StartupPolicy_ValidarPublicBaseUrl_HttpsAbsolutaEsValida(string url)
        {
            StartupPolicy.ValidarPublicBaseUrl(url);
        }
    }
}
