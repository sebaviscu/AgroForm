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
    public class PlanLicenciaTrialAuditTests : ServiceTestBase
    {
        private readonly IPlanLicenciaService _planes;
        private readonly ILicenciaService _licencias;

        public PlanLicenciaTrialAuditTests()
        {
            _planes = GetService<IPlanLicenciaService>();
            _licencias = GetService<ILicenciaService>();
        }

        private static PlanLicencia Plan(int id, string codigo, int diasPrueba = 0, decimal? maxHectareas = null)
            => new()
            {
                Id = id,
                Codigo = codigo,
                Nombre = codigo,
                PrecioMensual = codigo == PlanLicencia.CodigoGratuito ? 0 : 29900,
                PeriodicidadMeses = 1,
                DiasPrueba = diasPrueba,
                MaxHectareas = maxHectareas,
                Activo = true
            };

        [Fact]
        public async Task CreateAsync_EsPruebaSinFecha_AplicaDiasPruebaDelPlan()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoPremium, diasPrueba: 30));
            var antes = TimeHelper.GetArgentinaTime();

            var result = await _licencias.CreateAsync(new Licencia
            {
                RazonSocial = "Prueba Premium",
                Activo = true,
                EsPrueba = true,
                IdPlan = 1
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data!.FechaFinPrueba);
            Assert.InRange(result.Data.FechaFinPrueba!.Value, antes.AddDays(30).AddMinutes(-1), antes.AddDays(30).AddMinutes(1));
        }

        [Fact]
        public async Task CreateAsync_EsPruebaConFechaExplicita_RespetaLaFecha()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoPremium, diasPrueba: 30));
            var fecha = new DateTime(2027, 1, 15);

            var result = await _licencias.CreateAsync(new Licencia
            {
                RazonSocial = "Prueba explícita",
                Activo = true,
                EsPrueba = true,
                FechaFinPrueba = fecha,
                IdPlan = 1
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(fecha, result.Data!.FechaFinPrueba);
        }

        [Fact]
        public async Task CreateAsync_SinPrueba_NoAplicaFechaPrueba()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoPremium, diasPrueba: 30));

            var result = await _licencias.CreateAsync(new Licencia
            {
                RazonSocial = "Sin prueba",
                Activo = true,
                IdPlan = 1
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Null(result.Data!.FechaFinPrueba);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_EsPruebaSinFecha_AplicaDiasPruebaDelPlan()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoPremium, diasPrueba: 15));
            var antes = TimeHelper.GetArgentinaTime();

            var result = await _licencias.CreateLicenseWithAdminAsync(
                new Licencia { RazonSocial = "Empresa prueba", Activo = true, EsPrueba = true, IdPlan = 1 },
                "Admin",
                "admin-prueba@test.local",
                "Password123!");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data!.FechaFinPrueba);
            Assert.InRange(result.Data.FechaFinPrueba!.Value, antes.AddDays(15).AddMinutes(-1), antes.AddDays(15).AddMinutes(1));
        }

        [Fact]
        public async Task CambiarPlanLicencia_EsPruebaSinFecha_AplicaDiasPruebaDelNuevoPlan()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoPremium, diasPrueba: 10));
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Prueba sin fecha",
                Activo = true,
                EsPrueba = true,
                EsPlanGratuito = true
            });
            var antes = TimeHelper.GetArgentinaTime();

            var result = await _planes.CambiarPlanLicenciaAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.NotNull(licencia.FechaFinPrueba);
            Assert.InRange(licencia.FechaFinPrueba!.Value, antes.AddDays(10).AddMinutes(-1), antes.AddDays(10).AddMinutes(1));
        }

        [Fact]
        public async Task AdministracionPlanes_UsuarioVacioEnAuditoria_UsaUsuarioSistema()
        {
            var super = new Mock<IUserContext>();
            super.SetupGet(u => u.IsSuperAdmin).Returns(true);
            super.SetupGet(u => u.UserName).Returns("   ");
            var servicio = new PlanLicenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<PlanLicenciaService>.Instance,
                super.Object,
                TenantAccessor);

            var creado = await servicio.CreatePlanAsync(Plan(0, "AuditoriaSistema"));

            Assert.True(creado.Success, creado.ErrorMessage);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("sistema", auditoria.Usuario);
        }

        [Fact]
        public async Task ValidarCreacionCampo_SinSuperficieConMaxHectareas_EsValida()
        {
            await AddTestDataAsync(Plan(1, "ConLimite", maxHectareas: 200));
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia", Activo = true, EsPlanGratuito = false, IdPlan = 1
            });
            await AddTestDataAsync(new Campo { Id = 1, IdLicencia = 1, Nombre = "Sin superficie", SuperficieHectareas = null });

            var result = await _planes.ValidarCreacionCampoAsync(new Campo { Nombre = "Nuevo", SuperficieHectareas = null });

            Assert.True(result.Success, result.ErrorMessage);
        }

        [Fact]
        public async Task AdministracionPlanes_RegistraAuditoriaEnAltasEdicionBajaYCambioDePlan()
        {
            var creado = await _planes.CreatePlanAsync(Plan(0, "Auditable"));
            Assert.True(creado.Success, creado.ErrorMessage);
            var plan = creado.Data!;

            Assert.True((await _planes.UpdatePlanAsync(new PlanLicencia
            {
                Id = plan.Id,
                Nombre = "Auditable editado",
                PrecioMensual = 1234,
                PeriodicidadMeses = 1,
                Activo = true
            })).Success);

            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia auditada",
                Activo = true,
                EsPlanGratuito = true
            });
            Assert.True((await _planes.CambiarPlanLicenciaAsync(1, plan.Id)).Success);
            Assert.True((await _planes.DeactivatePlanAsync(plan.Id)).Success);

            var auditorias = await DbContext.AuditoriasAdmin.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
            Assert.Equal(
                new[] { "Plan creado", "Plan actualizado", "Plan de licencia cambiado", "Plan desactivado" },
                auditorias.Select(a => a.Accion).ToArray());
            Assert.Null(auditorias[0].IdLicenciaAfectada);
            Assert.Equal(1, auditorias[2].IdLicenciaAfectada);
            Assert.All(auditorias, a => Assert.Equal("testuser", a.Usuario));
            Assert.All(auditorias, a => Assert.False(string.IsNullOrWhiteSpace(a.Detalle)));
        }
    }
}
