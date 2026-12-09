using AgroForm.Model;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// La simulación de licencia vive en sesión y solo puede aplicarse a un
    /// SuperAdmin. Un usuario normal que herede la sesión no debe ver otra
    /// licencia ni conservar las claves de simulación.
    /// </summary>
    public class UserContextSimulationTests
    {
        private sealed class TestSession : ISession
        {
            private readonly Dictionary<string, byte[]> _valores = new();

            public bool IsAvailable => true;
            public string Id => "test-session";
            public IEnumerable<string> Keys => _valores.Keys;

            public void Clear() => _valores.Clear();
            public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
            public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
            public void Remove(string key) => _valores.Remove(key);
            public void Set(string key, byte[] value) => _valores[key] = value;
            public bool TryGetValue(string key, out byte[] value) => _valores.TryGetValue(key, out value!);
        }

        private sealed class TestSessionFeature : ISessionFeature
        {
            public ISession Session { get; set; } = null!;
        }

        private static (UserContext Context, TestSession Session) Crear(
            Roles rol,
            int idLicencia,
            string? licenciaSimulada = null)
        {
            var session = new TestSession();

            var httpContext = new DefaultHttpContext();
            httpContext.User = new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(
                    new[]
                    {
                        new System.Security.Claims.Claim(
                            System.Security.Claims.ClaimTypes.NameIdentifier, "1"),
                        new System.Security.Claims.Claim(
                            System.Security.Claims.ClaimTypes.Name, "tester"),
                        new System.Security.Claims.Claim(
                            System.Security.Claims.ClaimTypes.Role, ((int)rol).ToString()),
                        new System.Security.Claims.Claim("Licencia", idLicencia.ToString()),
                        new System.Security.Claims.Claim("Campania", "1")
                    },
                    "AgroFormAuth"));

            httpContext.Features.Set<ISessionFeature>(new TestSessionFeature { Session = session });

            var accessor = new MockHttpContextAccessor(httpContext);
            var provider = DataProtectionProvider.Create(
                new DirectoryInfo(Path.Combine(Path.GetTempPath(), "agroform-dp-" + Guid.NewGuid())));

            if (licenciaSimulada != null)
            {
                var protector = provider.CreateProtector("AgroForm.Simulation");
                session.SetString("SimulacionLicenciaId", protector.Protect(licenciaSimulada));
            }

            return (new UserContext(accessor, provider), session);
        }

        private sealed class MockHttpContextAccessor : IHttpContextAccessor
        {
            public MockHttpContextAccessor(HttpContext context) => HttpContext = context;
            public HttpContext? HttpContext { get; set; }
        }

        [Fact]
        public void UsuarioNormal_NoHeredaLaSimulacionDeLaSesion()
        {
            var (contexto, session) = Crear(Roles.Operador, idLicencia: 1, licenciaSimulada: "2");

            Assert.Equal(1, contexto.IdLicencia);
            Assert.DoesNotContain("SimulacionLicenciaId", session.Keys);
            Assert.DoesNotContain("SimulacionCampaniaId", session.Keys);
        }

        [Fact]
        public void SuperAdmin_SiAplicarLaSimulacionDeLaSesion()
        {
            var (contexto, _) = Crear(Roles.SuperAdmin, idLicencia: 1, licenciaSimulada: "2");

            Assert.Equal(2, contexto.IdLicencia);
            Assert.True(contexto.IsSimulating);
        }

        [Fact]
        public void SetCampaniaActiva_UsaLaSesionComoFuente()
        {
            var (contexto, session) = Crear(Roles.Operador, idLicencia: 1);

            contexto.SetCampaniaActiva(7);

            Assert.Equal(7, contexto.IdCampaña);
            Assert.Contains("CampaniaActiva", session.Keys);

            contexto.SetCampaniaActiva(null);

            Assert.DoesNotContain("CampaniaActiva", session.Keys);
            Assert.Equal(1, contexto.IdCampaña);
        }

        [Fact]
        public void ClearSimulation_LimpiaLaSesion()
        {
            var (contexto, session) = Crear(Roles.SuperAdmin, idLicencia: 1, licenciaSimulada: "2");

            contexto.ClearSimulation();

            Assert.Empty(session.Keys);
            Assert.False(contexto.IsSimulating);
        }
    }
}
