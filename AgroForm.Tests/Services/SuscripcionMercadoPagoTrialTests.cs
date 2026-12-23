using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class SuscripcionMercadoPagoTrialTests : SuscripcionMercadoPagoTestBase
    {
        private async Task SembrarPruebaConSuscripcionAsync(string estadoSuscripcion)
        {
            await AgregarPlanAsync(1, PlanLicencia.CodigoGratuito, "Gratuito", 0m, 1, true, 1);
            await AgregarPlanAsync(2, PlanLicencia.CodigoPremium, "Premium", 29900m, 1, true, 2);
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Prueba Premium",
                Activo = true,
                EsPrueba = true,
                FechaFinPrueba = TimeHelper.GetArgentinaTime().AddDays(-1),
                EsPlanGratuito = true,
                IdPlan = 1
            });
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-trial",
                externalReference: "licencia-1-trial", estado: estadoSuscripcion));
        }

        [Fact]
        public async Task PreapprovalAutorizado_LimpiaPruebaVencidaYActivaPlanPago()
        {
            await SembrarPruebaConSuscripcionAsync("pending");
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-trial", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-trial",
                    Estado = "authorized",
                    ExternalReference = "licencia-1-trial",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = TimeHelper.GetArgentinaTime()
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(new ProcesarWebhookRequest
            {
                Tipo = "subscription_preapproval",
                ResourceId = "pre-trial",
                EventId = "evt-trial-1",
                Accion = "updated",
                Payload = "{\"id\":1}"
            });

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(licencia.Activo);
            Assert.False(licencia.EsPrueba);
            Assert.Null(licencia.FechaFinPrueba);
            Assert.False(licencia.EsPlanGratuito);
            Assert.Equal(2, licencia.IdPlan);
        }

        [Fact]
        public async Task PagoAprobado_LimpiaPruebaVencidaYActivaPlanPago()
        {
            await SembrarPruebaConSuscripcionAsync("authorized");
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-trial", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-trial",
                    PreapprovalId = "pre-trial",
                    Estado = "approved",
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1)
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(new ProcesarWebhookRequest
            {
                Tipo = "subscription_authorized_payment",
                ResourceId = "auth-trial",
                EventId = "evt-trial-2",
                Accion = "updated",
                Payload = "{\"id\":1}"
            });

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(licencia.Activo);
            Assert.False(licencia.EsPrueba);
            Assert.Null(licencia.FechaFinPrueba);
            Assert.Equal(2, licencia.IdPlan);
        }
    }
}
