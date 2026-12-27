using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Threading.Tasks;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2RolesUsuarioServiceTests : ServiceTestBase
    {
        private readonly IUsuarioService _usuarioService;

        public Fase2RolesUsuarioServiceTests()
        {
            _usuarioService = GetService<IUsuarioService>();
        }

        [Fact]
        public async Task CreateAsync_RolIndefinido_DevuelveValidationErrorYNoPersiste()
        {
            var result = await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Rol invalido",
                Email = "rolinvalido@ejemplo.com",
                Activo = true,
                Rol = (Roles)99,
                PasswordHash = "hash"
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());
        }

        [Theory]
        [InlineData(Roles.Productor)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        public async Task CreateAsync_PermiteRolesNuevos(Roles rol)
        {
            var result = await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Usuario " + rol,
                Email = $"nuevo-{rol.ToString().ToLowerInvariant()}@ejemplo.com",
                Activo = true,
                Rol = rol,
                PasswordHash = "hash"
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            Assert.Equal(rol, guardado.Rol);
        }

        [Fact]
        public async Task CreateRangeAsync_RolIndefinido_DevuelveValidationErrorYNoPersiste()
        {
            var result = await _usuarioService.CreateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Nombre = "Rol invalido",
                    Email = "rangoinvalido@ejemplo.com",
                    Activo = true,
                    Rol = (Roles)99,
                    PasswordHash = "hash"
                }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());
        }

        [Fact]
        public async Task UpdateAsync_RolIndefinido_DevuelveValidationErrorYNoModifica()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Operador",
                Email = "operador@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = Roles.Operador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.UpdateAsync(new Usuario
            {
                Id = 1,
                Nombre = "Operador",
                Email = "operador@ejemplo.com",
                Activo = true,
                Rol = (Roles)99
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal(Roles.Operador, guardado.Rol);
        }

        [Fact]
        public async Task UpdateRangeAsync_RolIndefinido_DevuelveValidationErrorYNoModifica()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Operador",
                Email = "operador@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = Roles.Operador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Operador",
                    Email = "operador@ejemplo.com",
                    Activo = true,
                    Rol = (Roles)99
                }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal(Roles.Operador, guardado.Rol);
        }

        [Theory]
        [InlineData(Roles.Productor)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        public async Task UpdateAsync_CambioARolNuevo_InvalidaSesion(Roles nuevoRol)
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Operador",
                Email = "operador@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = Roles.Operador,
                PasswordHash = "hash"
            });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("admin");
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);

            var invalidacion = new Mock<ISesionInvalidacionService>();
            var unitOfWork = GetService<IUnitOfWork>();
            var service = new UsuarioService(
                unitOfWork,
                NullLogger<ServiceBase<Usuario>>.Instance,
                userContext.Object,
                TenantAccessor,
                new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, userContext.Object),
                invalidacion.Object);

            var result = await service.UpdateAsync(new Usuario
            {
                Id = 1,
                Nombre = "Operador",
                Email = "operador@ejemplo.com",
                Activo = true,
                Rol = nuevoRol
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal(nuevoRol, guardado.Rol);
            invalidacion.Verify(v => v.InvalidarUsuario(1), Times.Once);
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConRolNuevo_RespetaLimiteDeUsuarios()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia gratis",
                Activo = true,
                EsPlanGratuito = true
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Existente",
                Email = "existente@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = Roles.Administrador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Productor",
                Email = "productor@ejemplo.com",
                Activo = true,
                Rol = Roles.Productor,
                PasswordHash = "hash"
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal(1, await DbContext.Usuarios.CountAsync(u => u.IdLicencia == 1));
        }
    }
}
