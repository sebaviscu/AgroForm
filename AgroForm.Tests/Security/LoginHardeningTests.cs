using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Tests.Services;
using AgroForm.Tests.TestSupport;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Endurecimiento de login: política de longitud de contraseña, costo
    /// comparable para emails inexistentes, comparación en tiempo constante
    /// del fallback HMAC legacy y orden de validación en AccessController.
    /// </summary>
    public class LoginHardeningTests : ServiceTestBase
    {
        private readonly IUsuarioService _usuarioService;

        public LoginHardeningTests()
        {
            _usuarioService = GetService<IUsuarioService>();
        }

        [Fact]
        public void HashPassword_AceptaLimitesMinimoYMaximo()
        {
            var minimo = new string('a', UsuarioService.MinPasswordLength);
            var maximo = new string('a', UsuarioService.MaxPasswordLength);

            Assert.False(string.IsNullOrWhiteSpace(UsuarioService.HashPassword(minimo)));
            Assert.False(string.IsNullOrWhiteSpace(UsuarioService.HashPassword(maximo)));
        }

        [Fact]
        public void HashPassword_RechazaVaciaCortaYExcesiva()
        {
            Assert.Throws<ArgumentException>(() => UsuarioService.HashPassword(""));
            Assert.Throws<ArgumentException>(() => UsuarioService.HashPassword("   "));
            Assert.Throws<ArgumentException>(() => UsuarioService.HashPassword(new string('a', UsuarioService.MinPasswordLength - 1)));
            Assert.Throws<ArgumentException>(() => UsuarioService.HashPassword(new string('a', UsuarioService.MaxPasswordLength + 1)));
        }

        [Fact]
        public async Task ValidateUserAsync_UsuarioInexistente_DevuelveFalseSinCrearUsuarios()
        {
            Assert.False(await _usuarioService.ValidateUserAsync("nadie@example.com", "Password123!"));
            Assert.Empty(DbContext.Usuarios);
        }

        [Fact]
        public async Task ValidateUserAsync_PasswordExcesiva_DevuelveFalseParaExistentesEInexistentes()
        {
            var usuario = CrearUsuario("limite@example.com", UsuarioService.HashPassword("Password123!"));
            await AddTestDataAsync(usuario);

            var excesiva = new string('x', UsuarioService.MaxPasswordLength + 1);

            Assert.False(await _usuarioService.ValidateUserAsync("limite@example.com", excesiva));
            Assert.False(await _usuarioService.ValidateUserAsync("nadie@example.com", excesiva));
        }

        [Fact]
        public async Task ValidateUserAsync_LegacyHmacCorrecto_RehashYDevuelveTrue()
        {
            var salt = Encoding.UTF8.GetBytes("salt-legacy-de-prueba");
            string legacyHash;
            using (var hmac = new HMACSHA512(salt))
            {
                legacyHash = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes("PasswordLegacy!")));
            }

            var usuario = CrearUsuario("legacy@example.com", legacyHash);
            usuario.PasswordSalt = salt;
            await AddTestDataAsync(usuario);

            Assert.True(await _usuarioService.ValidateUserAsync("legacy@example.com", "PasswordLegacy!"));

            DbContext.ChangeTracker.Clear();
            var actualizado = await _usuarioService.GetUserByEmailAsync("legacy@example.com");
            Assert.NotNull(actualizado);
            Assert.Empty(actualizado!.PasswordSalt);
            Assert.NotEqual(legacyHash, actualizado.PasswordHash);
            Assert.True(await _usuarioService.ValidateUserAsync("legacy@example.com", "PasswordLegacy!"));
        }

        [Fact]
        public async Task ValidateUserAsync_LegacyHmacIncorrecto_DevuelveFalseYNoRehash()
        {
            var salt = Encoding.UTF8.GetBytes("salt-legacy-de-prueba");
            string legacyHash;
            using (var hmac = new HMACSHA512(salt))
            {
                legacyHash = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes("PasswordLegacy!")));
            }

            var usuario = CrearUsuario("legacy-mal@example.com", legacyHash);
            usuario.PasswordSalt = salt;
            await AddTestDataAsync(usuario);

            Assert.False(await _usuarioService.ValidateUserAsync("legacy-mal@example.com", "PasswordIncorrecta!"));

            DbContext.ChangeTracker.Clear();
            var actualizado = await _usuarioService.GetUserByEmailAsync("legacy-mal@example.com");
            Assert.NotNull(actualizado);
            Assert.Equal(legacyHash, actualizado!.PasswordHash);
            Assert.Equal(salt, actualizado.PasswordSalt);
        }

        [Fact]
        public async Task Login_UsuarioInexistente_ValidaPasswordDummyAntesDeResponder()
        {
            var userService = new Mock<IUsuarioService>();
            userService.Setup(s => s.GetUserByEmailAsync("nadie@example.com")).ReturnsAsync((Usuario?)null);
            userService.Setup(s => s.ValidateUserAsync("nadie@example.com", "Password123!")).ReturnsAsync(false);

            var controller = CrearAccessController(userService);

            var result = await controller.Login("nadie@example.com", "Password123!", false);

            var view = Assert.IsType<ViewResult>(result);
            Assert.Equal("Email o contraseña incorrectos.", view.ViewData["Error"]);
            userService.Verify(s => s.ValidateUserAsync("nadie@example.com", "Password123!"), Times.Once);
        }

        [Fact]
        public async Task Login_UsuarioInactivo_ValidaPasswordAntesDeResponderErrorGenerico()
        {
            var userService = new Mock<IUsuarioService>();
            userService.Setup(s => s.GetUserByEmailAsync("inactivo@example.com")).ReturnsAsync(new Usuario
            {
                Id = 1,
                Email = "inactivo@example.com",
                Nombre = "Inactivo",
                IdLicencia = 1,
                Activo = false,
                Rol = Roles.Operador
            });
            userService.Setup(s => s.ValidateUserAsync("inactivo@example.com", "Password123!")).ReturnsAsync(true);

            var controller = CrearAccessController(userService);

            var result = await controller.Login("inactivo@example.com", "Password123!", false);

            var view = Assert.IsType<ViewResult>(result);
            Assert.Equal("Email o contraseña incorrectos.", view.ViewData["Error"]);
            userService.Verify(s => s.ValidateUserAsync("inactivo@example.com", "Password123!"), Times.Once);
        }

        private static Usuario CrearUsuario(string email, string passwordHash) => new()
        {
            Id = 1,
            Nombre = "Usuario Test",
            Email = email,
            IdLicencia = 1,
            Rol = Roles.Operador,
            Activo = true,
            EmailConfirmed = true,
            PasswordHash = passwordHash,
            PasswordSalt = Array.Empty<byte>()
        };

        private static AccessController CrearAccessController(Mock<IUsuarioService> userService)
        {
            var controller = new AccessController(
                Mock.Of<ILogger<AccessController>>(),
                userService.Object,
                new Mock<ICampaniaService>().Object,
                new Mock<ILicenciaService>().Object,
                new Mock<IUserContext>().Object,
                new Mock<IWebHostEnvironment>().Object,
                new MemoryCache(new MemoryCacheOptions()),
                new AgroForm.Model.Tenancy.TenantScopeAccessor())
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext()
                }
            };
            return controller;
        }
    }
}
