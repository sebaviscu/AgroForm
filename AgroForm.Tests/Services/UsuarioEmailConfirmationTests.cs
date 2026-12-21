using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class UsuarioEmailConfirmationTests : ServiceTestBase
    {
        private readonly IUsuarioService _usuarioService;

        public UsuarioEmailConfirmationTests()
        {
            _usuarioService = GetService<IUsuarioService>();
        }

        [Fact]
        public async Task CreateAsync_AltaAdministrativa_ConfirmaEmailYNormaliza()
        {
            var resultado = await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Usuario Panel",
                Email = "  NUEVO@Example.COM ",
                PasswordHash = UsuarioService.HashPassword("Password123!"),
                Rol = Roles.Operador,
                Activo = true
            });

            Assert.True(resultado.Success);
            DbContext.ChangeTracker.Clear();

            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            Assert.Equal("nuevo@example.com", guardado.Email);
            Assert.True(guardado.EmailConfirmed);
            Assert.Equal(1, guardado.IdLicencia);
        }

        [Fact]
        public async Task CreateAsync_UsuarioCreadoPorPanel_PuedeAutenticarsePorEmailNormalizado()
        {
            await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Usuario Login",
                Email = "  LOGIN@Example.COM ",
                PasswordHash = UsuarioService.HashPassword("Password123!"),
                Rol = Roles.Operador,
                Activo = true
            });

            var encontrado = await _usuarioService.GetUserByEmailAsync("  login@example.com ");
            Assert.NotNull(encontrado);
            Assert.True(encontrado!.EmailConfirmed);
            Assert.True(await _usuarioService.ValidateUserAsync("LOGIN@EXAMPLE.COM", "Password123!"));
        }

        [Fact]
        public async Task UpdateAsync_NoSobrescribeEmailConfirmedNiPermiteMassAssignment()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Original",
                Email = "original@example.com",
                EmailConfirmed = true,
                Activo = true,
                PasswordHash = UsuarioService.HashPassword("Password123!"),
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Operador
            });

            var resultado = await _usuarioService.UpdateAsync(new Usuario
            {
                Id = 1,
                Nombre = "Editado",
                Email = "  EDITADO@Example.COM ",
                // El DTO no trae EmailConfirmed o intenta cambiarlo: no debe pisar el valor real.
                EmailConfirmed = false,
                Rol = Roles.Operador,
                Activo = true
            });

            Assert.True(resultado.Success);
            DbContext.ChangeTracker.Clear();

            var actualizado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("editado@example.com", actualizado.Email);
            Assert.Equal("Editado", actualizado.Nombre);
            Assert.True(actualizado.EmailConfirmed);
        }

        [Fact]
        public async Task UpdateAsync_IntentoDeConfirmarEmailPorPayload_EsIgnorado()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Pendiente",
                Email = "pendiente@example.com",
                EmailConfirmed = false,
                Activo = true,
                PasswordHash = UsuarioService.HashPassword("Password123!"),
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Operador
            });

            var resultado = await _usuarioService.UpdateAsync(new Usuario
            {
                Id = 1,
                Nombre = "Pendiente editado",
                Email = "pendiente@example.com",
                EmailConfirmed = true,
                Rol = Roles.Operador,
                Activo = true
            });

            Assert.True(resultado.Success);
            DbContext.ChangeTracker.Clear();

            var actualizado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.False(actualizado.EmailConfirmed);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_NormalizaEmailYConservaEmailConfirmed()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Perfil",
                Email = "perfil@example.com",
                EmailConfirmed = true,
                Activo = true,
                PasswordHash = UsuarioService.HashPassword("Password123!"),
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Administrador
            });

            var resultado = await _usuarioService.UpdateUserProfileAsync(
                1, "Perfil Editado", "  PERFIL.NUEVO@Example.COM ", "3410000000");

            Assert.True(resultado.Success);
            DbContext.ChangeTracker.Clear();

            var actualizado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("perfil.nuevo@example.com", actualizado.Email);
            Assert.True(actualizado.EmailConfirmed);
        }

        [Fact]
        public async Task LicenciaService_AltaAdministrativa_NormalizaEmailDelAdminYLoConfirma()
        {
            var licenciaService = GetService<ILicenciaService>();
            var resultado = await licenciaService.CreateLicenseWithAdminAsync(
                new Licencia { RazonSocial = "Campo Nuevo", Activo = true, TipoLicencia = TipoLicenciaEnum.Basica },
                "Admin Nuevo",
                "  ADMIN.NUEVO@Example.COM ",
                "Password123!");

            Assert.True(resultado.Success);
            DbContext.ChangeTracker.Clear();

            var admin = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.IdLicencia == resultado.Data.Id);
            Assert.Equal("admin.nuevo@example.com", admin.Email);
            Assert.True(admin.EmailConfirmed);
        }
    }
}
