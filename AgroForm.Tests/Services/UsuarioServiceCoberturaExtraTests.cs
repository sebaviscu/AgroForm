using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class UsuarioServiceCoberturaExtraTests : ServiceTestBase
    {
        private static IUserContext CrearContexto(
            Roles rol,
            int? idLicencia = 1,
            int idUsuario = 1,
            string userName = "admin-prueba",
            int? idClienteAsesor = null)
        {
            var auth = new UserAuth
            {
                IdUsuario = idUsuario,
                IdLicencia = idLicencia,
                IdCampaña = 1,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = userName,
                Moneda = Monedas.Peso
            };

            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(1);
            mock.SetupGet(x => x.IdUsuario).Returns(idUsuario);
            mock.SetupGet(x => x.UserName).Returns(userName);
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.IsSimulating).Returns(false);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private static Mock<IPlanLicenciaService> CrearPlanMock()
        {
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarCreacionUsuarioAsync(It.IsAny<Usuario>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            plan.Setup(p => p.ValidarCreacionUsuariosAsync(It.IsAny<IReadOnlyCollection<Usuario>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            return plan;
        }

        private UsuarioService CrearServicio(
            IUserContext user,
            ISesionInvalidacionService? invalidacion = null,
            IUnitOfWork? unitOfWork = null,
            IPlanLicenciaService? planLicencia = null)
            => new(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Usuario>>.Instance,
                user,
                TenantAccessor,
                planLicencia ?? CrearPlanMock().Object,
                invalidacion);

        private async Task SembrarUsuarioAsync(
            int id = 1,
            Roles rol = Roles.Operador,
            string email = "user@test.local",
            int? idClienteAsesor = null,
            bool activo = true,
            string? passwordHash = null)
        {
            await AddTestDataAsync(new Usuario
            {
                Id = id,
                IdLicencia = 1,
                Nombre = $"Usuario {id}",
                Email = email,
                PasswordHash = passwordHash ?? "hash",
                PasswordSalt = Array.Empty<byte>(),
                Rol = rol,
                Activo = activo,
                IdClienteAsesor = idClienteAsesor
            });
        }

        private async Task SembrarClienteAsync(int id, bool activo = true, int idLicencia = 1)
        {
            await AddTestDataAsync(new ClienteAsesor
            {
                Id = id,
                IdLicencia = idLicencia,
                Nombre = $"Cliente {id}",
                Activo = activo
            });
        }

        [Fact]
        public async Task GetAllAsync_ConSuperAdmin_DevuelveTodosLosUsuarios()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, email: "u1@test.local");
            await AddTestDataAsync(new Usuario
            {
                Id = 2,
                IdLicencia = 2,
                Nombre = "Usuario 2",
                Email = "u2@test.local",
                PasswordHash = "hash",
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Operador,
                Activo = true
            });
            var service = CrearServicio(CrearContexto(Roles.SuperAdmin, idLicencia: null));

            // Act
            using (TenantAccessor.BeginSystemScope("test superadmin"))
            {
                var result = await service.GetAllAsync();

                // Assert
                Assert.True(result.Success, result.ErrorMessage);
                Assert.NotNull(result.Data);
                Assert.Equal(2, result.Data!.Count);
            }
        }

        [Fact]
        public async Task GetAllAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            var service = GetService<IUsuarioService>();
            DbContext.Dispose();

            // Act
            var result = await service.GetAllAsync();

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudieron leer los usuarios.", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateAsync_ErrorAlLeerEstadoPrevio_ContinuaYActualiza()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, email: "prev@test.local");
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var uow = new QueryFallibleUnitOfWork(GetService<IUnitOfWork>(), typeof(Usuario), fallarEnLlamada: 2);
            var service = CrearServicio(CrearContexto(Roles.Administrador), invalidacion.Object, uow);

            // Act
            var result = await service.UpdateAsync(new Usuario
            {
                Id = 1,
                Nombre = "Actualizado",
                Email = "prev@test.local",
                Rol = Roles.Operador,
                Activo = true
            });

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("Actualizado", guardado.Nombre);
            invalidacion.Verify(i => i.InvalidarUsuario(1), Times.Once);
        }

        [Fact]
        public async Task UpdateRangeAsync_ListaNula_DevuelveValidationError()
        {
            var service = CrearServicio(CrearContexto(Roles.Administrador));

            var result = await service.UpdateRangeAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("obligatoria", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateRangeAsync_ListaNula_DevuelveValidationError()
        {
            var service = CrearServicio(CrearContexto(Roles.Administrador));

            var result = await service.CreateRangeAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("obligatoria", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateRangeAsync_ListaVacia_DevuelveValidationError()
        {
            var service = CrearServicio(CrearContexto(Roles.Administrador));

            var result = await service.CreateRangeAsync(new List<Usuario>());

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("vacía", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateRangeAsync_ListaConElementoNulo_DevuelveValidationError()
        {
            var service = CrearServicio(CrearContexto(Roles.Administrador));

            var result = await service.CreateRangeAsync(new List<Usuario> { null! });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("nulos", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateRangeAsync_EmailsDuplicadosEnElPayload_DevuelveError()
        {
            // Arrange
            var service = CrearServicio(CrearContexto(Roles.Administrador));

            // Act
            var result = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Uno",
                    Email = "Dup@test.local",
                    Rol = Roles.Operador,
                    Activo = true
                },
                new()
                {
                    Id = 2,
                    Nombre = "Dos",
                    Email = "  dup@TEST.local ",
                    Rol = Roles.Operador,
                    Activo = true
                }
            });

            // Assert
            Assert.False(result.Success);
            Assert.Equal("El email ingresado ya existe", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());
        }

        [Fact]
        public async Task UpdateRangeAsync_ErrorAlLeerEstadoPrevio_ContinuaYActualiza()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, email: "prev@test.local");
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var uow = new QueryFallibleUnitOfWork(GetService<IUnitOfWork>(), typeof(Usuario), fallarEnLlamada: 2);
            var service = CrearServicio(CrearContexto(Roles.Administrador), invalidacion.Object, uow);

            // Act
            var result = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Actualizado en rango",
                    Email = "prev@test.local",
                    Rol = Roles.Operador,
                    Activo = true
                }
            });

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("Actualizado en rango", guardado.Nombre);
            invalidacion.Verify(i => i.InvalidarUsuario(1), Times.Once);
        }

        [Fact]
        public async Task UpdateRangeAsync_ClienteAsesorSaveDevuelveCero_DevuelveSaveFailed()
        {
            // Arrange
            await SembrarClienteAsync(10);
            await SembrarClienteAsync(11);
            await SembrarUsuarioAsync(id: 5, rol: Roles.Productor, email: "prod@test.local", idClienteAsesor: 10);
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var uow = new SaveSequenceUnitOfWork(GetService<IUnitOfWork>(), callNumber: 2, throwOnCall: false);
            var service = CrearServicio(CrearContexto(Roles.Administrador), invalidacion.Object, uow);

            // Act
            var result = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 5,
                    Nombre = "Productor",
                    Email = "prod@test.local",
                    Rol = Roles.Productor,
                    IdClienteAsesor = 11,
                    Activo = true
                }
            });

            // Assert
            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            Assert.Equal("No se pudo actualizar el cliente asignado de los usuarios.", result.ErrorMessage);
            invalidacion.Verify(i => i.InvalidarUsuario(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task UpdateRangeAsync_ClienteAsesorSaveLanzaExcepcion_DevuelveDatabaseErrorYNoInvalida()
        {
            // Arrange
            await SembrarClienteAsync(10);
            await SembrarClienteAsync(11);
            await SembrarUsuarioAsync(id: 5, rol: Roles.Productor, email: "prod@test.local", idClienteAsesor: 10);
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var uow = new SaveSequenceUnitOfWork(GetService<IUnitOfWork>(), callNumber: 2, throwOnCall: true);
            var service = CrearServicio(CrearContexto(Roles.Administrador), invalidacion.Object, uow);

            // Act
            var result = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 5,
                    Nombre = "Productor",
                    Email = "prod@test.local",
                    Rol = Roles.Productor,
                    IdClienteAsesor = 11,
                    Activo = true
                }
            });

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo actualizar el usuario.", result.ErrorMessage);
            invalidacion.Verify(i => i.InvalidarUsuario(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task UpdateRangeAsync_ConSuperAdmin_PermiteAsignarRolSuperAdminEInvalidaSesion()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, rol: Roles.Operador, email: "user@test.local");
            var invalidacion = new Mock<ISesionInvalidacionService>();
            var service = CrearServicio(
                CrearContexto(Roles.SuperAdmin, idLicencia: 1),
                invalidacion.Object);

            // Act
            var result = await service.UpdateRangeAsync(new List<Usuario>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Super",
                    Email = "user@test.local",
                    Rol = Roles.SuperAdmin,
                    Activo = true
                }
            });

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal(Roles.SuperAdmin, guardado.Rol);
            invalidacion.Verify(i => i.InvalidarUsuario(1), Times.Once);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_UsuarioInexistente_DevuelveNotFound()
        {
            // Arrange
            var service = CrearServicio(CrearContexto(Roles.Administrador, idUsuario: 1));

            // Act
            var result = await service.UpdateUserProfileAsync(1, "Nuevo", "nuevo@test.local", "123");

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("Usuario no encontrado", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_EmailDeOtroUsuario_DevuelveEmailExists()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, email: "actual@test.local");
            await SembrarUsuarioAsync(id: 2, email: "otro@test.local");
            var service = CrearServicio(CrearContexto(Roles.Administrador, idUsuario: 1));

            // Act
            var result = await service.UpdateUserProfileAsync(1, "Nuevo", "otro@test.local", "123");

            // Assert
            Assert.False(result.Success);
            Assert.Equal("EMAIL_EXISTS", result.ErrorCode);
            Assert.Equal("El email ya está siendo utilizado por otro usuario", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_CuandoUpdateFalla_PropagaError()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, rol: (Roles)99, email: "valido@test.local");
            var service = CrearServicio(CrearContexto(Roles.Administrador, idUsuario: 1));

            // Act
            var result = await service.UpdateUserProfileAsync(1, "Nuevo", "valido@test.local", "123");

            // Assert
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El rol seleccionado no es válido.", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_ErrorInesperado_DevuelveDatabaseError()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, email: "perfil@test.local");
            var uow = new QueryFallibleUnitOfWork(GetService<IUnitOfWork>(), typeof(Usuario), fallarEnLlamada: 2);
            var service = CrearServicio(CrearContexto(Roles.Administrador, idUsuario: 1), unitOfWork: uow);

            // Act
            var result = await service.UpdateUserProfileAsync(1, "Nuevo", "nuevo@test.local", "123");

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al actualizar el perfil.", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateUserProfileAsync_SuperAdminPuedeModificarOtroUsuario()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, email: "perfil@test.local");
            var service = CrearServicio(CrearContexto(Roles.SuperAdmin, idLicencia: 1, idUsuario: 99));

            // Act
            var result = await service.UpdateUserProfileAsync(1, "Nuevo Nombre", "  NUEVO@test.local ", "555");

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 1);
            Assert.Equal("Nuevo Nombre", guardado.Nombre);
            Assert.Equal("nuevo@test.local", guardado.Email);
        }

        [Fact]
        public async Task VerifyPasswordHash_PasswordVaciaOExcesiva_DevuelveFalse()
        {
            // Arrange
            var service = Assert.IsType<UsuarioService>(GetService<IUsuarioService>());
            var user = new Usuario();

            // Act & Assert
            Assert.False(await service.VerifyPasswordHash(null!, user));
            Assert.False(await service.VerifyPasswordHash(string.Empty, user));
            Assert.False(await service.VerifyPasswordHash(new string('x', UsuarioService.MaxPasswordLength + 1), user));
        }

        [Fact]
        public async Task VerifyPasswordHash_HashConIteracionesMenores_RehashYDevuelveTrue()
        {
            // Arrange
            var password = "Password123!";
            var hashViejo = CrearHashV3ConIteraciones(password, 1000);
            await SembrarUsuarioAsync(id: 1, email: "rehash@test.local", passwordHash: hashViejo);
            var usuario = new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Usuario 1",
                Email = "rehash@test.local",
                PasswordHash = hashViejo,
                PasswordSalt = Array.Empty<byte>(),
                Rol = Roles.Operador,
                Activo = true
            };
            var service = Assert.IsType<UsuarioService>(GetService<IUsuarioService>());

            // Act
            var valido = await service.VerifyPasswordHash(password, usuario);

            // Assert
            Assert.True(valido);
            DbContext.ChangeTracker.Clear();
            var actualizado = await service.GetUserByEmailAsync("rehash@test.local");
            Assert.NotNull(actualizado);
            Assert.NotEqual(hashViejo, actualizado!.PasswordHash);
            Assert.Empty(actualizado.PasswordSalt);
            Assert.True(await service.VerifyPasswordHash(password, actualizado));
        }

        [Fact]
        public async Task ValidateUserAsync_PasswordVacia_DevuelveFalse()
        {
            // Arrange
            var service = GetService<IUsuarioService>();

            // Act & Assert
            Assert.False(await service.ValidateUserAsync("nadie@test.local", ""));
            Assert.False(await service.ValidateUserAsync("nadie@test.local", null!));
        }

        [Fact]
        public async Task AsignarClienteAsesorAsync_ConSuperAdminValidaYActualizaSinInvalidacionNula()
        {
            // Arrange
            await SembrarClienteAsync(10);
            await SembrarClienteAsync(11);
            await SembrarUsuarioAsync(id: 5, rol: Roles.Productor, email: "prod@test.local", idClienteAsesor: 10);
            var service = CrearServicio(CrearContexto(Roles.SuperAdmin, idLicencia: 1), invalidacion: null);

            // Act
            var cambia = await service.AsignarClienteAsesorAsync(5, 11);
            var mismo = await service.AsignarClienteAsesorAsync(5, 11);

            // Assert
            Assert.True(cambia.Success, cambia.ErrorMessage);
            Assert.True(mismo.Success, mismo.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Id == 5);
            Assert.Equal(11, guardado.IdClienteAsesor);
        }

        [Fact]
        public async Task AsignarClienteAsesorAsync_ContextoSinUsuario_DevuelveForbidden()
        {
            // Arrange
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(x => x.User).Returns((UserAuth)null!);
            var service = CrearServicio(userContext.Object);

            // Act
            var result = await service.AsignarClienteAsesorAsync(5, 10);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("FORBIDDEN", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_ConSuperAdmin_PermiteCrearSuperAdmin()
        {
            // Arrange
            var service = CrearServicio(CrearContexto(Roles.SuperAdmin, idLicencia: 1));

            // Act
            var result = await service.CreateAsync(new Usuario
            {
                Nombre = "Super Nuevo",
                Email = "supernuevo@test.local",
                Rol = Roles.SuperAdmin,
                Activo = true,
                PasswordHash = UsuarioService.HashPassword("Password123!")
            });

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "supernuevo@test.local");
            Assert.Equal(Roles.SuperAdmin, guardado.Rol);
            Assert.Equal(1, guardado.IdLicencia);
        }

        [Fact]
        public async Task DeleteAsync_YDeleteRangeAsync_SinInvalidacion_NoFallanYValidanDuplicados()
        {
            // Arrange
            await SembrarUsuarioAsync(id: 1, email: "u1@test.local");
            await SembrarUsuarioAsync(id: 2, email: "u2@test.local");
            await SembrarUsuarioAsync(id: 3, email: "u3@test.local");
            var service = CrearServicio(CrearContexto(Roles.Administrador), invalidacion: null);

            // Act
            var uno = await service.DeleteAsync(1);
            var rango = await service.DeleteRangeAsync(new List<int> { 2, 2, 3 });

            // Assert
            Assert.True(uno.Success, uno.ErrorMessage);
            Assert.True(rango.Success, rango.ErrorMessage);
            Assert.Equal(0, await DbContext.Usuarios.CountAsync());
        }

        private static string CrearHashV3ConIteraciones(string password, int iteraciones)
        {
            const int saltSize = 16;
            const int subkeySize = 32;
            var salt = new byte[saltSize];
            RandomNumberGenerator.Fill(salt);
            var subkey = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                iteraciones,
                HashAlgorithmName.SHA512,
                subkeySize);

            var output = new byte[13 + salt.Length + subkey.Length];
            output[0] = 0x01;
            EscribirUInt32BigEndian(output, 1, 2u); // HMACSHA512
            EscribirUInt32BigEndian(output, 5, (uint)iteraciones);
            EscribirUInt32BigEndian(output, 9, (uint)salt.Length);
            Buffer.BlockCopy(salt, 0, output, 13, salt.Length);
            Buffer.BlockCopy(subkey, 0, output, 13 + salt.Length, subkey.Length);
            return Convert.ToBase64String(output);
        }

        private static void EscribirUInt32BigEndian(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        private sealed class QueryFallibleUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Type _tipo;
            private readonly int _fallarEnLlamada;
            private readonly Dictionary<Type, object> _wrappers = new();

            public QueryFallibleUnitOfWork(IUnitOfWork inner, Type tipo, int fallarEnLlamada)
            {
                _inner = inner;
                _tipo = tipo;
                _fallarEnLlamada = fallarEnLlamada;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == _tipo)
                {
                    if (!_wrappers.TryGetValue(typeof(T), out var wrapper))
                    {
                        wrapper = new QueryFallibleRepository<T>(
                            _inner.Repository<T>(),
                            _fallarEnLlamada);
                        _wrappers[typeof(T)] = wrapper;
                    }

                    return (IGenericRepository<T>)wrapper;
                }

                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private sealed class QueryFallibleRepository<T> : IGenericRepository<T> where T : class
        {
            private readonly IGenericRepository<T> _inner;
            private readonly int _fallarEnLlamada;
            private int _llamadas;

            public QueryFallibleRepository(IGenericRepository<T> inner, int fallarEnLlamada)
            {
                _inner = inner;
                _fallarEnLlamada = fallarEnLlamada;
            }

            public IQueryable<T> Query()
            {
                _llamadas++;
                if (_llamadas == _fallarEnLlamada)
                    throw new InvalidOperationException("fallo simulado de consulta");

                return _inner.Query();
            }

            public Task<T?> GetAsync(System.Linq.Expressions.Expression<Func<T, bool>> filtro)
                => _inner.GetAsync(filtro);

            public Task<List<T>> GetAllAsync(System.Linq.Expressions.Expression<Func<T, bool>>? filtro = null)
                => _inner.GetAllAsync(filtro);

            public Task<T> AddAsync(T entidad) => _inner.AddAsync(entidad);

            public Task AddRangeAsync(IEnumerable<T> entidades) => _inner.AddRangeAsync(entidades);

            public Task<bool> UpdateAsync(T entidad) => _inner.UpdateAsync(entidad);

            public Task<bool> UpdateRangeAsync(IEnumerable<T> entidades) => _inner.UpdateRangeAsync(entidades);

            public Task<bool> DeleteAsync(T entidad) => _inner.DeleteAsync(entidad);

            public Task<bool> DeleteRangeAsync(IEnumerable<T> entidades) => _inner.DeleteRangeAsync(entidades);

            public Task<T?> GetByIdAsync(object id) => _inner.GetByIdAsync(id);

            public Task<bool> DeleteByIdAsync(object id) => _inner.DeleteByIdAsync(id);
        }

        private sealed class SaveSequenceUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly int _callNumber;
            private readonly bool _throwOnCall;
            private int _calls;

            public SaveSequenceUnitOfWork(IUnitOfWork inner, int callNumber, bool throwOnCall)
            {
                _inner = inner;
                _callNumber = callNumber;
                _throwOnCall = throwOnCall;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _calls++;
                if (_calls == _callNumber)
                {
                    if (_throwOnCall)
                        throw new InvalidOperationException("fallo simulado de guardado");

                    return Task.FromResult(0);
                }

                return _inner.SaveAsync();
            }
        }
    }
}
