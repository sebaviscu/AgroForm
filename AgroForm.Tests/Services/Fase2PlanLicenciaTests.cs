using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class Fase2PlanLicenciaTests : ServiceTestBase
    {
        private readonly IPlanLicenciaService _service;

        public Fase2PlanLicenciaTests()
        {
            _service = GetService<IPlanLicenciaService>();
        }

        private async Task SembrarPlanesAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1,
                Codigo = PlanLicencia.CodigoGratuito,
                Nombre = "Gratuito",
                PermiteWhatsApp = false,
                CupoWhatsAppMes = 0,
                CupoIAMes = 0,
                Activo = true,
                Orden = 1
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 2,
                Codigo = PlanLicencia.CodigoPremium,
                Nombre = "Premium",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 30,
                CupoIAMes = 30,
                Activo = true,
                Orden = 2
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 3,
                Codigo = PlanLicencia.CodigoAsesorEmpresa,
                Nombre = "Asesor/Empresa",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 100,
                CupoIAMes = 100,
                Activo = true,
                Orden = 3
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 4,
                Codigo = "SinCupo",
                Nombre = "Sin cupo",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = null,
                CupoIAMes = null,
                Activo = true,
                Orden = 4
            });
        }

        [Fact]
        public async Task PermiteWhatsAppAsync_CatalogoLegacyYNula_RespetaFlags()
        {
            await SembrarPlanesAsync();
            var uow = GetService<IUnitOfWork>();

            // Fail-closed sin licencia.
            Assert.False(await PlanCapacidades.PermiteWhatsAppAsync(uow, null));

            // Plan del catálogo: manda el flag del plan.
            Assert.False(await PlanCapacidades.PermiteWhatsAppAsync(uow, new Licencia { Id = 1, IdPlan = 1 }));
            Assert.True(await PlanCapacidades.PermiteWhatsAppAsync(uow, new Licencia { Id = 1, IdPlan = 2 }));
            Assert.True(await PlanCapacidades.PermiteWhatsAppAsync(uow, new Licencia { Id = 1, IdPlan = 3 }));
            // Plan inexistente: fail-closed.
            Assert.False(await PlanCapacidades.PermiteWhatsAppAsync(uow, new Licencia { Id = 1, IdPlan = 999 }));

            // Fallback legacy: !EsPlanGratuito.
            Assert.False(await PlanCapacidades.PermiteWhatsAppAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = true }));
            Assert.True(await PlanCapacidades.PermiteWhatsAppAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = false }));
        }

        [Fact]
        public async Task CupoWhatsAppMesAsync_CatalogoLegacyYNula_RespetaCupos()
        {
            await SembrarPlanesAsync();
            var uow = GetService<IUnitOfWork>();

            // Sin licencia: fail-closed 0.
            Assert.Equal(0, await PlanCapacidades.CupoWhatsAppMesAsync(uow, null));

            Assert.Equal(0, await PlanCapacidades.CupoWhatsAppMesAsync(uow, new Licencia { Id = 1, IdPlan = 1 }));
            Assert.Equal(30, await PlanCapacidades.CupoWhatsAppMesAsync(uow, new Licencia { Id = 1, IdPlan = 2 }));
            Assert.Equal(100, await PlanCapacidades.CupoWhatsAppMesAsync(uow, new Licencia { Id = 1, IdPlan = 3 }));
            Assert.Null(await PlanCapacidades.CupoWhatsAppMesAsync(uow, new Licencia { Id = 1, IdPlan = 4 }));
            // Plan inexistente: fail-closed 0.
            Assert.Equal(0, await PlanCapacidades.CupoWhatsAppMesAsync(uow, new Licencia { Id = 1, IdPlan = 999 }));

            // Legacy: gratuito 0; pago sin límite (null).
            Assert.Equal(0, await PlanCapacidades.CupoWhatsAppMesAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = true }));
            Assert.Null(await PlanCapacidades.CupoWhatsAppMesAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = false }));
        }

        [Fact]
        public async Task CupoIAMesAsync_CatalogoLegacyYNula_RespetaCupos()
        {
            await SembrarPlanesAsync();
            var uow = GetService<IUnitOfWork>();

            Assert.Equal(0, await PlanCapacidades.CupoIAMesAsync(uow, null));
            Assert.Equal(0, await PlanCapacidades.CupoIAMesAsync(uow, new Licencia { Id = 1, IdPlan = 1 }));
            Assert.Equal(30, await PlanCapacidades.CupoIAMesAsync(uow, new Licencia { Id = 1, IdPlan = 2 }));
            Assert.Equal(100, await PlanCapacidades.CupoIAMesAsync(uow, new Licencia { Id = 1, IdPlan = 3 }));
            Assert.Null(await PlanCapacidades.CupoIAMesAsync(uow, new Licencia { Id = 1, IdPlan = 4 }));
            Assert.Equal(0, await PlanCapacidades.CupoIAMesAsync(uow, new Licencia { Id = 1, IdPlan = 999 }));

            Assert.Equal(0, await PlanCapacidades.CupoIAMesAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = true }));
            Assert.Null(await PlanCapacidades.CupoIAMesAsync(
                uow, new Licencia { Id = 1, IdPlan = null, EsPlanGratuito = false }));
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_ExponeWhatsAppYCuposDelCatalogo()
        {
            await SembrarPlanesAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia Premium",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = 2
            });

            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            Assert.True(result.Data!.PermiteWhatsApp);
            Assert.Equal(30, result.Data.CupoWhatsAppMes);
            Assert.Equal(30, result.Data.CupoIAMes);
        }

        [Fact]
        public async Task ObtenerInfoPlanAsync_PlanGratuitoLegacy_DevuelveCeroCupos()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia gratuita legacy",
                Activo = true,
                EsPlanGratuito = true,
                IdPlan = null
            });

            var result = await _service.ObtenerInfoPlanAsync();

            Assert.True(result.Success);
            Assert.True(result.Data!.EsPlanGratuito);
            Assert.False(result.Data.PermiteWhatsApp);
            Assert.Equal(0, result.Data.CupoWhatsAppMes);
            Assert.Equal(0, result.Data.CupoIAMes);
        }

        [Fact]
        public async Task Planes_AltaYEdicion_GuardanWhatsAppYCuposYAuditan()
        {
            var creado = await _service.CreatePlanAsync(new PlanLicencia
            {
                Codigo = "WhatsAppIA",
                Nombre = "WhatsApp IA",
                PrecioMensual = 1000,
                PermiteWhatsApp = true,
                CupoWhatsAppMes = 30,
                CupoIAMes = 100,
                Activo = true
            });

            Assert.True(creado.Success, creado.ErrorMessage);
            Assert.True(creado.Data!.PermiteWhatsApp);
            Assert.Equal(30, creado.Data.CupoWhatsAppMes);
            Assert.Equal(100, creado.Data.CupoIAMes);

            var auditoriaAlta = await DbContext.AuditoriasAdmin.AsNoTracking()
                .OrderByDescending(a => a.Id).FirstAsync();
            Assert.Contains("whatsapp=True", auditoriaAlta.Detalle);
            Assert.Contains("cupoWhatsApp=30", auditoriaAlta.Detalle);
            Assert.Contains("cupoIA=100", auditoriaAlta.Detalle);

            var actualizado = await _service.UpdatePlanAsync(new PlanLicencia
            {
                Id = creado.Data.Id,
                Nombre = "WhatsApp IA editado",
                PrecioMensual = 2000,
                PermiteWhatsApp = false,
                CupoWhatsAppMes = 50,
                CupoIAMes = 200,
                Activo = true
            });

            Assert.True(actualizado.Success, actualizado.ErrorMessage);
            Assert.False(actualizado.Data!.PermiteWhatsApp);
            Assert.Equal(50, actualizado.Data.CupoWhatsAppMes);
            Assert.Equal(200, actualizado.Data.CupoIAMes);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.PlanesLicencia.AsNoTracking()
                .SingleAsync(p => p.Id == creado.Data.Id);
            Assert.False(guardado.PermiteWhatsApp);
            Assert.Equal(50, guardado.CupoWhatsAppMes);
            Assert.Equal(200, guardado.CupoIAMes);

            var auditoriaEdicion = await DbContext.AuditoriasAdmin.AsNoTracking()
                .OrderByDescending(a => a.Id).FirstAsync();
            Assert.Contains("whatsapp=False", auditoriaEdicion.Detalle);
            Assert.Contains("cupoWhatsApp=50", auditoriaEdicion.Detalle);
            Assert.Contains("cupoIA=200", auditoriaEdicion.Detalle);
        }

        [Fact]
        public async Task Planes_CuposNegativos_RechazaAltaYEdicion()
        {
            var cupoWhatsAppNegativo = await _service.CreatePlanAsync(new PlanLicencia
            {
                Codigo = "NegWA",
                Nombre = "Neg WA",
                CupoWhatsAppMes = -1
            });
            Assert.False(cupoWhatsAppNegativo.Success);
            Assert.Equal("VALIDATION_ERROR", cupoWhatsAppNegativo.ErrorCode);

            var cupoIANegativo = await _service.CreatePlanAsync(new PlanLicencia
            {
                Codigo = "NegIA",
                Nombre = "Neg IA",
                CupoIAMes = -5
            });
            Assert.False(cupoIANegativo.Success);
            Assert.Equal("VALIDATION_ERROR", cupoIANegativo.ErrorCode);

            var creado = await _service.CreatePlanAsync(new PlanLicencia
            {
                Codigo = "CuposValidos",
                Nombre = "Cupos válidos",
                PermiteWhatsApp = true,
                CupoWhatsAppMes = null,
                CupoIAMes = null,
                Activo = true
            });
            Assert.True(creado.Success, creado.ErrorMessage);
            Assert.Null(creado.Data!.CupoWhatsAppMes);
            Assert.Null(creado.Data.CupoIAMes);

            var edicionNegativa = await _service.UpdatePlanAsync(new PlanLicencia
            {
                Id = creado.Data.Id,
                Nombre = "Cupos válidos",
                CupoWhatsAppMes = -1
            });
            Assert.False(edicionNegativa.Success);
            Assert.Equal("VALIDATION_ERROR", edicionNegativa.ErrorCode);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.PlanesLicencia.AsNoTracking()
                .SingleAsync(p => p.Id == creado.Data.Id);
            Assert.Null(guardado.CupoWhatsAppMes);
            Assert.Null(guardado.CupoIAMes);
        }
    }
}
