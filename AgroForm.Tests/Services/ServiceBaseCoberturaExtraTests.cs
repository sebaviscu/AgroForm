using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ServiceBaseCoberturaExtraTests : ServiceTestBase
    {
        private sealed class GastoValidableService : ServiceBase<Gasto>
        {
            private readonly Func<Gasto, bool> _validador;

            public GastoValidableService(
                IUnitOfWork unitOfWork,
                IUserContext userContext,
                Func<Gasto, bool> validador)
                : base(unitOfWork, NullLogger<ServiceBase<Gasto>>.Instance, userContext)
            {
                _validador = validador;
            }

            public override Task<OperationResult> ValidateAsync(Gasto entity)
                => Task.FromResult(_validador(entity)
                    ? OperationResult.SuccessResult()
                    : OperationResult.Failure("Regla inválida"));
        }

        private sealed class UnitOfWorkSaveCero : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;

            public UnitOfWorkSaveCero(IUnitOfWork inner) => _inner = inner;

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => Task.FromResult(0);
        }

        private static IUserContext CrearUserMock(
            int? licencia = 1,
            int? campania = 1,
            bool superAdmin = false)
        {
            var auth = new UserAuth
            {
                UserName = "testuser",
                IdLicencia = licencia,
                IdCampaña = campania,
                IdUsuario = 1,
                IdRol = Roles.Administrador,
                Moneda = Monedas.Peso
            };
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(licencia);
            mock.SetupGet(u => u.IdCampaña).Returns(campania);
            mock.SetupGet(u => u.IsSuperAdmin).Returns(superAdmin);
            mock.SetupGet(u => u.User).Returns(auth);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("testuser");
            return mock.Object;
        }

        private ServiceBase<Gasto> CrearGastoService(IUserContext? user = null, IUnitOfWork? uow = null)
            => new(
                uow ?? GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Gasto>>.Instance,
                user ?? GetService<IUserContext>());

        private ServiceBase<Catalogo> CrearCatalogoService(IUserContext? user = null, IUnitOfWork? uow = null)
            => new(
                uow ?? GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Catalogo>>.Instance,
                user ?? GetService<IUserContext>());

        private async Task SembrarGastosAsync()
        {
            await AddTestDataAsync(new Gasto
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Uno",
                Costo = 10,
                Fecha = new DateOnly(2026, 12, 1),
                RegistrationUser = "original"
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 2,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Dos",
                Costo = 20,
                Fecha = new DateOnly(2026, 12, 2),
                RegistrationUser = "original"
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 3,
                IdLicencia = 2,
                IdCampania = 1,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Ajeno",
                Costo = 30,
                Fecha = new DateOnly(2026, 12, 3),
                RegistrationUser = "otro"
            });
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_EntidadConCampania_FiltraPorLicenciaYCampaniaActiva()
        {
            await SembrarGastosAsync();
            var service = CrearGastoService(CrearUserMock(campania: 1));

            var result = await service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            var item = Assert.Single(result.Data!);
            Assert.Equal(1, item.Id);
            Assert.Equal(1, item.IdLicencia);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_SinCampaniaActivaEnEntidadConCampania_DevuelveVacio()
        {
            await SembrarGastosAsync();
            var service = CrearGastoService(CrearUserMock(campania: null));

            var result = await service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            Assert.Empty(result.Data!);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_EntidadSinCampania_IgnoraCampaniaYDevuelveVisibles()
        {
            await AddTestDataAsync(new Catalogo
            {
                Id = 20,
                Nombre = "Global",
                Tipo = TipoCatalogoEnum.Plaga,
                IdLicencia = null
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 21,
                Nombre = "Propio",
                Tipo = TipoCatalogoEnum.Plaga,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Catalogo
            {
                Id = 22,
                Nombre = "Ajeno",
                Tipo = TipoCatalogoEnum.Plaga,
                IdLicencia = 2
            });
            var service = CrearCatalogoService(CrearUserMock(campania: null));

            var result = await service.GetAllByCamapniaAsync();

            Assert.True(result.Success);
            Assert.Equal(new[] { 20, 21 }, result.Data!.Select(c => c.Id).OrderBy(i => i).ToArray());
        }

        [Fact]
        public async Task GetAllAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();

            var result = await service.GetAllAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetAllByCamapniaAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();

            var result = await service.GetAllByCamapniaAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();

            var result = await service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_Gasto_CompletaCampaniaMonedaLicenciaYAuditoria()
        {
            var service = CrearGastoService(CrearUserMock(licencia: 1, campania: 1));
            var gasto = new Gasto
            {
                IdLicencia = null,
                IdCampania = 99,
                IdMoneda = 0,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Nuevo",
                Costo = 50,
                Fecha = new DateOnly(2026, 12, 20)
            };

            var result = await service.CreateAsync(gasto);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.Id > 0);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(1, result.Data.IdCampania);
            Assert.Equal((int)Monedas.Peso, result.Data.IdMoneda);
            Assert.Equal("testuser", result.Data.RegistrationUser);
            Assert.NotNull(result.Data.RegistrationDate);
        }

        [Fact]
        public async Task CreateAsync_CatalogoOpcional_AsignaLicenciaDelUsuario()
        {
            var service = CrearCatalogoService(CrearUserMock(licencia: 1, superAdmin: false));
            var catalogo = new Catalogo
            {
                Nombre = "Nuevo catálogo",
                Tipo = TipoCatalogoEnum.Plaga,
                IdLicencia = null
            };

            var result = await service.CreateAsync(catalogo);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.IdLicencia);
            DbContext.ChangeTracker.Clear();
            var persistido = await DbContext.Catalogos.AsNoTracking().SingleAsync(c => c.Id == result.Data.Id);
            Assert.Equal(1, persistido.IdLicencia);
        }

        [Fact]
        public async Task CreateAsync_ValidacionFalla_NoInserta()
        {
            var service = new GastoValidableService(
                GetService<IUnitOfWork>(),
                CrearUserMock(),
                _ => false);
            var gasto = new Gasto
            {
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Inválido",
                Fecha = new DateOnly(2026, 12, 20)
            };

            var result = await service.CreateAsync(gasto);

            Assert.False(result.Success);
            Assert.Equal("Regla inválida", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_SaveDevuelveCero_DevuelveSaveFailed()
        {
            var uow = new UnitOfWorkSaveCero(GetService<IUnitOfWork>());
            var service = CrearGastoService(uow: uow);
            var gasto = new Gasto
            {
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Sin guardar",
                Fecha = new DateOnly(2026, 12, 20)
            };

            var result = await service.CreateAsync(gasto);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();
            var gasto = new Gasto
            {
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Sin contexto",
                Fecha = new DateOnly(2026, 12, 20)
            };

            var result = await service.CreateAsync(gasto);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_ValidacionFallaEnSegundo_DevuelveValidationErrorYNoInserta()
        {
            var service = new GastoValidableService(
                GetService<IUnitOfWork>(),
                CrearUserMock(),
                g => g.Costo > 0);
            var lista = new List<Gasto>
            {
                new() { TipoGasto = TipoGastoEnum.Otros, Observacion = "Ok", Costo = 10, Fecha = new DateOnly(2026, 12, 20) },
                new() { TipoGasto = TipoGastoEnum.Otros, Observacion = "Mal", Costo = 0, Fecha = new DateOnly(2026, 12, 20) }
            };

            var result = await service.CreateRangeAsync(lista);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("Regla inválida", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_SaveDevuelveCero_DevuelveSaveFailed()
        {
            var uow = new UnitOfWorkSaveCero(GetService<IUnitOfWork>());
            var service = CrearGastoService(uow: uow);
            var lista = new List<Gasto>
            {
                new() { TipoGasto = TipoGastoEnum.Otros, Observacion = "Rango", Fecha = new DateOnly(2026, 12, 20) }
            };

            var result = await service.CreateRangeAsync(lista);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();
            var lista = new List<Gasto>
            {
                new() { TipoGasto = TipoGastoEnum.Otros, Observacion = "Rango", Fecha = new DateOnly(2026, 12, 20) }
            };

            var result = await service.CreateRangeAsync(lista);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_ListaValida_AsignaCampaniaLicenciaYAuditoria()
        {
            var service = CrearGastoService(CrearUserMock(licencia: 1, campania: 1));
            var lista = new List<Gasto>
            {
                new() { IdCampania = 99, TipoGasto = TipoGastoEnum.Otros, Observacion = "A", Fecha = new DateOnly(2026, 12, 20) },
                new() { IdCampania = 88, TipoGasto = TipoGastoEnum.Otros, Observacion = "B", Fecha = new DateOnly(2026, 12, 21) }
            };

            var result = await service.CreateRangeAsync(lista);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Count);
            Assert.All(result.Data, g =>
            {
                Assert.True(g.Id > 0);
                Assert.Equal(1, g.IdCampania);
                Assert.Equal(1, g.IdLicencia);
                Assert.Equal("testuser", g.RegistrationUser);
                Assert.NotNull(g.RegistrationDate);
            });
        }

        [Fact]
        public async Task UpdateAsync_ValidacionFalla_DevuelveValidationErrorYNoGuarda()
        {
            await SembrarGastosAsync();
            var service = new GastoValidableService(
                GetService<IUnitOfWork>(),
                CrearUserMock(),
                g => g.Costo >= 0);
            var payload = new Gasto
            {
                Id = 1,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Negativo",
                Costo = -5,
                Fecha = new DateOnly(2026, 12, 20)
            };

            var result = await service.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("Regla inválida", result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var persistido = await DbContext.Gastos.AsNoTracking().SingleAsync(g => g.Id == 1);
            Assert.Equal(10, persistido.Costo);
            Assert.Equal("Uno", persistido.Observacion);
        }

        [Fact]
        public async Task UpdateAsync_SaveDevuelveCero_DevuelveSaveFailed()
        {
            await SembrarGastosAsync();
            var uow = new UnitOfWorkSaveCero(GetService<IUnitOfWork>());
            var service = CrearGastoService(uow: uow);
            var payload = new Gasto
            {
                Id = 1,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Cambio",
                Costo = 15,
                Fecha = new DateOnly(2026, 12, 20)
            };

            var result = await service.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();
            var payload = new Gasto
            {
                Id = 1,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Cambio",
                Fecha = new DateOnly(2026, 12, 20)
            };

            var result = await service.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateRangeAsync_IncluyeCatalogoGlobalConUsuarioDeLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(new Catalogo
            {
                Id = 30,
                Nombre = "Global original",
                Tipo = TipoCatalogoEnum.Plaga,
                IdLicencia = null
            });
            var service = CrearCatalogoService(CrearUserMock(licencia: 1, superAdmin: false));
            var payload = new List<Catalogo>
            {
                new() { Id = 30, Nombre = "Global hackeado", Tipo = TipoCatalogoEnum.Plaga, IdLicencia = 1 }
            };

            var result = await service.UpdateRangeAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var persistido = await DbContext.Catalogos.AsNoTracking().SingleAsync(c => c.Id == 30);
            Assert.Equal("Global original", persistido.Nombre);
            Assert.Null(persistido.IdLicencia);
        }

        [Fact]
        public async Task UpdateRangeAsync_SaveDevuelveCero_DevuelveSaveFailed()
        {
            await SembrarGastosAsync();
            var uow = new UnitOfWorkSaveCero(GetService<IUnitOfWork>());
            var service = CrearGastoService(uow: uow);
            var payload = new List<Gasto>
            {
                new() { Id = 1, TipoGasto = TipoGastoEnum.Otros, Observacion = "Cambio", Costo = 15, Fecha = new DateOnly(2026, 12, 20) }
            };

            var result = await service.UpdateRangeAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateRangeAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();
            var payload = new List<Gasto>
            {
                new() { Id = 1, TipoGasto = TipoGastoEnum.Otros, Observacion = "Cambio", Fecha = new DateOnly(2026, 12, 20) }
            };

            var result = await service.UpdateRangeAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateRangeAsync_Gasto_ActualizaMutablesYConservaTenantYAuditoria()
        {
            await SembrarGastosAsync();
            var service = CrearGastoService(CrearUserMock(licencia: 1, campania: 1));
            var payload = new List<Gasto>
            {
                new()
                {
                    Id = 2,
                    IdLicencia = 2,
                    IdCampania = 1,
                    TipoGasto = TipoGastoEnum.Otros,
                    Observacion = "Modificado",
                    Costo = 99,
                    Fecha = new DateOnly(2026, 12, 25),
                    RegistrationUser = "hack"
                }
            };

            var result = await service.UpdateRangeAsync(payload);

            Assert.True(result.Success, result.ErrorMessage);
            var actualizado = Assert.Single(result.Data!);
            Assert.Equal("Modificado", actualizado.Observacion);
            Assert.Equal(99, actualizado.Costo);
            Assert.Equal(2, actualizado.IdCampania);
            Assert.Equal(1, actualizado.IdLicencia);
            Assert.Equal("original", actualizado.RegistrationUser);
        }

        [Fact]
        public async Task DeleteAsync_PropioYEliminaMientrasIgnoraAjenosEInexistentes()
        {
            await SembrarGastosAsync();
            var service = CrearGastoService();

            var ajeno = await service.DeleteAsync(3);
            var inexistente = await service.DeleteAsync(99);
            var propio = await service.DeleteAsync(1);

            Assert.False(ajeno.Success);
            Assert.Equal("NOT_FOUND", ajeno.ErrorCode);
            Assert.False(inexistente.Success);
            Assert.Equal("NOT_FOUND", inexistente.ErrorCode);
            Assert.True(propio.Success, propio.ErrorMessage);
            using (TenantAccessor.BeginSystemScope("verificar borrado servicio"))
            {
                var ids = await DbContext.Gastos.AsNoTracking().Select(g => g.Id).ToListAsync();
                Assert.DoesNotContain(1, ids);
                Assert.Contains(2, ids);
                Assert.Contains(3, ids);
            }
        }

        [Fact]
        public async Task DeleteRangeAsync_IdsPropiasYAjena_EliminaSoloPropias()
        {
            await SembrarGastosAsync();
            var service = CrearGastoService();

            var result = await service.DeleteRangeAsync(new List<int> { 1, 2, 3 });

            Assert.True(result.Success, result.ErrorMessage);
            using (TenantAccessor.BeginSystemScope("verificar borrado rango servicio"))
            {
                var ids = await DbContext.Gastos.AsNoTracking().Select(g => g.Id).ToListAsync();
                Assert.Equal(new[] { 3 }, ids.ToArray());
            }
        }

        [Fact]
        public async Task DeleteRangeAsync_SinCoincidencias_DevuelveSaveFailed()
        {
            var service = CrearGastoService();

            var result = await service.DeleteRangeAsync(new List<int> { 999 });

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteRangeAsync_ContextoDispuesto_DevuelveDatabaseError()
        {
            var service = CrearGastoService();
            DbContext.Dispose();

            var result = await service.DeleteRangeAsync(new List<int> { 1 });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task RangosConListaNulaOVacia_DevuelvenValidationError()
        {
            var service = CrearGastoService();

            foreach (var result in new[]
                     {
                         await service.CreateRangeAsync(null!),
                         await service.UpdateRangeAsync(null!),
                     })
            {
                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
                Assert.Contains("obligatoria", result.ErrorMessage);
            }

            var createVacia = await service.CreateRangeAsync(new List<Gasto>());
            var updateVacia = await service.UpdateRangeAsync(new List<Gasto>());
            var deleteVacia = await service.DeleteRangeAsync(new List<int>());
            Assert.False(createVacia.Success);
            Assert.Equal("VALIDATION_ERROR", createVacia.ErrorCode);
            Assert.False(updateVacia.Success);
            Assert.Equal("VALIDATION_ERROR", updateVacia.ErrorCode);
            Assert.False(deleteVacia.Success);
            Assert.Equal("VALIDATION_ERROR", deleteVacia.ErrorCode);

            var deleteNula = await service.DeleteRangeAsync(null!);
            Assert.False(deleteNula.Success);
            Assert.Equal("VALIDATION_ERROR", deleteNula.ErrorCode);
            Assert.Contains("obligatoria", deleteNula.ErrorMessage);
        }

        [Fact]
        public void OperationResult_ToString_FormateaDatosYErrores()
        {
            Assert.Equal(
                "OperationResult<Int32>: Success=True, Data=5",
                OperationResult<int>.SuccessResult(5).ToString());
            Assert.Equal(
                "OperationResult<Int32>: Success=False, ErrorMessage=\"err\", ErrorCode=\"CODE\"",
                OperationResult<int>.Failure("err", "CODE").ToString());
            Assert.Equal(
                "OperationResult<Int32>: Success=False",
                OperationResult<int>.Failure(string.Empty, string.Empty).ToString());
            Assert.Equal(
                "OperationResult: Success=True",
                OperationResult.SuccessResult().ToString());
            Assert.Equal(
                "OperationResult: Success=False, ErrorMessage=\"boom\", ErrorCode=\"E1\"",
                OperationResult.Failure("boom", "E1").ToString());
            Assert.Equal(
                "OperationResult: Success=False",
                OperationResult.Failure(string.Empty, string.Empty).ToString());
        }
    }
}
