using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class OfflineIdentityCookieTests
    {
        [Fact]
        public void Escribir_ContextoNulo_NoLanza()
        {
            OfflineIdentityCookie.Escribir(null, 1, 2, 3);
            OfflineIdentityCookie.Eliminar(null);
        }

        [Fact]
        public void Escribir_ConIdentidadValida_AgregaCookieNoHttpOnly()
        {
            var context = new DefaultHttpContext();

            OfflineIdentityCookie.Escribir(context, 1, 2, 3);

            var setCookie = context.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=1.2.3", setCookie);
            Assert.DoesNotContain("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=lax", setCookie, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData(null, 2, 3)]
        [InlineData(1, null, 3)]
        [InlineData(1, 2, null)]
        [InlineData(0, 2, 3)]
        [InlineData(1, -1, 3)]
        [InlineData(1, 2, 0)]
        public void Escribir_ConIdentidadIncompleta_EliminaCookie(int? idLicencia, int? idUsuario, int? idCampania)
        {
            var context = new DefaultHttpContext();

            OfflineIdentityCookie.Escribir(context, idLicencia, idUsuario, idCampania);

            var setCookie = context.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=", setCookie);
            Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void EscribirDesdeUsuario_ContextoNulo_NoLanza()
        {
            OfflineIdentityCookie.EscribirDesdeUsuario(null, new ClaimsPrincipal());
        }

        [Fact]
        public void EscribirDesdeUsuario_UsuarioNulo_EliminaCookie()
        {
            var context = new DefaultHttpContext();

            OfflineIdentityCookie.EscribirDesdeUsuario(context, null);

            var setCookie = context.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=", setCookie);
            Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void EscribirDesdeUsuario_ConClaimsValidos_EscribeCookie()
        {
            var context = new DefaultHttpContext();
            var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "8"),
                new Claim("Licencia", "9"),
                new Claim("Campania", "7")
            }, "Test"));

            OfflineIdentityCookie.EscribirDesdeUsuario(context, user);

            var setCookie = context.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=9.8.7", setCookie);
        }

        [Fact]
        public void EscribirDesdeUsuario_ConClaimsInvalidos_EliminaCookie()
        {
            var context = new DefaultHttpContext();
            var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "x"),
                new Claim("Licencia", "0"),
                new Claim("Campania", "7")
            }, "Test"));

            OfflineIdentityCookie.EscribirDesdeUsuario(context, user);

            var setCookie = context.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=", setCookie);
            Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void EscribirDesdeUsuario_SinClaims_EliminaCookie()
        {
            var context = new DefaultHttpContext();
            var user = new ClaimsPrincipal(new ClaimsIdentity());

            OfflineIdentityCookie.EscribirDesdeUsuario(context, user);

            var setCookie = context.Response.Headers.SetCookie.ToString();
            Assert.Contains("rindecampo_offline_identity=", setCookie);
            Assert.Contains("expires=Thu, 01 Jan 1970", setCookie, StringComparison.OrdinalIgnoreCase);
        }
    }
}
