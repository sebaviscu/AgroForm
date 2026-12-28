using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class LicenciaServiceCoberturaExtraTests : ServiceTestBase
    {
        private static IUserContext CrearSuperAdmin(int? idLicencia = null)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IsSuperAdmin).Returns(true);
            mock.SetupGet(u => u.UserName).Returns("root");
            mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.IsAuthenticated).Returns(true);
            mock.SetupGet(u => u.IsSimulating).Returns(false);
            mock.SetupGet(u => u.User).Returns(new UserAuth
            {
                IdUsuario = 1,
                IdLicencia = idLicencia,
                IdRol = Roles.SuperAdmin,
                UserName = "root",
                Moneda = Monedas.Peso
            });
            return mock.Object;
        }

        private static IUserContext CrearUsuarioLicencia(int idLicencia = 1)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            mock.SetupGet(u => u.UserName).Returns("user");
            mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            mock.SetupGet(u => u.IdUsuario).Returns(7);
            mock.SetupGet(u => u.IsAuthenticated).Returns(true);
            mock.SetupGet(u => u.IsSimulating).Returns(false);
            mock.SetupGet(u => u.User).Returns(new UserAuth
            {
                IdUsuario = 7,
                IdLicencia = idLicencia,
                IdRol = Roles.Operador,
                UserName = "user",
                Moneda = Monedas.Peso
            });
            return mock.Object;
        }

        private LicenciaService CrearServicio(
            IUserContext user,
            ISesionInvalidacionService? invalidacion = null,
            IUnitOfWork? unitOfWork = null,
            ITenantScopeAccessor? accessor = null)
            => new(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Licencia>>.Instance,
                user,
                accessor ?? TenantAccessor,
                invalidacion);

        private static PlanLicencia Plan(int id, string codigo, bool activo = true, int diasPrueba = 0)
            => new()
            {
                Id = id,
                Codigo = codigo,
                Nombre = codigo,
                Activo = activo,
                PrecioMensual = codigo == PlanLicencia.CodigoGratuito ? 0 : 29900m,
                PeriodicidadMeses = 1,
                DiasPrueba = diasPrueba
            };

        [Fact]
        public async Task GetAllAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            var service = GetService<ILicenciaService>();
            DbContext.Dispose();

            // Act
            var result = await service.GetAllAsync();

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudieron leer los registros.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_PropiaSinFilaEnBase_DevuelveNotFound()
        {
            // Arrange
            var service = CrearServicio(CrearUsuarioLicencia(1));

            // Act
            var result = await service.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró la licencia", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_SuperAdminInexistente_DevuelveNotFound()
        {
            // Arrange
            var service = CrearServicio(CrearSuperAdmin());

            // Act
            var result = await service.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró la licencia", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            var service = CrearServicio(CrearUsuarioLicencia(1));
            DbContext.Dispose();

            // Act
            var result = await service.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al leer la licencia.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_UsuarioLicenciaConScopeSistema_LeeLaPropia()
        {
            // Arrange
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Propia", Activo = true });
            var service = CrearServicio(CrearUsuarioLicencia(1));

            // Act
            using (TenantAccessor.BeginSystemScope("test lectura propia"))
            {
                var result = await service.GetByIdAsync(1);

                // Assert
                Assert.True(result.Success, result.ErrorMessage);
                Assert.Equal(1, result.Data!.Id);
                Assert.Equal("Propia", result.Data.RazonSocial);
            }
        }

        [Fact]
        public async Task ObtenerParaLoginAsync_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            var service = CrearServicio(Mock.Of<IUserContext>());
            DbContext.Dispose();

            // Act
            using (TenantAccessor.BeginScope(new TenantScope(1, null, 1, "login", esSuperAdmin: false)))
            {
                var result = await service.ObtenerParaLoginAsync(1);

                // Assert
                Assert.False(result.Success);
                Assert.Equal("DATABASE_ERROR", result.ErrorCode);
                Assert.Equal("Ocurrió un problema al leer la licencia.", result.ErrorMessage);
            }
        }

        [Fact]
        public async Task DeletePagoLicencia_ErrorDeBase_DevuelveDatabaseError()
        {
            // Arrange
            var service = GetService<ILicenciaService>();
            DbContext.Dispose();

            // Act
            var result = await service.DeletePagoLicencia(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrio un error al eliminar el pago.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreatePagarLicencia_SuperAdmin_RegistraPagoDeOtraLicencia()
        {
            // Arrange
            var service = CrearServicio(CrearSuperAdmin());
            var pago = new PagoLicencia
            {
                IdLicencia = 2,
                TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                Precio = 2000m,
                Fecha = TimeHelper.GetArgentinaTime()
            };

            // Act
            var result = await service.CreatePagarLicencia(pago);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            using (TenantAccessor.BeginSystemScope("assert pago otra licencia"))
            {
                var guardado = await DbContext.PagoLicencias.AsNoTracking().SingleAsync(p => p.IdLicencia == 2);
                Assert.Equal(2000m, guardado.Precio);
            }
        }

        [Fact]
        public async Task DeletePagoLicencia_SuperAdmin_EliminaPagoDeOtraLicencia()
        {
            // Arrange
            var pago = new PagoLicencia
            {
                Id = 10,
                IdLicencia = 2,
                TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                Precio = 2000m,
                Fecha = TimeHelper.GetArgentinaTime()
            };
            await AddTestDataAsync(pago);
            var service = CrearServicio(CrearSuperAdmin());

            // Act
            var result = await service.DeletePagoLicencia(10);

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            using (TenantAccessor.BeginSystemScope("assert pago eliminado"))
            {
                Assert.False(await DbContext.PagoLicencias.AsNoTracking().AnyAsync(p => p.Id == 10));
            }
        }

        [Fact]
        public async Task UpdateAsync_CambiaEstadoYPlanConFalloAuditoria_InvalidaLicenciaYDevuelveDatabaseError()
        {
            // Arrange
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoGratuito));
            await AddTestDataAsync(Plan(2, PlanLicencia.CodigoPremium));
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia plan",
                Activo = true,
                EsPrueba = false,
                EsPlanGratuito = true,
                IdPlan = 1
            });
            var invalidacion = new Mock<ISesionInvalidacionService>();
            invalidacion.Setup(i => i.InvalidarLicenciaAsync(It.IsAny<int>()))
                .Returns(Task.CompletedTask);
            var uow = new SaveSequenceUnitOfWork(GetService<IUnitOfWork>(), callNumber: 2);
            var service = CrearServicio(CrearSuperAdmin(), invalidacion.Object, uow);

            // Act
            var result = await service.UpdateAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia plan editada",
                Activo = false,
                IdPlan = 2
            });

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo actualizar el registro.", result.ErrorMessage);
            invalidacion.Verify(i => i.InvalidarLicenciaAsync(1), Times.Once);
        }

        [Fact]
        public async Task UpdateRangeAsync_ErrorAlLeerEstadoPrevio_ContinuaYActualiza()
        {
            // Arrange
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Original",
                Activo = true
            });
            var uow = new QueryFallibleUnitOfWork(GetService<IUnitOfWork>(), typeof(Licencia), fallarEnLlamada: 1);
            var service = CrearServicio(CrearSuperAdmin(), unitOfWork: uow);

            // Act
            var result = await service.UpdateRangeAsync(new List<Licencia>
            {
                new()
                {
                    Id = 1,
                    RazonSocial = "Actualizada en rango",
                    Activo = true
                }
            });

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardada = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal("Actualizada en rango", guardada.RazonSocial);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_PlanPremiumConPrueba_AsignaFechaFinPrueba()
        {
            // Arrange
            await AddTestDataAsync(Plan(2, PlanLicencia.CodigoPremium, activo: true, diasPrueba: 15));
            var service = GetService<ILicenciaService>();
            var antes = TimeHelper.GetArgentinaTime();

            // Act
            var result = await service.CreateLicenseWithAdminAsync(
                new Licencia
                {
                    RazonSocial = "Empresa Prueba",
                    Activo = true,
                    EsPrueba = true,
                    IdPlan = 2
                },
                "Admin Prueba",
                "admin-prueba-plan@test.local",
                "Password123!");

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(result.Data!.EsPlanGratuito);
            Assert.Equal(2, result.Data.IdPlan);
            Assert.NotNull(result.Data.FechaFinPrueba);
            var despues = TimeHelper.GetArgentinaTime();
            Assert.InRange(
                result.Data.FechaFinPrueba!.Value.Date,
                antes.AddDays(15).Date,
                despues.AddDays(15).Date);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_PlanInactivo_RechazaYNoCreaLicencia()
        {
            // Arrange
            await AddTestDataAsync(Plan(3, "Inactivo", activo: false));
            var service = GetService<ILicenciaService>();

            // Act
            var result = await service.CreateLicenseWithAdminAsync(
                new Licencia
                {
                    RazonSocial = "Empresa Inactiva",
                    Activo = true,
                    IdPlan = 3
                },
                "Admin Inactivo",
                "admin-inactivo@test.local",
                "Password123!");

            // Assert
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Licencias.CountAsync());
        }

        [Fact]
        public async Task SesionInvalidacionService_IdsNoPositivos_NoInvalidanCache()
        {
            // Arrange
            var cache = GetService<IMemoryCache>();
            var service = new SesionInvalidacionService(
                GetService<IUnitOfWork>(),
                TenantAccessor,
                cache,
                NullLogger<SesionInvalidacionService>.Instance);
            var claveCero = UtilidadService.ObtenerClaveCacheSesion(0);
            var claveNegativa = UtilidadService.ObtenerClaveCacheSesion(-1);
            var claveUno = UtilidadService.ObtenerClaveCacheSesion(1);
            cache.Set(claveCero, "a");
            cache.Set(claveNegativa, "b");
            cache.Set(claveUno, "c");

            // Act
            service.InvalidarUsuario(0);
            service.InvalidarUsuario(-1);
            await service.InvalidarLicenciaAsync(0);
            await service.InvalidarLicenciaAsync(-1);

            // Assert
            Assert.True(cache.TryGetValue(claveCero, out _));
            Assert.True(cache.TryGetValue(claveNegativa, out _));
            Assert.True(cache.TryGetValue(claveUno, out _));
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
            private int _calls;

            public SaveSequenceUnitOfWork(IUnitOfWork inner, int callNumber)
            {
                _inner = inner;
                _callNumber = callNumber;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _calls++;
                if (_calls == _callNumber)
                    throw new InvalidOperationException("fallo simulado de guardado");

                return _inner.SaveAsync();
            }
        }
    }
}
