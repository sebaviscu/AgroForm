using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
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
    }
}
