using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CampaniaServicePlanLimitTests : ServiceTestBase
    {
        private readonly ICampaniaService _service;

        public CampaniaServicePlanLimitTests()
        {
            _service = GetService<ICampaniaService>();
        }

        private async Task SembrarGratuitoConUnaCampaniaAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1, Codigo = PlanLicencia.CodigoGratuito, Nombre = "Gratuito", Activo = true,
                MaxCampos = 1, MaxHectareas = 200, MaxLotes = 10, MaxUsuarios = 1, MaxCampanias = 1
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Gratis", Activo = true, EsPlanGratuito = true, IdPlan = 1
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1, IdLicencia = 1, Nombre = "Existente", EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });
        }

        [Fact]
        public async Task CreateAsync_SegundaCampaniaEnPlanGratuito_DevuelvePlanLimit()
        {
            await SembrarGratuitoConUnaCampaniaAsync();

            var result = await _service.CreateAsync(new Campania
            {
                Nombre = "Nueva", EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_CampaniaExcedida_DevuelvePlanLimit()
        {
            await SembrarGratuitoConUnaCampaniaAsync();

            var result = await _service.CreateRangeAsync(new List<Campania>
            {
                new()
                {
                    Nombre = "Nueva", EstadosCampania = EstadosCamapaña.Planificada,
                    FechaInicio = TimeHelper.GetArgentinaTime()
                }
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_LotesAnidadosExcedenLimite_DevuelvePlanLimit()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 2, Codigo = "UnLote", Nombre = "Un lote", Activo = true,
                MaxCampos = 5, MaxHectareas = null, MaxLotes = 1, MaxUsuarios = null, MaxCampanias = null
            });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "L2", Activo = true, IdPlan = 2 });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 2, Nombre = "C", SuperficieHectareas = 100 });
            await AddTestDataAsync(new Lote { Id = 1, IdLicencia = 2, IdCampo = 1, IdCampania = 1, Nombre = "L", SuperficieHectareas = 10 });
            var user2 = new Moq.Mock<IUserContext>();
            user2.SetupGet(u => u.IdLicencia).Returns(2);
            var planService2 = new AgroForm.Business.Services.PlanLicenciaService(
                GetService<AgroForm.Data.DBContext.IUnitOfWork>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.PlanLicenciaService>.Instance,
                user2.Object,
                TenantAccessor);
            var service2 = new AgroForm.Business.Services.CampaniaService(
                GetService<AgroForm.Data.DBContext.IUnitOfWork>(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<AgroForm.Business.Services.ServiceBase<Campania>>.Instance,
                user2.Object,
                TenantAccessor,
                planService2);

            OperationResult<List<Campania>> result;
            using (TenantAccessor.BeginScope(new AgroForm.Model.Tenancy.TenantScope(2, null, 1, "test", false)))
            {
                result = await service2.CreateRangeAsync(new List<Campania>
                {
                    new()
                    {
                        Nombre = "Nueva", EstadosCampania = EstadosCamapaña.Planificada,
                        FechaInicio = TimeHelper.GetArgentinaTime(),
                        Lotes = new List<Lote> { new() { Nombre = "Lote anidado", IdCampo = 1, SuperficieHectareas = 10 } }
                    }
                });
            }

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }
    }
}
