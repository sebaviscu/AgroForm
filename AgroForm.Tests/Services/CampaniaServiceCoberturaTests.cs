using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CampaniaServiceCoberturaTests : ServiceTestBase
    {
        private readonly ICampaniaService _service;

        public CampaniaServiceCoberturaTests()
        {
            _service = GetService<ICampaniaService>();
        }

        private static IUserContext CrearUsuario(
            Roles rol,
            int? idClienteAsesor = null,
            int idLicencia = 1,
            int idCampaña = 1)
        {
            var auth = new UserAuth
            {
                IdUsuario = 5,
                IdLicencia = idLicencia,
                IdCampaña = idCampaña,
                IdRol = rol,
                IdClienteAsesor = idClienteAsesor,
                UserName = "usuario-prueba",
                Moneda = Monedas.Peso
            };

            var mock = new Mock<IUserContext>();
            mock.SetupGet(x => x.IdLicencia).Returns(idLicencia);
            mock.SetupGet(x => x.IdCampaña).Returns(idCampaña);
            mock.SetupGet(x => x.IdUsuario).Returns(5);
            mock.SetupGet(x => x.UserName).Returns("usuario-prueba");
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.IsSuperAdmin).Returns(rol == Roles.SuperAdmin);
            mock.SetupGet(x => x.User).Returns(auth);
            return mock.Object;
        }

        private static Campania NuevaCampania(int id = 1, string nombre = "Campaña", int idLicencia = 1) => new()
        {
            Id = id,
            Nombre = nombre,
            IdLicencia = idLicencia,
            EstadosCampania = EstadosCamapaña.Planificada,
            FechaInicio = new DateTime(2026, 1, 1),
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        private CampaniaService CrearService(IUserContext user, IUnitOfWork? unitOfWork = null)
            => new(
                unitOfWork ?? GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                user,
                TenantAccessor,
                GetService<IPlanLicenciaService>());

        private CampaniaService CrearServiceSinFiltro(IUserContext user)
            => new CampaniaServiceSinFiltroAlcance(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                user,
                TenantAccessor,
                GetService<IPlanLicenciaService>());

        private CampaniaService CrearServiceConGetByIdQueFalla()
            => new CampaniaServiceGetByIdThrows(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                GetService<IPlanLicenciaService>());

        private CampaniaService CrearServiceQueOcultaCampaniaEnCurso()
            => new CampaniaServiceOcultaCampaniaEnCurso(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                GetService<IPlanLicenciaService>());

        [Fact]
        public async Task OperacionesEscritura_UsuarioAcotado_DevuelvenForbidden()
        {
            var service = CrearService(CrearUsuario(Roles.Productor, idClienteAsesor: 10));
            var campania = NuevaCampania();

            var create = await service.CreateAsync(new Campania
            {
                Nombre = "Nueva",
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });
            var createRange = await service.CreateRangeAsync(new List<Campania>
            {
                new() { Nombre = "Rango", EstadosCampania = EstadosCamapaña.Planificada, FechaInicio = TimeHelper.GetArgentinaTime() }
            });
            var actualizarConLotes = await service.ActualizarConLotesAsync(1, campania, null);
            var iniciar = await service.IniciarCampania(1);
            var finalizar = await service.FinalizarCampaña(1);
            var update = await service.UpdateAsync(campania);
            var updateRange = await service.UpdateRangeAsync(new List<Campania> { campania });
            var delete = await service.DeleteAsync(1);
            var deleteRange = await service.DeleteRangeAsync(new List<int> { 1 });

            Assert.False(create.Success);
            Assert.Equal("FORBIDDEN", create.ErrorCode);
            Assert.False(createRange.Success);
            Assert.Equal("FORBIDDEN", createRange.ErrorCode);
            Assert.False(actualizarConLotes.Success);
            Assert.Equal("FORBIDDEN", actualizarConLotes.ErrorCode);
            Assert.False(iniciar.Success);
            Assert.Equal("FORBIDDEN", iniciar.ErrorCode);
            Assert.False(finalizar.Success);
            Assert.Equal("FORBIDDEN", finalizar.ErrorCode);
            Assert.False(update.Success);
            Assert.Equal("FORBIDDEN", update.ErrorCode);
            Assert.False(updateRange.Success);
            Assert.Equal("FORBIDDEN", updateRange.ErrorCode);
            Assert.False(delete.Success);
            Assert.Equal("FORBIDDEN", delete.ErrorCode);
            Assert.False(deleteRange.Success);
            Assert.Equal("FORBIDDEN", deleteRange.ErrorCode);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
        }

        [Fact]
        public async Task UpdateRangeAsync_DebeActualizarSoloDeLicenciaActual()
        {
            var fecha = new DateTime(2026, 1, 1);
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Original",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = fecha,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "usuario_original"
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Otra",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = fecha,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var result = await _service.UpdateRangeAsync(new List<Campania>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Editada",
                    EstadosCampania = EstadosCamapaña.Finalizada,
                    FechaInicio = fecha,
                    FechaFin = null,
                    IdLicencia = 99,
                    RegistrationUser = "atacante"
                }
            });

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var guardada = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Editada", guardada.Nombre);
            Assert.Equal(EstadosCamapaña.Finalizada, guardada.EstadosCampania);
            Assert.Equal(1, guardada.IdLicencia);
            Assert.Equal("usuario_original", guardada.RegistrationUser);
            var otra = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 2);
            Assert.Equal("Otra", otra.Nombre);
        }

        [Fact]
        public async Task UpdateRangeAsync_RegistroDeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = new DateTime(2026, 1, 1),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var result = await _service.UpdateRangeAsync(new List<Campania>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Hackeada",
                    EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = new DateTime(2026, 1, 1)
                }
            });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var guardada = await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Ajena", guardada.Nombre);
            Assert.Equal(2, guardada.IdLicencia);
        }

        [Fact]
        public async Task DeleteRangeAsync_DebeEliminarSoloCampaniasDeLicenciaActual()
        {
            await AddTestDataAsync(NuevaCampania(1, "Propia 1"));
            await AddTestDataAsync(NuevaCampania(2, "Propia 2"));
            await AddTestDataAsync(NuevaCampania(3, "Ajena", idLicencia: 2));

            var result = await _service.DeleteRangeAsync(new List<int> { 1, 3 });

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            Assert.Null(await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1));
            Assert.NotNull(await DbContext.Campanias.AsNoTracking().FirstOrDefaultAsync(c => c.Id == 2));
            Assert.NotNull(await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == 3));
        }

        [Fact]
        public async Task GetCurrent_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetCurrent();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetCurrentByLicencia_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetCurrentByLicencia(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_UsuarioAcotadoSinCliente_DevuelveNotFound()
        {
            await AddTestDataAsync(NuevaCampania());
            var service = CrearServiceSinFiltro(CrearUsuario(Roles.Productor, idClienteAsesor: null));

            var result = await service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task GetByIdAsync_UsuarioAcotadoSinLotesVisibles_DevuelveNotFound()
        {
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo ajeno",
                IdLicencia = 1,
                IdClienteAsesor = 11,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(NuevaCampania());
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote ajeno",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            var service = CrearServiceSinFiltro(CrearUsuario(Roles.Productor, idClienteAsesor: 10));

            var result = await service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task FinalizarCampaña_CierraCiclosActivosDeLaCampania()
        {
            var fechaOriginal = new DateTime(2025, 11, 1);
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "En curso",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 1, 1),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 1,
                IdLicencia = 1,
                FechaInicio = new DateTime(2026, 1, 10),
                FechaFin = null,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 2,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 1,
                IdLicencia = 1,
                FechaInicio = new DateTime(2026, 1, 10),
                FechaFin = fechaOriginal,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 3,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 2,
                IdLicencia = 1,
                FechaInicio = new DateTime(2026, 1, 10),
                FechaFin = null,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var result = await _service.FinalizarCampaña(1);

            Assert.True(result.Success);
            Assert.True(result.Data);
            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadosCamapaña.Finalizada, campania.EstadosCampania);
            Assert.NotNull(campania.FechaFin);
            var cicloActivo = await DbContext.CicloCultivos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.NotNull(cicloActivo.FechaFin);
            var cicloCerrado = await DbContext.CicloCultivos.AsNoTracking().SingleAsync(c => c.Id == 2);
            Assert.Equal(fechaOriginal, cicloCerrado.FechaFin);
            var cicloOtraCampania = await DbContext.CicloCultivos.AsNoTracking().SingleAsync(c => c.Id == 3);
            Assert.Null(cicloOtraCampania.FechaFin);
        }

        [Fact]
        public async Task FinalizarCampaña_CuandoFallaCerrarCiclos_RegistraErrorYFinaliza()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "En curso",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 1, 1),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            var service = CrearService(
                GetService<IUserContext>(),
                new UnitOfWorkCiclosRotos(GetService<IUnitOfWork>()));

            var result = await service.FinalizarCampaña(1);

            Assert.True(result.Success);
            Assert.True(result.Data);
            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EstadosCamapaña.Finalizada, campania.EstadosCampania);
            Assert.NotNull(campania.FechaFin);
        }

        [Fact]
        public async Task FinalizarCampaña_CuandoUpdateDevuelveSaveFailed_PropagaElError()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "En curso",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 1, 1),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            var service = CrearService(
                GetService<IUserContext>(),
                new UnitOfWorkSaveCero(GetService<IUnitOfWork>()));

            var result = await service.FinalizarCampaña(1);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task FinalizarCampaña_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            var service = CrearServiceConGetByIdQueFalla();

            var result = await service.FinalizarCampaña(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task IniciarCampania_CuandoFallaLaBase_DevuelveDatabaseError()
        {
            var service = CrearServiceConGetByIdQueFalla();

            var result = await service.IniciarCampania(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task IniciarCampania_ConflictoDeRecursos_DevuelveResourceConflict()
        {
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo compartido",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Planificada",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = new DateTime(2026, 1, 1),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "En curso",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = new DateTime(2026, 1, 1),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote 2",
                IdCampo = 1,
                IdCampania = 2,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            var service = CrearServiceQueOcultaCampaniaEnCurso();

            var result = await service.IniciarCampania(1);

            Assert.False(result.Success);
            Assert.Equal("RESOURCE_CONFLICT", result.ErrorCode);
        }

        private sealed class CampaniaServiceSinFiltroAlcance : CampaniaService
        {
            public CampaniaServiceSinFiltroAlcance(
                IUnitOfWork unitOfWork,
                ILogger<ServiceBase<Campania>> logger,
                IUserContext userContext,
                ITenantScopeAccessor tenantAccessor,
                IPlanLicenciaService planLicenciaService)
                : base(unitOfWork, logger, userContext, tenantAccessor, planLicenciaService)
            {
            }

            public override IQueryable<Campania> GetQuery() => _repository.Query();
        }

        private sealed class CampaniaServiceGetByIdThrows : CampaniaService
        {
            public CampaniaServiceGetByIdThrows(
                IUnitOfWork unitOfWork,
                ILogger<ServiceBase<Campania>> logger,
                IUserContext userContext,
                ITenantScopeAccessor tenantAccessor,
                IPlanLicenciaService planLicenciaService)
                : base(unitOfWork, logger, userContext, tenantAccessor, planLicenciaService)
            {
            }

            public override Task<OperationResult<Campania>> GetByIdAsync(int id)
                => throw new InvalidOperationException("falla simulada");
        }

        private sealed class CampaniaServiceOcultaCampaniaEnCurso : CampaniaService
        {
            public CampaniaServiceOcultaCampaniaEnCurso(
                IUnitOfWork unitOfWork,
                ILogger<ServiceBase<Campania>> logger,
                IUserContext userContext,
                ITenantScopeAccessor tenantAccessor,
                IPlanLicenciaService planLicenciaService)
                : base(unitOfWork, logger, userContext, tenantAccessor, planLicenciaService)
            {
            }

            public override IQueryable<Campania> GetQuery()
                => base.GetQuery().Where(c => c.Id != 2);
        }

        private sealed class UnitOfWorkSaveCero : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;

            public UnitOfWorkSaveCero(IUnitOfWork inner)
            {
                _inner = inner;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync() => Task.FromResult(0);
        }

        private sealed class UnitOfWorkCiclosRotos : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;

            public UnitOfWorkCiclosRotos(IUnitOfWork inner)
            {
                _inner = inner;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == typeof(CicloCultivo))
                    throw new InvalidOperationException("ciclos caidos");

                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }
    }
}
