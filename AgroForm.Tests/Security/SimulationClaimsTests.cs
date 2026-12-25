using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Tests.TestSupport;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// La simulación de SuperAdmin debe guardar siempre el estado original
    /// (incluido el caso sin licencia/campaña) y, al detenerse, restaurar o
    /// eliminar los claims Licencia/Campania sin dejar valores simulados.
    /// </summary>
    public class SimulationClaimsTests
    {
        private sealed class Escenario
        {
            public Mock<IUserContext> UserContext { get; } = new();
            public Mock<ICampaniaService> CampaniaService { get; } = new();
            public Mock<ILicenciaService> LicenciaService { get; } = new();
            public AgroForm.Model.Tenancy.TenantScopeAccessor TenantAccessor { get; } = new();
            public InMemorySession Session { get; } = new();
            public DefaultHttpContext HttpContext { get; }
            public SimulacionController Controller { get; }

            public Escenario(Roles rol, bool superAdmin, params (string Type, string Value)[] claims)
            {
                var claimsList = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, "1"),
                    new(ClaimTypes.Name, "Super"),
                    new(ClaimTypes.Role, ((int)rol).ToString())
                };
                foreach (var (type, value) in claims)
                    claimsList.Add(new Claim(type, value));

                var protector = new Mock<IDataProtector>();
                protector
                    .Setup(p => p.Protect(It.IsAny<byte[]>()))
                    .Returns<byte[]>(value =>
                        Encoding.UTF8.GetBytes("enc:" + Encoding.UTF8.GetString(value)));
                protector
                    .Setup(p => p.Unprotect(It.IsAny<byte[]>()))
                    .Returns<byte[]>(value =>
                    {
                        var texto = Encoding.UTF8.GetString(value);
                        if (!texto.StartsWith("enc:", StringComparison.Ordinal))
                            throw new CryptographicException("Valor protegido inválido");
                        return Encoding.UTF8.GetBytes(texto.Substring(4));
                    });

                var provider = new Mock<IDataProtectionProvider>();
                provider
                    .Setup(p => p.CreateProtector(It.IsAny<string>()))
                    .Returns(protector.Object);

                var authService = new Mock<IAuthenticationService>();
                authService
                    .Setup(a => a.SignInAsync(
                        It.IsAny<HttpContext>(),
                        It.IsAny<string>(),
                        It.IsAny<ClaimsPrincipal>(),
                        It.IsAny<AuthenticationProperties>()))
                    .Returns(Task.CompletedTask);

                var services = new ServiceCollection();
                services.AddSingleton(authService.Object);

                var session = Session;
                var httpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                    Session = session,
                    User = new ClaimsPrincipal(new ClaimsIdentity(claimsList, "AgroFormAuth"))
                };
                HttpContext = httpContext;

                UserContext.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);

                Controller = new SimulacionController(
                    UserContext.Object,
                    CampaniaService.Object,
                    LicenciaService.Object,
                    provider.Object,
                    TenantAccessor)
                {
                    ControllerContext = new ControllerContext { HttpContext = httpContext },
                    Url = Mock.Of<IUrlHelper>()
                };
            }

            public void ConfigurarLicencia(int licenciaId, int? campaniaId)
            {
                LicenciaService
                    .Setup(s => s.GetByIdAsync(licenciaId))
                    .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = licenciaId, Activo = true }));

                if (campaniaId.HasValue)
                {
                    var idCampania = campaniaId.Value;
                    CampaniaService
                        .Setup(s => s.GetCurrentByLicencia(licenciaId))
                        .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania { Id = idCampania, IdLicencia = licenciaId }));
                }
                else
                {
                    CampaniaService
                        .Setup(s => s.GetCurrentByLicencia(licenciaId))
                        .ReturnsAsync(OperationResult<Campania>.Failure("Sin campaña", "NOT_FOUND"));
                }
            }
        }

        private static string? LeerClaim(DefaultHttpContext httpContext, string claimType) =>
            httpContext.User.FindFirst(claimType)?.Value;

        private static void AssertJsonSuccess(IActionResult result, bool success)
        {
            var json = Assert.IsType<JsonResult>(result);
            var body = JsonSerializer.Serialize(json.Value);
            Assert.Contains($"\"success\":{(success ? "true" : "false")}", body);
        }

        [Fact]
        public async Task SuperAdminSinLicencia_SimulaYDetiene_EliminaClaimsSimulados()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.ConfigurarLicencia(2, 5);

            var simular = await escenario.Controller.SimularLicencia(2);

            AssertJsonSuccess(simular, true);
            Assert.Equal("2", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("5", LeerClaim(escenario.HttpContext, "Campania"));
            Assert.NotNull(escenario.Session.GetString("SimulacionOriginalGuardada"));

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Null(LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "Campania"));
            Assert.DoesNotContain("SimulacionLicenciaId", escenario.Session.Keys);
            Assert.DoesNotContain("SimulacionCampaniaId", escenario.Session.Keys);
            Assert.DoesNotContain("SimulacionOriginalGuardada", escenario.Session.Keys);
            escenario.UserContext.Verify(u => u.ClearSimulation(), Times.Once);
        }

        [Fact]
        public async Task SegundaSimulacionSobreLaPrimera_DetenerRestauraOriginal()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));
            escenario.ConfigurarLicencia(2, 5);
            escenario.ConfigurarLicencia(3, 7);

            var primera = await escenario.Controller.SimularLicencia(2);
            AssertJsonSuccess(primera, true);
            Assert.Equal("2", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("5", LeerClaim(escenario.HttpContext, "Campania"));

            var segunda = await escenario.Controller.SimularLicencia(3);
            AssertJsonSuccess(segunda, true);
            Assert.Equal("3", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("7", LeerClaim(escenario.HttpContext, "Campania"));

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
        }

        [Fact]
        public async Task DetenerSimulacion_SinSimulacionPrevia_NoBorraClaimsPropios()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
            escenario.UserContext.Verify(u => u.ClearSimulation(), Times.Once);
        }

        [Fact]
        public async Task DetenerSimulacion_EstadoLegacySinOriginal_EliminaClaims()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "2"),
                ("Campania", "5"));
            escenario.Session.SetString("SimulacionLicenciaId", "estado-legacy");
            escenario.Session.SetString("SimulacionCampaniaId", "estado-legacy");
            escenario.UserContext.SetupGet(u => u.IsSimulating).Returns(true);

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Null(LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "Campania"));
            Assert.DoesNotContain("SimulacionLicenciaId", escenario.Session.Keys);
            Assert.DoesNotContain("SimulacionCampaniaId", escenario.Session.Keys);
        }

        [Fact]
        public async Task SimularLicencia_CambiarALicenciaSinCampania_LimpiaCampaniaAnterior()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));
            escenario.ConfigurarLicencia(2, 5);
            escenario.ConfigurarLicencia(3, campaniaId: null);

            AssertJsonSuccess(await escenario.Controller.SimularLicencia(2), true);
            Assert.Equal("2", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("5", LeerClaim(escenario.HttpContext, "Campania"));

            AssertJsonSuccess(await escenario.Controller.SimularLicencia(3), true);
            Assert.Equal("3", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "Campania"));
            Assert.DoesNotContain("SimulacionCampaniaId", escenario.Session.Keys);
        }

        [Fact]
        public async Task SimularLicencia_SinCampania_EliminaClaimYDetenerRestauraOriginal()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));
            escenario.ConfigurarLicencia(2, campaniaId: null);

            var simular = await escenario.Controller.SimularLicencia(2);

            AssertJsonSuccess(simular, true);
            Assert.Equal("2", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "Campania"));
            Assert.DoesNotContain("SimulacionCampaniaId", escenario.Session.Keys);

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
        }

        [Fact]
        public async Task SimularLicencia_NoSuperAdmin_EsRechazado()
        {
            var escenario = new Escenario(
                Roles.Administrador,
                superAdmin: false,
                ("Licencia", "1"),
                ("Campania", "1"));

            var result = await escenario.Controller.SimularLicencia(2);

            AssertJsonSuccess(result, false);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
            escenario.LicenciaService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task DetenerSimulacion_NoSuperAdmin_EsRechazado()
        {
            var escenario = new Escenario(
                Roles.Administrador,
                superAdmin: false,
                ("Licencia", "1"),
                ("Campania", "1"));

            var result = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(result, false);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
            escenario.UserContext.Verify(u => u.ClearSimulation(), Times.Never);
        }

        [Fact]
        public async Task SimularLicencia_LicenciaInexistente_DevuelveError()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.LicenciaService
                .Setup(s => s.GetByIdAsync(99))
                .ReturnsAsync(OperationResult<Licencia>.Failure("No existe", "NOT_FOUND"));

            var result = await escenario.Controller.SimularLicencia(99);

            AssertJsonSuccess(result, false);
            Assert.Null(escenario.Session.GetString("SimulacionOriginalGuardada"));
            escenario.CampaniaService.Verify(s => s.GetCurrentByLicencia(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task SimularLicencia_SinAutenticacion_LlegaAlCatchYDevuelveError()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.ConfigurarLicencia(2, 5);
            escenario.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

            var result = await escenario.Controller.SimularLicencia(2);

            AssertJsonSuccess(result, false);
            Assert.Contains("error al simular", JsonSerializer.Serialize(Assert.IsType<JsonResult>(result).Value));
        }

        [Fact]
        public async Task SimularLicencia_ExcepcionDeNegocio_DevuelveJsonDeError()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.ConfigurarLicencia(2, 5);
            escenario.UserContext
                .Setup(u => u.SetSimulatedLicencia(It.IsAny<int?>()))
                .Throws(new InvalidOperationException("falla de negocio"));

            var result = await escenario.Controller.SimularLicencia(2);

            AssertJsonSuccess(result, false);
            Assert.Contains("error al simular", JsonSerializer.Serialize(Assert.IsType<JsonResult>(result).Value));
        }

        [Fact]
        public async Task SimularLicencia_AccessViolation_SeRepropaga()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.UserContext
                .SetupGet(u => u.IsSuperAdmin)
                .Throws(new AccessViolationException("denegado"));

            await Assert.ThrowsAsync<AccessViolationException>(() => escenario.Controller.SimularLicencia(2));
        }

        [Fact]
        public async Task DetenerSimulacion_ExcepcionDeNegocio_DevuelveJsonDeError()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.UserContext
                .Setup(u => u.ClearSimulation())
                .Throws(new InvalidOperationException("falla de negocio"));

            var result = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(result, false);
            Assert.Contains("error al detener la simulaci", JsonSerializer.Serialize(Assert.IsType<JsonResult>(result).Value));
        }

        [Fact]
        public async Task DetenerSimulacion_AccessViolation_SeRepropaga()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.UserContext
                .SetupGet(u => u.IsSuperAdmin)
                .Throws(new AccessViolationException("denegado"));

            await Assert.ThrowsAsync<AccessViolationException>(() => escenario.Controller.DetenerSimulacion());
        }

        [Fact]
        public async Task DetenerSimulacion_OriginalCorrupto_EliminaClaimsSimulados()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "2"),
                ("Campania", "5"));
            escenario.Session.SetString("SimulacionOriginalGuardada", "1");
            escenario.Session.SetString("SimulacionOriginalLicenciaId", "valor-corrupto");
            escenario.Session.SetString("SimulacionOriginalCampaniaId", "valor-corrupto");

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Null(LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "Campania"));
        }

        [Fact]
        public void GetEstadoSimulacion_Excepcion_DevuelveJsonDeError()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.UserContext
                .SetupGet(u => u.IsSimulating)
                .Throws(new InvalidOperationException("falla"));

            var result = escenario.Controller.GetEstadoSimulacion();

            AssertJsonSuccess(result, false);
            Assert.Contains("error al obtener el estado", JsonSerializer.Serialize(Assert.IsType<JsonResult>(result).Value));
        }

        [Fact]
        public void GetEstadoSimulacion_AccessViolation_SeRepropaga()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.UserContext
                .SetupGet(u => u.IsSimulating)
                .Throws(new AccessViolationException("denegado"));

            Assert.Throws<AccessViolationException>(() => escenario.Controller.GetEstadoSimulacion());
        }

        [Fact]
        public async Task Simulacion_MarcadorResidualEnSesion_NoPierdeClaimsOriginales()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));
            escenario.Session.SetString("SimulacionOriginalGuardada", "1");
            escenario.ConfigurarLicencia(2, 5);

            var simular = await escenario.Controller.SimularLicencia(2);

            AssertJsonSuccess(simular, true);
            Assert.Equal("2", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "SimulacionOriginalLicencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "SimulacionOriginalCampania"));

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
            Assert.Null(LeerClaim(escenario.HttpContext, "SimulacionActiva"));
        }

        [Fact]
        public async Task DetenerSimulacion_SoloMarcadorResidual_ConservaClaimsYLoLimpia()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));
            escenario.Session.SetString("SimulacionOriginalGuardada", "1");

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
            Assert.DoesNotContain("SimulacionOriginalGuardada", escenario.Session.Keys);
        }

        [Fact]
        public async Task Simulacion_PerdidaDeSesion_RestauraOriginalesDesdeCookie()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));
            escenario.ConfigurarLicencia(2, 5);

            AssertJsonSuccess(await escenario.Controller.SimularLicencia(2), true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "SimulacionActiva"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "SimulacionOriginalLicencia"));

            // Se pierde la sesión (reinicio/expiración) pero la cookie conserva
            // la marca de simulación y los originales.
            escenario.Session.Clear();

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
            Assert.Null(LeerClaim(escenario.HttpContext, "SimulacionActiva"));
            Assert.Null(LeerClaim(escenario.HttpContext, "SimulacionOriginalLicencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "SimulacionOriginalCampania"));
        }

        [Fact]
        public async Task Simulacion_PerdidaDeSesionConOriginalVacio_EliminaClaimsSimulados()
        {
            var escenario = new Escenario(Roles.SuperAdmin, superAdmin: true);
            escenario.ConfigurarLicencia(2, 5);

            AssertJsonSuccess(await escenario.Controller.SimularLicencia(2), true);
            Assert.Equal("2", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "SimulacionOriginalLicencia"));

            escenario.Session.Clear();

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Null(LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Null(LeerClaim(escenario.HttpContext, "Campania"));
            Assert.Null(LeerClaim(escenario.HttpContext, "SimulacionActiva"));
        }

        [Fact]
        public async Task Simulacion_SegundaSobreSesionPerdida_PreservaOriginalDeCookie()
        {
            var escenario = new Escenario(
                Roles.SuperAdmin,
                superAdmin: true,
                ("Licencia", "1"),
                ("Campania", "1"));
            escenario.ConfigurarLicencia(2, 5);
            escenario.ConfigurarLicencia(3, 7);

            AssertJsonSuccess(await escenario.Controller.SimularLicencia(2), true);
            escenario.Session.Clear();
            AssertJsonSuccess(await escenario.Controller.SimularLicencia(3), true);
            Assert.Equal("3", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "SimulacionOriginalLicencia"));

            var detener = await escenario.Controller.DetenerSimulacion();

            AssertJsonSuccess(detener, true);
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Licencia"));
            Assert.Equal("1", LeerClaim(escenario.HttpContext, "Campania"));
        }
    }
}
