using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CampaniaAtomicUpdateTests : ServiceTestBase
    {
        private readonly ICampaniaService _service;

        public CampaniaAtomicUpdateTests()
        {
            _service = GetService<ICampaniaService>();
        }

        private Task SembrarLicenciaAsync(bool esPlanGratuito = false)
            => AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });

        private static Campania NuevaCampania(int id = 1, string nombre = "Campaña original") => new()
        {
            Id = id,
            Nombre = nombre,
            IdLicencia = 1,
            EstadosCampania = EstadosCamapaña.Planificada,
            FechaInicio = TimeHelper.GetArgentinaTime()
        };

        private static Lote NuevoLote(string nombre = "Lote nuevo", decimal? superficie = 10, int idCampo = 1) => new()
        {
            Nombre = nombre,
            SuperficieHectareas = superficie,
            IdCampo = idCampo,
            IdCampania = 999
        };

        [Fact]
        public async Task ActualizarConLotesAsync_PlanGratuitoExcedido_NoModificaCampaniaNiCreaLotes()
        {
            await SembrarLicenciaAsync(esPlanGratuito: true);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(NuevaCampania());
            for (var i = 1; i <= 8; i++)
            {
                await AddTestDataAsync(new Lote
                {
                    Id = i,
                    Nombre = $"Lote existente {i}",
                    IdCampo = 1,
                    IdCampania = 1,
                    IdLicencia = 1
                });
            }

            var entity = NuevaCampania(nombre: "No debe cambiar");
            var resultado = await _service.ActualizarConLotesAsync(1, entity, new List<Lote>
            {
                NuevoLote("Nuevo 1"),
                NuevoLote("Nuevo 2"),
                NuevoLote("Nuevo 3")
            });

            Assert.False(resultado.Success);
            Assert.Equal("PLAN_LIMIT", resultado.ErrorCode);
            Assert.Contains("10 lotes", resultado.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña original", campania.Nombre);
            Assert.Equal(8, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ActualizarConLotesAsync_CampoAjeno_NoModificaCampaniaNiCreaLotes()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });
            await AddTestDataAsync(NuevaCampania());

            var entity = NuevaCampania(nombre: "No debe cambiar");
            var resultado = await _service.ActualizarConLotesAsync(1, entity, new List<Lote>
            {
                NuevoLote("Lote ajeno", idCampo: 2)
            });

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("campo", resultado.ErrorMessage, StringComparison.OrdinalIgnoreCase);

            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña original", campania.Nombre);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ActualizarConLotesAsync_Exitoso_ActualizaCampaniaYCreaLotesEnCampaniaIndicada()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo real", SuperficieHectareas = 100, IdLicencia = 1 });
            var campania = NuevaCampania();
            campania.EstadosCampania = EstadosCamapaña.EnCurso;
            campania.FechaFin = new DateTime(2026, 5, 1);
            await AddTestDataAsync(campania);

            var entity = NuevaCampania(nombre: "Campaña editada");
            entity.EstadosCampania = EstadosCamapaña.Planificada;
            entity.FechaFin = null;
            var lote = NuevoLote("Lote con navegación");
            lote.Id = 55;
            lote.Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 };

            var resultado = await _service.ActualizarConLotesAsync(1, entity, new List<Lote> { lote });

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal("Campaña editada", resultado.Data!.Nombre);
            Assert.Equal(EstadosCamapaña.EnCurso, resultado.Data.EstadosCampania);
            Assert.Equal(new DateTime(2026, 5, 1), resultado.Data.FechaFin);

            DbContext.ChangeTracker.Clear();
            var campaniaGuardada = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña editada", campaniaGuardada.Nombre);
            Assert.Equal(EstadosCamapaña.EnCurso, campaniaGuardada.EstadosCampania);
            Assert.Equal(new DateTime(2026, 5, 1), campaniaGuardada.FechaFin);

            var loteGuardado = await DbContext.Lotes.AsNoTracking().SingleAsync();
            Assert.NotEqual(55, loteGuardado.Id);
            Assert.Equal(1, loteGuardado.IdCampania);
            Assert.Equal(1, loteGuardado.IdCampo);
            Assert.Equal(1, loteGuardado.IdLicencia);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task ActualizarConLotesAsync_CampaniaInexistente_DevuelveNotFound()
        {
            await SembrarLicenciaAsync();

            var resultado = await _service.ActualizarConLotesAsync(
                999, NuevaCampania(999), new List<Lote> { NuevoLote() });

            Assert.False(resultado.Success);
            Assert.Equal("NOT_FOUND", resultado.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ActualizarConLotesAsync_ListaConLoteNulo_DevuelveValidationError()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(NuevaCampania());

            var resultado = await _service.ActualizarConLotesAsync(
                1, NuevaCampania(nombre: "No debe cambiar"), new List<Lote> { null! });

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña original", campania.Nombre);
        }

        [Fact]
        public async Task ActualizarConLotesAsync_SuperficieNegativa_DevuelveValidationError()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(NuevaCampania());

            var resultado = await _service.ActualizarConLotesAsync(
                1,
                NuevaCampania(nombre: "No debe cambiar"),
                new List<Lote> { NuevoLote("Lote negativo", superficie: -5) });

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("superficie", resultado.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña original", campania.Nombre);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ActualizarConLotesAsync_EntityNula_DevuelveValidationError()
        {
            var resultado = await _service.ActualizarConLotesAsync(1, null!, new List<Lote>());

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
        }

        [Fact]
        public async Task ActualizarConLotesAsync_ConPlanQueNoValidaSuperficie_RechazaLoteNegativo()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(NuevaCampania());
            var planMock = new Mock<IPlanLicenciaService>();
            planMock
                .Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            planMock
                .Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            var service = new CampaniaService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                planMock.Object);

            var resultado = await service.ActualizarConLotesAsync(
                1,
                NuevaCampania(nombre: "No debe cambiar"),
                new List<Lote> { NuevoLote("Lote negativo", superficie: -5) });

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("superficie", resultado.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña original", campania.Nombre);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task ActualizarConLotesAsync_SinLotes_ActualizaSoloCampania()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(NuevaCampania());

            var resultado = await _service.ActualizarConLotesAsync(
                1, NuevaCampania(nombre: "Campaña editada"), null);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var campania = await DbContext.Campanias.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña editada", campania.Nombre);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        private sealed class CampaniaServiceConValidacionFallida : CampaniaService
        {
            public CampaniaServiceConValidacionFallida(
                IUnitOfWork unitOfWork,
                ILogger<ServiceBase<Campania>> logger,
                IUserContext userContext,
                ITenantScopeAccessor tenantAccessor,
                IPlanLicenciaService planLicenciaService)
                : base(unitOfWork, logger, userContext, tenantAccessor, planLicenciaService)
            {
            }

            public override Task<OperationResult> ValidateAsync(Campania entity)
                => Task.FromResult(OperationResult.Failure("Validación fallida", "VALIDATION_ERROR"));
        }

        [Fact]
        public async Task ActualizarConLotesAsync_CuandoUpdateFalla_NoCreaLotes()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(NuevaCampania());
            var service = new CampaniaServiceConValidacionFallida(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                GetService<IPlanLicenciaService>());

            var resultado = await service.ActualizarConLotesAsync(
                1, NuevaCampania(nombre: "Campaña editada"), new List<Lote> { NuevoLote() });

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        private sealed class UnitOfWorkSaveControlado : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly int? _devolverCeroEnLlamada;
            private readonly int? _lanzarEnLlamada;
            private int _llamadas;

            public UnitOfWorkSaveControlado(IUnitOfWork inner, int? devolverCeroEnLlamada = null, int? lanzarEnLlamada = null)
            {
                _inner = inner;
                _devolverCeroEnLlamada = devolverCeroEnLlamada;
                _lanzarEnLlamada = lanzarEnLlamada;
            }

            public DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

            public Task<int> SaveAsync()
            {
                _llamadas++;
                if (_lanzarEnLlamada == _llamadas)
                    throw new InvalidOperationException("Falla simulada de guardado.");
                if (_devolverCeroEnLlamada == _llamadas)
                    return Task.FromResult(0);
                return _inner.SaveAsync();
            }
        }

        [Fact]
        public async Task ActualizarConLotesAsync_CuandoSaveLotesDevuelveCero_DevuelveSaveFailed()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(NuevaCampania());
            var inner = GetService<IUnitOfWork>();
            var uow = new UnitOfWorkSaveControlado(inner, devolverCeroEnLlamada: 2);
            var user = GetService<IUserContext>();
            var service = new CampaniaService(
                uow,
                NullLogger<ServiceBase<Campania>>.Instance,
                user,
                TenantAccessor,
                new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user));

            var resultado = await service.ActualizarConLotesAsync(
                1, NuevaCampania(nombre: "Campaña editada"), new List<Lote> { NuevoLote() });

            Assert.False(resultado.Success);
            Assert.Equal("SAVE_FAILED", resultado.ErrorCode);
        }

        [Fact]
        public async Task ActualizarConLotesAsync_CuandoSaveLotesLanza_DevuelveDatabaseError()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(NuevaCampania());
            var inner = GetService<IUnitOfWork>();
            var uow = new UnitOfWorkSaveControlado(inner, lanzarEnLlamada: 2);
            var user = GetService<IUserContext>();
            var service = new CampaniaService(
                uow,
                NullLogger<ServiceBase<Campania>>.Instance,
                user,
                TenantAccessor,
                new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user));

            var resultado = await service.ActualizarConLotesAsync(
                1, NuevaCampania(nombre: "Campaña editada"), new List<Lote> { NuevoLote() });

            Assert.False(resultado.Success);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }
    }
}
