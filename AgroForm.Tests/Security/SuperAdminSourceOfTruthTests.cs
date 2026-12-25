using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Tests.TestSupport;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// El rol privilegiado debe surgir de Roles.SuperAdmin, no del flag booleano
    /// histórico: un usuario con SuperAdmin=true y rol Administrador no puede
    /// saltar la validación de licencia.
    /// </summary>
    public class SuperAdminSourceOfTruthTests
    {
        private static ClaimsPrincipal Principal(string rol) => new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "1"),
            new Claim(ClaimTypes.Name, "tester"),
            new Claim(ClaimTypes.Role, rol),
            new Claim("Licencia", "1")
        }, "AgroFormAuth"));

        private static Usuario Usuario(Roles rol, bool flagSuperAdmin, int? idLicencia = 1, bool activo = true) => new()
        {
            Id = 1,
            Nombre = "Tester",
            Email = "tester@example.com",
            Activo = activo,
            Rol = rol,
            SuperAdmin = flagSuperAdmin,
            IdLicencia = idLicencia,
            EmailConfirmed = true
        };

        private static async Task<bool> ValidarAsync(Usuario usuario, Licencia licencia, ClaimsPrincipal principal)
        {
            var usuarioService = new Mock<IUsuarioService>();
            usuarioService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Usuario>.SuccessResult(usuario));

            var licenciaService = new Mock<ILicenciaService>();
            licenciaService.Setup(s => s.ObtenerParaLoginAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(licencia));

            return await UtilidadService.ValidarSesionAsync(
                principal,
                usuarioService.Object,
                licenciaService.Object,
                new AgroForm.Model.Tenancy.TenantScopeAccessor(),
                new MemoryCache(new MemoryCacheOptions()),
                Mock.Of<ILogger>());
        }

        [Fact]
        public async Task Sesion_FlagSuperAdminConRolAdministradorYLicenciaInactiva_EsRechazada()
        {
            var valido = await ValidarAsync(
                Usuario(Roles.Administrador, flagSuperAdmin: true),
                new Licencia { Id = 1, Activo = false },
                Principal(((int)Roles.Administrador).ToString()));

            Assert.False(valido);
        }

        [Fact]
        public async Task Sesion_FlagSuperAdminConRolAdministradorYLicenciaActiva_SeValidaComoAdmin()
        {
            var valido = await ValidarAsync(
                Usuario(Roles.Administrador, flagSuperAdmin: true),
                new Licencia { Id = 1, Activo = true },
                Principal(((int)Roles.Administrador).ToString()));

            Assert.True(valido);
        }

        [Fact]
        public async Task Sesion_RolSuperAdminSinFlagYSinLicencia_EsAceptada()
        {
            var valido = await ValidarAsync(
                Usuario(Roles.SuperAdmin, flagSuperAdmin: false, idLicencia: null),
                new Licencia { Id = 1, Activo = false },
                new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, "1"),
                    new Claim(ClaimTypes.Name, "tester"),
                    new Claim(ClaimTypes.Role, ((int)Roles.SuperAdmin).ToString()),
                    new Claim("Licencia", "")
                }, "AgroFormAuth")));

            Assert.True(valido);
        }

        [Fact]
        public async Task Login_FlagSuperAdminConRolAdministradorYLicenciaInactiva_EsRechazado()
        {
            var email = "flag@example.com";
            var password = "password123";
            var usuario = Usuario(Roles.Administrador, flagSuperAdmin: true, idLicencia: 1);

            var userService = new Mock<IUsuarioService>();
            userService.Setup(s => s.GetUserByEmailAsync(email)).ReturnsAsync(usuario);
            userService.Setup(s => s.ValidateUserAsync(email, password)).ReturnsAsync(true);

            var licenciaService = new Mock<ILicenciaService>();
            licenciaService.Setup(s => s.ObtenerParaLoginAsync(1))
                .ReturnsAsync(OperationResult<Licencia>.SuccessResult(new Licencia { Id = 1, Activo = false }));

            var controller = new AccessController(
                Mock.Of<ILogger<AccessController>>(),
                userService.Object,
                new Mock<ICampaniaService>().Object,
                licenciaService.Object,
                new Mock<IUserContext>().Object,
                new Mock<IWebHostEnvironment>().Object,
                new MemoryCache(new MemoryCacheOptions()),
                new AgroForm.Model.Tenancy.TenantScopeAccessor());

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { Session = new InMemorySession() }
            };

            var resultado = await controller.Login(email, password, false);

            var view = Assert.IsType<ViewResult>(resultado);
            Assert.Equal("Su licencia está deshabilitada. Contacte al administrador.", view.ViewData["Error"]);
        }
    }
}
