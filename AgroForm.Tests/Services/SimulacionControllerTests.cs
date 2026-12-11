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
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class SimulacionControllerTests
    {
        private readonly Mock<IUserContext> _userContext = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ILicenciaService> _licenciaService = new();
        private readonly InMemorySession _session = new();
        private readonly SimulacionController _controller;

        public SimulacionControllerTests()
        {
            var protector = new Mock<IDataProtector>();
            protector.Setup(p => p.Protect(It.IsAny<byte[]>()))
                .Returns<byte[]>(value => value);
            protector.Setup(p => p.Unprotect(It.IsAny<byte[]>()))
                .Returns<byte[]>(value => value);

            var protectionProvider = new Mock<IDataProtectionProvider>();
            protectionProvider.Setup(p => p.CreateProtector(It.IsAny<string>()))
                .Returns(protector.Object);

            _controller = new SimulacionController(
                _userContext.Object,
                _campaniaService.Object,
                _licenciaService.Object,
                protectionProvider.Object);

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
            var provider = services.BuildServiceProvider();

            var httpContext = new DefaultHttpContext
            {
                RequestServices = provider,
                Session = _session
            };
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Super"),
                new Claim(ClaimTypes.Role, ((int)AgroForm.Model.EnumClass.Roles.SuperAdmin).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1")
            }, "AgroFormAuth"));

            _controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            _controller.Url = Mock.Of<IUrlHelper>();
        }

        [Fact]
        public async Task SimularLicencia_UsuarioNoSuperAdmin_EsRechazado()
        {
            _userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);

            var result = await _controller.SimularLicencia(2);

            var json = Assert.IsType<JsonResult>(result);
            var body = System.Text.Json.JsonSerializer.Serialize(json.Value);
            Assert.Contains("\"success\":false", body);
            _licenciaService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task SimularLicencia_SuperAdminConLicenciaValida_GuardaLaSimulacion()
        {
            _userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
            _licenciaService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 2, Activo = true }));
            _campaniaService.Setup(s => s.GetCurrentByLicencia(2))
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania { Id = 5, IdLicencia = 2 }));

            var result = await _controller.SimularLicencia(2);

            var json = Assert.IsType<JsonResult>(result);
            var body = System.Text.Json.JsonSerializer.Serialize(json.Value);
            Assert.Contains("\"success\":true", body);
            Assert.NotNull(_session.GetString("SimulacionLicenciaId"));
            Assert.NotNull(_session.GetString("SimulacionCampaniaId"));
            _userContext.Verify(u => u.SetSimulatedLicencia(2), Times.Once);
            _userContext.Verify(u => u.SetSimulatedCampania(5), Times.Once);
        }

        [Fact]
        public async Task DetenerSimulacion_LimpiaSesionYContexto()
        {
            _userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
            _session.SetString("SimulacionLicenciaId", "2");
            _session.SetString("SimulacionCampaniaId", "5");

            var result = await _controller.DetenerSimulacion();

            var json = Assert.IsType<JsonResult>(result);
            var body = System.Text.Json.JsonSerializer.Serialize(json.Value);
            Assert.Contains("\"success\":true", body);
            Assert.DoesNotContain("SimulacionLicenciaId", _session.Keys);
            Assert.DoesNotContain("SimulacionCampaniaId", _session.Keys);
            _userContext.Verify(u => u.ClearSimulation(), Times.Once);
        }

        [Fact]
        public void GetEstadoSimulacion_DebeRetornarElContextoActual()
        {
            _userContext.SetupGet(u => u.IsSimulating).Returns(true);
            _userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
            _userContext.SetupGet(u => u.IdLicencia).Returns(2);

            var result = _controller.GetEstadoSimulacion();

            var json = Assert.IsType<JsonResult>(result);
            var body = System.Text.Json.JsonSerializer.Serialize(json.Value);
            Assert.Contains("\"isSimulating\":true", body);
            Assert.Contains("\"licenciaActual\":2", body);
        }
    }
}
