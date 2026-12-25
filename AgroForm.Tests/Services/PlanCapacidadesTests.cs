using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PlanCapacidadesTests : ServiceTestBase
    {
        [Fact]
        public async Task PermiteMarcaAsesorAsync_LicenciaNula_FallaCerrado()
        {
            Assert.False(await PlanCapacidades.PermiteMarcaAsesorAsync(GetService<IUnitOfWork>(), null));
            Assert.Null(new SuscripcionMercadoPago().Plan);
            Assert.Null(new PagoSuscripcion().Suscripcion);
        }

        [Fact]
        public async Task PermiteMarcaAsesorAsync_PlanDelCatalogo_RespetaFlag()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1, Codigo = "SinMarca", Nombre = "Sin marca", PermiteMarcaAsesor = false, Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 2, Codigo = "ConMarca", Nombre = "Con marca", PermiteMarcaAsesor = true, Activo = true
            });

            Assert.False(await PlanCapacidades.PermiteMarcaAsesorAsync(
                GetService<IUnitOfWork>(),
                new Licencia { Id = 1, IdPlan = 1, EsPlanGratuito = false }));
            Assert.True(await PlanCapacidades.PermiteMarcaAsesorAsync(
                GetService<IUnitOfWork>(),
                new Licencia { Id = 1, IdPlan = 2, EsPlanGratuito = false }));
            Assert.False(await PlanCapacidades.PermiteMarcaAsesorAsync(
                GetService<IUnitOfWork>(),
                new Licencia { Id = 1, IdPlan = 999, EsPlanGratuito = false }));
        }

        [Fact]
        public async Task PermiteMarcaAsesorAsync_SinPlan_UsaFallbackLegacy()
        {
            var uow = GetService<IUnitOfWork>();
            Assert.False(await PlanCapacidades.PermiteMarcaAsesorAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = true }));
            Assert.True(await PlanCapacidades.PermiteMarcaAsesorAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = false }));
        }

        [Fact]
        public async Task PermiteSateliteAsync_EIA_PlanCatalogoLegacyYNula_RespetaFlags()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1, Codigo = "Sin", Nombre = "Sin", PermiteSatelite = false, PermiteIA = false, Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 2, Codigo = "Con", Nombre = "Con", PermiteSatelite = true, PermiteIA = true, Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 3, Codigo = "SoloIA", Nombre = "Solo IA", PermiteSatelite = false, PermiteIA = true, Activo = true
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Con plan sin flags", Activo = true, IdPlan = 1
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 2, RazonSocial = "Con plan con flags", Activo = true, IdPlan = 2
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 3, RazonSocial = "Con plan solo IA", Activo = true, IdPlan = 3
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 4, RazonSocial = "Legacy gratuito", Activo = true, IdPlan = null, EsPlanGratuito = true
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 5, RazonSocial = "Legacy pago", Activo = true, IdPlan = null, EsPlanGratuito = false
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 6, RazonSocial = "Plan inexistente", Activo = true, IdPlan = 999
            });

            var uow = GetService<IUnitOfWork>();
            var service = GetService<IPlanLicenciaService>();

            Assert.False(await PlanCapacidades.PermiteSateliteAsync(uow, null));
            Assert.False(await PlanCapacidades.PermiteIAAsync(uow, null));

            Assert.False(await PlanCapacidades.PermiteSateliteAsync(uow, new Licencia { Id = 1, IdPlan = 1 }));
            Assert.True(await PlanCapacidades.PermiteSateliteAsync(uow, new Licencia { Id = 1, IdPlan = 2 }));
            Assert.False(await PlanCapacidades.PermiteSateliteAsync(uow, new Licencia { Id = 1, IdPlan = 3 }));
            Assert.False(await PlanCapacidades.PermiteSateliteAsync(uow, new Licencia { Id = 1, IdPlan = 999 }));
            Assert.False(await PlanCapacidades.PermiteSateliteAsync(uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = true }));
            Assert.True(await PlanCapacidades.PermiteSateliteAsync(uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = false }));

            Assert.True(await PlanCapacidades.PermiteIAAsync(uow, new Licencia { Id = 1, IdPlan = 2 }));
            Assert.True(await PlanCapacidades.PermiteIAAsync(uow, new Licencia { Id = 1, IdPlan = 3 }));
            Assert.False(await PlanCapacidades.PermiteIAAsync(uow, new Licencia { Id = 1, IdPlan = 1 }));
            Assert.False(await PlanCapacidades.PermiteIAAsync(uow, new Licencia { Id = 1, IdPlan = 999 }));
            Assert.False(await PlanCapacidades.PermiteIAAsync(uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = true }));
            Assert.True(await PlanCapacidades.PermiteIAAsync(uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = false }));

            async Task<bool> PermiteSateliteAsync(int idLicencia)
            {
                var resultado = await service.PermiteSateliteAsync(idLicencia);
                Assert.True(resultado.Success);
                return resultado.Data;
            }

            Assert.False(await PermiteSateliteAsync(1));
            Assert.True(await PermiteSateliteAsync(2));
            Assert.False(await PermiteSateliteAsync(3));
            Assert.False(await PermiteSateliteAsync(4));
            Assert.True(await PermiteSateliteAsync(5));
            Assert.False(await PermiteSateliteAsync(6));
            Assert.False(await PermiteSateliteAsync(999));
        }

        [Fact]
        public async Task PermiteSateliteAsync_ErrorBase_FallaCerrado()
        {
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Licencia>()).Throws(new InvalidOperationException("base caída"));
            var service = new PlanLicenciaService(
                uow.Object,
                NullLogger<PlanLicenciaService>.Instance,
                Mock.Of<IUserContext>());

            var resultado = await service.PermiteSateliteAsync(1);

            Assert.False(resultado.Success);
            Assert.False(resultado.Data);
            Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
        }
    }
}
