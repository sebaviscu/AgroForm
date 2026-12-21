using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// La simulación debe limpiarse completa (incluido el marcador de estado
    /// original) y sobrevivir a la pérdida de sesión mediante la marca de la
    /// cookie, para que DetenerSimulacion pueda restaurar los claims reales.
    /// </summary>
    public class UserContextSimulationResilienceTests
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

        private sealed class MockHttpContextAccessor : IHttpContextAccessor
        {
            public MockHttpContextAccessor(HttpContext context) => HttpContext = context;
            public HttpContext? HttpContext { get; set; }
        }

        private static (UserContext Context, TestSession Session) Crear(
            Roles rol,
            int? idLicencia,
            params (string Type, string Value)[] claimsExtra)
        {
            var session = new TestSession();
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester"),
                new(ClaimTypes.Role, ((int)rol).ToString())
            };
            if (idLicencia.HasValue)
                claims.Add(new Claim("Licencia", idLicencia.Value.ToString()));
            foreach (var (type, value) in claimsExtra)
                claims.Add(new Claim(type, value));

            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));
            httpContext.Features.Set<ISessionFeature>(new TestSessionFeature { Session = session });

            var protector = new Mock<IDataProtector>();
            protector.Setup(p => p.Protect(It.IsAny<byte[]>())).Returns<byte[]>(bytes => bytes);
            protector.Setup(p => p.Unprotect(It.IsAny<byte[]>())).Returns<byte[]>(bytes => bytes);
            var provider = new Mock<IDataProtectionProvider>();
            provider.Setup(p => p.CreateProtector(It.IsAny<string>())).Returns(protector.Object);

            return (new UserContext(new MockHttpContextAccessor(httpContext), provider.Object), session);
        }

        [Fact]
        public void ClearSimulation_EliminaMarcadorYOriginalesDeSesion()
        {
            var (contexto, session) = Crear(Roles.SuperAdmin, idLicencia: 1);
            session.SetString("SimulacionLicenciaId", "2");
            session.SetString("SimulacionCampaniaId", "5");
            session.SetString("SimulacionOriginalLicenciaId", "1");
            session.SetString("SimulacionOriginalCampaniaId", "1");
            session.SetString("SimulacionOriginalGuardada", "1");

            contexto.ClearSimulation();

            Assert.Empty(session.Keys);
            Assert.False(contexto.IsSimulating);
        }

        [Fact]
        public void UsuarioNormal_LimpiaMarcadorYOriginalesDeSesion()
        {
            var (contexto, session) = Crear(Roles.Operador, idLicencia: 1);
            session.SetString("SimulacionLicenciaId", "2");
            session.SetString("SimulacionCampaniaId", "5");
            session.SetString("SimulacionOriginalLicenciaId", "1");
            session.SetString("SimulacionOriginalCampaniaId", "1");
            session.SetString("SimulacionOriginalGuardada", "1");

            Assert.Equal(1, contexto.IdLicencia);
            Assert.False(contexto.IsSimulating);
            Assert.Empty(session.Keys);
        }

        [Fact]
        public void SuperAdmin_SinSesion_UsaCookieDeSimulacionComoRespaldo()
        {
            var (contexto, session) = Crear(
                Roles.SuperAdmin,
                idLicencia: 2,
                ("Campania", "5"),
                (UserContext.SimulacionActivaClaimType, "1"),
                ("SimulacionOriginalLicencia", "1"));

            Assert.Empty(session.Keys);
            Assert.True(contexto.IsSimulating);
            Assert.Equal(2, contexto.IdLicencia);
            Assert.Equal(5, contexto.IdCampaña);
        }
    }
}
