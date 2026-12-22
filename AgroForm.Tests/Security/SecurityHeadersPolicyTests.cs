using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class SecurityHeadersPolicyTests
    {
        [Fact]
        public void Apply_EstableceHeadersDeSeguridadYCspEnforcement()
        {
            var headers = new HeaderDictionary();

            SecurityHeadersPolicy.Apply(headers);

            Assert.Equal("nosniff", headers["X-Content-Type-Options"].ToString());
            Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
            Assert.Equal("strict-origin-when-cross-origin", headers["Referrer-Policy"].ToString());
            Assert.Contains("camera=()", headers["Permissions-Policy"].ToString());
            Assert.Contains("geolocation=(self)", headers["Permissions-Policy"].ToString());
            Assert.Equal("same-origin-allow-popups", headers["Cross-Origin-Opener-Policy"].ToString());

            Assert.False(headers.ContainsKey("Content-Security-Policy-Report-Only"));
            var csp = headers["Content-Security-Policy"].ToString();
            Assert.Equal(SecurityHeadersPolicy.ContentSecurityPolicy, csp);

            var directivas = csp
                .Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim())
                .ToList();

            string Directiva(string nombre) =>
                directivas.SingleOrDefault(d =>
                    d.StartsWith(nombre + " ", StringComparison.Ordinal));

            Assert.Equal("default-src 'self'", Directiva("default-src"));
            Assert.Equal("base-uri 'self'", Directiva("base-uri"));
            Assert.Equal("form-action 'self'", Directiva("form-action"));
            Assert.Equal("frame-ancestors 'none'", Directiva("frame-ancestors"));
            Assert.Equal("object-src 'none'", Directiva("object-src"));
            Assert.Equal("script-src 'self'", Directiva("script-src"));
            Assert.Equal("script-src-attr 'none'", Directiva("script-src-attr"));
            Assert.Equal("style-src 'self' 'unsafe-inline'", Directiva("style-src"));
            Assert.Equal("font-src 'self' data:", Directiva("font-src"));

            var scriptSrc = Directiva("script-src")!;
            Assert.DoesNotContain("'unsafe-inline'", scriptSrc);
            Assert.DoesNotContain("'unsafe-eval'", scriptSrc);
            Assert.DoesNotContain("http", scriptSrc);

            var imgSrc = Directiva("img-src")!;
            Assert.Contains("https://server.arcgisonline.com", imgSrc);
            Assert.Contains("https://*.tile.openstreetmap.org", imgSrc);
            Assert.Contains("https://mt0.google.com", imgSrc);
            Assert.Contains("https://mt3.google.com", imgSrc);
            Assert.DoesNotContain("img-src 'self' data: blob: https:;", csp);

            Assert.DoesNotContain("cdn.jsdelivr.net", csp);
            Assert.DoesNotContain("unpkg.com", csp);
            Assert.DoesNotContain("cdnjs.cloudflare.com", csp);
            Assert.DoesNotContain("code.jquery.com", csp);
            Assert.DoesNotContain("cdn.datatables.net", csp);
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
