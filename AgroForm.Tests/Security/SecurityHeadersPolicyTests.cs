using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class SecurityHeadersPolicyTests
    {
        [Fact]
        public void Apply_EstableceHeadersDeSeguridadYCspReportOnly()
        {
            var headers = new HeaderDictionary();

            SecurityHeadersPolicy.Apply(headers);

            Assert.Equal("nosniff", headers["X-Content-Type-Options"].ToString());
            Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
            Assert.Equal("strict-origin-when-cross-origin", headers["Referrer-Policy"].ToString());
            Assert.Contains("camera=()", headers["Permissions-Policy"].ToString());
            Assert.Equal("same-origin-allow-popups", headers["Cross-Origin-Opener-Policy"].ToString());
            var csp = headers["Content-Security-Policy-Report-Only"].ToString();
            Assert.Contains("default-src 'self'", csp);
            Assert.Contains("frame-ancestors 'none'", csp);
            Assert.Contains("object-src 'none'", csp);
        }

        [Theory]
        [InlineData("index.html")]
        [InlineData("/index.html")]
        [InlineData("manifest.json")]
        [InlineData("sw.js")]
        [InlineData("robots.txt")]
        [InlineData("sitemap.xml")]
        [InlineData("llms.txt")]
        public void CacheControlFor_ArchivosQueDebenRevalidarse_EvitaCacheLargo(string fileName)
        {
            Assert.Equal("no-cache, must-revalidate", SecurityHeadersPolicy.CacheControlFor(fileName));
        }

        [Theory]
        [InlineData("site.js")]
        [InlineData("css/site.css")]
        [InlineData("images/logo.png")]
        public void CacheControlFor_AssetsVersionados_PermiteCacheLargo(string path)
        {
            Assert.Equal("public,max-age=31536000", SecurityHeadersPolicy.CacheControlFor(path));
        }
    }
}
