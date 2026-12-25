using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class UsuarioServiceTests : ServiceTestBase
    {
        private readonly IUsuarioService _usuarioService;

        public UsuarioServiceTests()
        {
            _usuarioService = GetService<IUsuarioService>();
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var usuario1 = new Usuario 
            { 
                Id = 1, 
                Nombre = "Juan Pérez", 
                Email = "juan@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var usuario2 = new Usuario 
            { 
                Id = 2, 
                Nombre = "María García", 
                Email = "maria@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var usuarioOtraLicencia = new Usuario 
            { 
                Id = 3, 
                Nombre = "Pedro López", 
                Email = "pedro@ejemplo.com",
                Activo = true,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            await AddTestDataAsync(usuario1);
            await AddTestDataAsync(usuario2);
            await AddTestDataAsync(usuarioOtraLicencia);

            // Act
            var result = await _usuarioService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count); // Solo los de licencia 1 (GetAllAsync ahora filtra por licencia)
            Assert.All(result.Data, u => Assert.Equal(1, u.IdLicencia));
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarVacio_CuandoNoHayDatos()
        {
            // Act
            var result = await _usuarioService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var usuario1 = new Usuario 
            { 
                Id = 1, 
                Nombre = "Juan Pérez", 
                Email = "juan@ejemplo.com",
                Activo = true,
                IdLicencia = 1
            };
            var usuarioOtraLicencia = new Usuario 
            { 
                Id = 2, 
                Nombre = "María García", 
                Email = "maria@ejemplo.com",
                Activo = true,
                IdLicencia = 2
            };

            await AddTestDataAsync(usuario1);
            await AddTestDataAsync(usuarioOtraLicencia);

            // Act
            var result = await _usuarioService.GetAllWithDetailsAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data); // Solo el de licencia 1 (GetAllWithDetailsAsync ahora filtra por licencia)
            Assert.Equal(1, result.Data[0].IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var usuario = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Test", 
                Email = "test@ejemplo.com",
                Activo = true,
                IdLicencia = 1
            };
            await AddTestDataAsync(usuario);

            // Act
            var result = await _usuarioService.GetByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal("Usuario Test", result.Data.Nombre);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _usuarioService.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró el registro", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdDeOtraLicencia()
        {
            // Arrange
            var usuarioOtraLicencia = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Otra Licencia", 
                Email = "otro@ejemplo.com",
                Activo = true,
                IdLicencia = 2
            };
            await AddTestDataAsync(usuarioOtraLicencia);

            // Act
            var result = await _usuarioService.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var usuario = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Test", 
                Email = "test@ejemplo.com",
                Activo = true,
                IdLicencia = 1
            };
            await AddTestDataAsync(usuario);

            // Act
            var result = await _usuarioService.GetByIdWithDetailsAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task CreateAsync_DebeAsignarLicenciaYAuditoria()
        {
            // Arrange
            var nuevoUsuario = new Usuario 
            { 
                Nombre = "Nuevo Usuario", 
                Email = "nuevo@ejemplo.com",
                Activo = true,
                PasswordHash = "hash-de-test"
                // No asignar IdLicencia: la completa ServiceBase para entidades opcionales
            };

            // Act
            var result = await _usuarioService.CreateAsync(nuevoUsuario);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(TestUserAuth.IdLicencia, result.Data.IdLicencia);
            Assert.Equal(TestUserAuth.UserName, result.Data.RegistrationUser);
            Assert.NotNull(result.Data.RegistrationDate);
        }

        [Fact]
        public async Task UpdateAsync_DebePreservarDatosOriginales()
        {
            // Arrange
            var fechaOriginal = DateTime.Now.AddDays(-1);
            var usuarioOriginal = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Original", 
                Email = "original@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                RegistrationDate = fechaOriginal,
                RegistrationUser = "usuario_original"
            };
            await AddTestDataAsync(usuarioOriginal);

            var usuarioActualizado = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Actualizado", 
                Email = "actualizado@ejemplo.com",
                Activo = false,
                IdLicencia = 1,
            };

            // Act
            var result = await _usuarioService.UpdateAsync(usuarioActualizado);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Usuario Actualizado", result.Data.Nombre);
            Assert.Equal("actualizado@ejemplo.com", result.Data.Email);
            Assert.False(result.Data.Activo);
            Assert.Equal(1, result.Data.IdLicencia); // Preservado
            Assert.Equal(fechaOriginal, result.Data.RegistrationDate); // Preservado
            Assert.Equal("usuario_original", result.Data.RegistrationUser); // Preservado
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Arrange
            var usuarioInexistente = new Usuario 
            { 
                Id = 999, 
                Nombre = "Usuario Inexistente", 
                Email = "inexistente@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
            };

            // Act
            var result = await _usuarioService.UpdateAsync(usuarioInexistente);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_DeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Usuario Ajeno",
                Email = "ajeno@ejemplo.com",
                Activo = true,
                IdLicencia = 2,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            var payload = new Usuario
            {
                Id = 1,
                Nombre = "Usuario Hackeado",
                Email = "ajeno@ejemplo.com",
                Activo = false,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Operador
            };

            var result = await _usuarioService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardado = await DbContext.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("Usuario Ajeno", guardado.Nombre);
            Assert.True(guardado.Activo);
            Assert.Equal(2, guardado.IdLicencia);
            Assert.Equal("ajeno@ejemplo.com", guardado.Email);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarSoloDeLicenciaActual()
        {
            // Arrange
            var usuarioMismaLicencia = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Misma Licencia", 
                Email = "misma@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var usuarioOtraLicencia = new Usuario 
            { 
                Id = 2, 
                Nombre = "Usuario Otra Licencia", 
                Email = "otra@ejemplo.com",
                Activo = true,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };
            await AddTestDataAsync(usuarioMismaLicencia);
            await AddTestDataAsync(usuarioOtraLicencia);

            // Act
            var result = await _usuarioService.DeleteAsync(1);

            // Assert
            Assert.True(result.Success);
            
            // Verificar que solo se eliminó el de la licencia correcta
            // El usuario de otra licencia todavía debe existir en la base de datos
            var usuarioRestante = await DbContext.Usuarios.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == 2);
            Assert.NotNull(usuarioRestante); // El de otra licencia todavía existe
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoEsDeOtraLicencia()
        {
            // Arrange
            var usuarioOtraLicencia = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Otra Licencia", 
                Email = "otra@ejemplo.com",
                Activo = true,
                IdLicencia = 2,
            };
            await AddTestDataAsync(usuarioOtraLicencia);

            // Act
            var result = await _usuarioService.DeleteAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.NotNull(await DbContext.Usuarios.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.Id == 1));
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Act
            var result = await _usuarioService.DeleteAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarTrue_CuandoExiste()
        {
            // Arrange
            var usuario = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario Test", 
                Email = "test@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
            };
            await AddTestDataAsync(usuario);

            // Act
            var exists = await _usuarioService.ExistsAsync(1);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarFalse_CuandoNoExiste()
        {
            // Act
            var exists = await _usuarioService.ExistsAsync(999);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        public async Task GetQuery_DebeRetornarQueryableConFiltros()
        {
            // Arrange
            var usuario1 = new Usuario 
            { 
                Id = 1, 
                Nombre = "Usuario 1", 
                Email = "usuario1@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
            };
            var usuario2 = new Usuario 
            { 
                Id = 2, 
                Nombre = "Usuario 2", 
                Email = "usuario2@ejemplo.com",
                Activo = true,
                IdLicencia = 2,
            };
            await AddTestDataAsync(usuario1);
            await AddTestDataAsync(usuario2);

            // Act
            var query = _usuarioService.GetQuery();

            // Assert
            Assert.NotNull(query);
            
            // Verificar que el query incluye solo los de la licencia actual
            var resultados = await query.ToListAsync();
            Assert.Single(resultados); // Solo el de licencia 1 (GetQuery() ahora filtra por licencia)
            Assert.Equal(1, resultados[0].IdLicencia);
        }

        [Fact]
        public async Task UpdateAsync_EmailDuplicado_DevuelveError()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1, Nombre = "Uno", Email = "uno@ejemplo.com", Activo = true,
                IdLicencia = 1, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash"
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 2, Nombre = "Dos", Email = "dos@ejemplo.com", Activo = true,
                IdLicencia = 1, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash"
            });

            var payload = new Usuario
            {
                Id = 1,
                Nombre = "Uno",
                Email = "dos@ejemplo.com",
                Activo = true,
                Rol = AgroForm.Model.EnumClass.Roles.Operador
            };

            var result = await _usuarioService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Contains("email", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ValidateUserAsync_ValidaLaPasswordHasheada()
        {
            var usuario = new Usuario
            {
                Id = 1,
                Nombre = "Login Test",
                Email = "login@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = UsuarioService.HashPassword("Password123!")
            };
            await AddTestDataAsync(usuario);

            Assert.True(await _usuarioService.ValidateUserAsync("login@ejemplo.com", "Password123!"));
            Assert.False(await _usuarioService.ValidateUserAsync("login@ejemplo.com", "PasswordIncorrecta!"));
        }

        [Fact]
        public async Task CreateAsync_NoPermiteCrearUsuarioConBanderaSuperAdmin()
        {
            var nuevo = new Usuario
            {
                Nombre = "Super flag",
                Email = "superflag@ejemplo.com",
                Activo = true,
                SuperAdmin = true,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            };

            var result = await _usuarioService.CreateAsync(nuevo);

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        // ============================================================
        // Endurecimiento de usuarios
        // ============================================================

        [Fact]
        public async Task CreateAsync_SinPassword_DevuelveValidationError()
        {
            var nuevo = new Usuario
            {
                Nombre = "Sin password",
                Email = "sinpassword@ejemplo.com",
                Activo = true
            };

            var result = await _usuarioService.CreateAsync(nuevo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_NoPermiteCrearSuperAdmin()
        {
            var nuevo = new Usuario
            {
                Nombre = "Super",
                Email = "super@ejemplo.com",
                Activo = true,
                Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin,
                PasswordHash = "hash"
            };

            var result = await _usuarioService.CreateAsync(nuevo);

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_NoPermiteAsignarSuperAdmin()
        {
            var existente = new Usuario
            {
                Id = 1,
                Nombre = "Admin",
                Email = "admin@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            };
            await AddTestDataAsync(existente);

            var payload = new Usuario
            {
                Id = 1,
                Nombre = "Admin",
                Email = "admin@ejemplo.com",
                Activo = true,
                Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin
            };

            var result = await _usuarioService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_BanderaSuperAdminDelPayload_NoSeCopia()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Operador",
                Email = "operador@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            var payload = new Usuario
            {
                Id = 1,
                Nombre = "Operador Editado",
                Email = "operador@ejemplo.com",
                Activo = true,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                SuperAdmin = true
            };

            var result = await _usuarioService.UpdateAsync(payload);

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("Operador Editado", guardado.Nombre);
            Assert.False(guardado.SuperAdmin);
            Assert.Equal(AgroForm.Model.EnumClass.Roles.Operador, guardado.Rol);
        }

        [Fact]
        public async Task UpdateRangeAsync_NoPermiteAsignarSuperAdminYNoModifica()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Operador",
                Email = "operador@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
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
                    Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin
                }
            });

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal(AgroForm.Model.EnumClass.Roles.Operador, guardado.Rol);
        }

        [Fact]
        public async Task UpdateRangeAsync_DeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Usuario Ajeno",
                Email = "ajeno@ejemplo.com",
                Activo = true,
                IdLicencia = 2,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Hackeado",
                    Email = "ajeno@ejemplo.com",
                    Activo = false,
                    Rol = AgroForm.Model.EnumClass.Roles.Operador
                }
            });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardado = await DbContext.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("Usuario Ajeno", guardado.Nombre);
            Assert.True(guardado.Activo);
            Assert.Equal(2, guardado.IdLicencia);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_RechazaPerfilDeOtroUsuario()
        {
            var result = await _usuarioService.UpdateUserProfileAsync(
                2, "Otro", "otro@ejemplo.com", "123");

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_ActualizaSoloElPerfilPropio()
        {
            var existente = new Usuario
            {
                Id = 1,
                Nombre = "Original",
                Email = "original@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            };
            await AddTestDataAsync(existente);

            var result = await _usuarioService.UpdateUserProfileAsync(
                1, "Nuevo Nombre", "nuevo@ejemplo.com", "555");

            Assert.True(result.Success);
            Assert.Equal("Nuevo Nombre", result.Data.Nombre);
            Assert.Equal("nuevo@ejemplo.com", result.Data.Email);
        }

        [Fact]
        public async Task GetUserByEmailAsync_EncuentraUsuarioDeOtraLicencia()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1, Nombre = "Otra licencia", Email = "otra@ejemplo.com",
                Activo = true, IdLicencia = 2, Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            });

            var usuario = await _usuarioService.GetUserByEmailAsync("otra@ejemplo.com");

            Assert.NotNull(usuario);
            Assert.Equal(2, usuario!.IdLicencia);
        }

        [Fact]
        public async Task GetAllAsync_NoIncluyeUsuariosGlobales()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1, Nombre = "Propio", Email = "propio@ejemplo.com", Activo = true,
                IdLicencia = 1, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash"
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 2, Nombre = "Super", Email = "super@ejemplo.com", Activo = true,
                IdLicencia = null, Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin, PasswordHash = "hash"
            });

            var result = await _usuarioService.GetAllAsync();

            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(1, result.Data[0].Id);
        }

        [Fact]
        public async Task GetByIdAsync_UsuarioGlobal_DevuelveNotFound()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 2, Nombre = "Super", Email = "super@ejemplo.com", Activo = true,
                IdLicencia = null, Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin, PasswordHash = "hash"
            });

            var result = await _usuarioService.GetByIdAsync(2);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        // ============================================================
        // Límites del Plan Gratuito
        // ============================================================

        [Fact]
        public async Task CreateAsync_PlanGratuitoConUsuarioExistente_RechazaYNoPersiste()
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
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Segundo",
                Email = "segundo@ejemplo.com",
                Activo = true,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("1 usuario", result.ErrorMessage);
            Assert.Equal(1, await DbContext.Usuarios.CountAsync(u => u.IdLicencia == 1));
        }

        [Fact]
        public async Task CreateAsync_PlanNoGratuito_PermiteVariosUsuarios()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia paga",
                Activo = true,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Existente",
                Email = "existente@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Segundo",
                Email = "segundo@ejemplo.com",
                Activo = true,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            Assert.True(result.Success);
            Assert.Equal(2, await DbContext.Usuarios.CountAsync(u => u.IdLicencia == 1));
        }

        [Fact]
        public async Task CreateAsync_EmailDuplicado_DevuelveErrorYNoPersiste()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Existente",
                Email = "existente@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.CreateAsync(new Usuario
            {
                Nombre = "Duplicado",
                Email = "EXISTENTE@ejemplo.com",
                Activo = true,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            Assert.False(result.Success);
            Assert.Contains("email", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await DbContext.Usuarios.CountAsync());
        }

        // ============================================================
        // Altas/ediciones por rango
        // ============================================================

        [Fact]
        public async Task CreateRangeAsync_PlanGratuitoPermiteUnoYRechazaDos()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia gratis",
                Activo = true,
                EsPlanGratuito = true
            });

            var dos = await _usuarioService.CreateRangeAsync(new List<Usuario>
            {
                new() { Nombre = "Uno", Email = "uno@ejemplo.com", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash" },
                new() { Nombre = "Dos", Email = "dos@ejemplo.com", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash" }
            });

            Assert.False(dos.Success);
            Assert.Equal("PLAN_LIMIT", dos.ErrorCode);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());

            var uno = await _usuarioService.CreateRangeAsync(new List<Usuario>
            {
                new() { Nombre = "Uno", Email = "  UNO@Ejemplo.COM ", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash" }
            });

            Assert.True(uno.Success, uno.ErrorMessage);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            Assert.Equal("uno@ejemplo.com", guardado.Email);
            Assert.True(guardado.EmailConfirmed);
        }

        [Fact]
        public async Task CreateRangeAsync_PlanNoGratuitoPermiteVarios()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia paga",
                Activo = true,
                EsPlanGratuito = false
            });

            var result = await _usuarioService.CreateRangeAsync(new List<Usuario>
            {
                new() { Nombre = "Uno", Email = "uno@ejemplo.com", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash" },
                new() { Nombre = "Dos", Email = "dos@ejemplo.com", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash" }
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, await DbContext.Usuarios.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_SinPassword_DevuelveValidationError()
        {
            var result = await _usuarioService.CreateRangeAsync(new List<Usuario>
            {
                new() { Nombre = "Sin password", Email = "sinpass@ejemplo.com", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.Operador }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_ConSuperAdmin_DevuelveForbidden()
        {
            var result = await _usuarioService.CreateRangeAsync(new List<Usuario>
            {
                new() { Nombre = "Super", Email = "super@ejemplo.com", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin, PasswordHash = "hash" }
            });

            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_EmailDuplicado_DevuelveError()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Existente",
                Email = "existente@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.CreateRangeAsync(new List<Usuario>
            {
                new() { Nombre = "Duplicado", Email = "EXISTENTE@ejemplo.com", Activo = true, Rol = AgroForm.Model.EnumClass.Roles.Operador, PasswordHash = "hash" }
            });

            Assert.False(result.Success);
            Assert.Contains("email", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, await DbContext.Usuarios.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_SuperAdminPermitido()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia paga",
                Activo = true,
                EsPlanGratuito = false
            });
            var superAdmin = new Mock<IUserContext>();
            superAdmin.SetupGet(u => u.IdLicencia).Returns(1);
            superAdmin.SetupGet(u => u.IdCampaña).Returns(1);
            superAdmin.SetupGet(u => u.IdUsuario).Returns(1);
            superAdmin.SetupGet(u => u.UserName).Returns("superadmin");
            superAdmin.SetupGet(u => u.IsSuperAdmin).Returns(true);
            var unitOfWork = GetService<IUnitOfWork>();
            var service = new UsuarioService(
                unitOfWork,
                NullLogger<ServiceBase<Usuario>>.Instance,
                superAdmin.Object,
                TenantAccessor,
                new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, superAdmin.Object));

            var result = await service.CreateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Nombre = "Super",
                    Email = "super@ejemplo.com",
                    Activo = true,
                    Rol = AgroForm.Model.EnumClass.Roles.SuperAdmin,
                    PasswordHash = "hash"
                }
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync();
            Assert.Equal(AgroForm.Model.EnumClass.Roles.SuperAdmin, guardado.Rol);
        }

        [Fact]
        public async Task UpdateRangeAsync_ActualizaUsuariosExistentes()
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
                Nombre = "Original",
                Email = "original@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.UpdateRangeAsync(new List<Usuario>
            {
                new() { Id = 1, Nombre = "Actualizado", Email = "actualizado@ejemplo.com", Activo = false, Rol = AgroForm.Model.EnumClass.Roles.Administrador }
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("Actualizado", guardado.Nombre);
            Assert.False(guardado.Activo);
            Assert.Equal(1, guardado.IdLicencia);
        }

        [Fact]
        public async Task UpdateRangeAsync_NormalizaEmailAntesDePersistir()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Original",
                Email = "original@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Original",
                    Email = "  NUEVO@Ejemplo.COM  ",
                    Activo = true,
                    Rol = AgroForm.Model.EnumClass.Roles.Administrador
                }
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("nuevo@ejemplo.com", guardado.Email);
        }

        [Fact]
        public async Task UpdateRangeAsync_EmailDuplicado_DevuelveFalloYNoModifica()
        {
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                Nombre = "Uno",
                Email = "uno@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Administrador,
                PasswordHash = "hash"
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                Nombre = "Dos",
                Email = "dos@ejemplo.com",
                Activo = true,
                IdLicencia = 1,
                Rol = AgroForm.Model.EnumClass.Roles.Operador,
                PasswordHash = "hash"
            });

            var result = await _usuarioService.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Uno",
                    Email = "DOS@ejemplo.com",
                    Activo = true,
                    Rol = AgroForm.Model.EnumClass.Roles.Administrador
                }
            });

            Assert.False(result.Success);
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("uno@ejemplo.com", guardado.Email);
        }
    }
}
