using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SuscripcionMercadoPagoPeriodoRespaldoTests : SuscripcionMercadoPagoTestBase
    {
        private async Task SembrarBaseAsync()
        {
            await AgregarPlanAsync(1, PlanLicencia.CodigoGratuito, "Gratuito", 0m, 1, true, 1);
            await AgregarPlanAsync(2, PlanLicencia.CodigoPremium, "Premium", 29900m, 1, true, 2);
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
        }

        private static ProcesarWebhookRequest Evento(string tipo, string resourceId, string eventId) => new()
        {
            Tipo = tipo,
            ResourceId = resourceId,
            EventId = eventId,
            Accion = "updated",
            Payload = "{\"id\":1}"
        };

        [Fact]
        public async Task PreapprovalAutorizadoSinPago_UsaFechaProximoPagoComoFinDePeriodo()
        {
            await SembrarBaseAsync();
            var proximoPago = new DateTime(2027, 1, 23, 10, 0, 0);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-sin-pago", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-sin-pago", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-sin-pago",
                    Estado = "authorized",
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = new DateTime(2026, 12, 23, 10, 0, 0),
                    FechaProximoPago = proximoPago
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(
                Evento("subscription_preapproval", "pre-sin-pago", "evt-sin-pago-1"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(proximoPago, suscripcion.FechaFinPeriodo);
        }

        [Fact]
        public async Task PreapprovalAutorizadoSinProximoPago_UsaInicioMasFrecuencia()
        {
            await SembrarBaseAsync();
            var inicio = new DateTime(2026, 12, 23, 10, 0, 0);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-inicio", estado: "pending", frecuencia: 3));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-inicio", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-inicio",
                    Estado = "authorized",
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 3,
                    FechaInicio = inicio,
                    FechaProximoPago = null
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(
                Evento("subscription_preapproval", "pre-inicio", "evt-inicio-1"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(inicio.AddMonths(3), suscripcion.FechaFinPeriodo);
        }

        [Fact]
        public async Task PagoRechazadoDurantePeriodoPagado_CalculaGraciaDesdeFinDePeriodo()
        {
            await SembrarBaseAsync();
            var finPeriodo = new DateTime(2027, 1, 23, 10, 0, 0);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-rechazo-temprano",
                estado: "authorized", fechaFinPeriodo: finPeriodo));
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-rechazo", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-rechazo",
                    PreapprovalId = "pre-rechazo-temprano",
                    Estado = "rejected",
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = finPeriodo.AddMonths(1)
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true), CrearConfig(graciaDias: 5));
            var result = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-rechazo", "evt-rechazo-temprano"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(finPeriodo.AddDays(5), suscripcion.GraciaHasta);
        }

        [Fact]
        public async Task PreapprovalPendingCanceladoSinPago_NoAsignaPeriodoYSuspendeLicencia()
        {
            await SembrarBaseAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-pend-cancel", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-pend-cancel", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-pend-cancel",
                    Estado = "cancelled",
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = ahora,
                    FechaProximoPago = ahora.AddMonths(1)
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(
                Evento("subscription_preapproval", "pre-pend-cancel", "evt-pend-cancel"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.Id == 10);
            Assert.Equal("cancelled", suscripcion.Estado);
            Assert.Null(suscripcion.FechaFinPeriodo);
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task PreapprovalPendingExpiradoSinPago_NoAsignaPeriodoYSuspendeLicencia()
        {
            await SembrarBaseAsync();
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-pend-exp", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-pend-exp", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-pend-exp",
                    Estado = "expired",
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = TimeHelper.GetArgentinaTime()
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(
                Evento("subscription_preapproval", "pre-pend-exp", "evt-pend-exp"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.Id == 10);
            Assert.Equal("expired", suscripcion.Estado);
            Assert.Null(suscripcion.FechaFinPeriodo);
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Theory]
        [InlineData("authorized", null, true)]
        [InlineData("authorized", 10, true)]
        [InlineData("authorized", -1, true)]
        [InlineData("authorized", -10, false)]
        [InlineData("paused", null, true)]
        [InlineData("paused", 10, true)]
        [InlineData("paused", -1, true)]
        [InlineData("paused", -10, false)]
        [InlineData("cancelled", 10, true)]
        [InlineData("expired", 10, true)]
        [InlineData("cancelled", -10, false)]
        [InlineData("expired", -10, false)]
        [InlineData("cancelled", null, false)]
        [InlineData("pending", null, false)]
        [InlineData("desconocido", null, false)]
        public async Task PreapprovalPendingCancelado_RespetaOtraSuscripcionDeLaLicencia(
            string estadoOtra,
            int? diasFinPeriodo,
            bool esperaActiva)
        {
            await SembrarBaseAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 9, idLicencia: 1, idPlan: 2, preapprovalId: "pre-otra",
                estado: estadoOtra,
                fechaFinPeriodo: diasFinPeriodo.HasValue ? ahora.AddDays(diasFinPeriodo.Value) : null));
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-pend-cancel", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-pend-cancel", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-pend-cancel",
                    Estado = "cancelled",
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = ahora
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(Evento(
                "subscription_preapproval", "pre-pend-cancel", $"evt-otra-{estadoOtra}-{diasFinPeriodo}"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(esperaActiva, (await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task PreapprovalPendingCanceladoEnPlanGratuito_MantieneLicenciaActiva()
        {
            await SembrarBaseAsync();
            using (TenantAccessor.BeginSystemScope("test"))
            {
                var licencia = await DbContext.Licencias.SingleAsync(l => l.Id == 1);
                licencia.EsPlanGratuito = true;
                await DbContext.SaveChangesAsync();
            }
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-pend-gratis", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-pend-gratis", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-pend-gratis",
                    Estado = "cancelled",
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = TimeHelper.GetArgentinaTime()
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(
                Evento("subscription_preapproval", "pre-pend-gratis", "evt-pend-gratis"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task PreapprovalPendingCanceladoConLicenciaEnPrueba_MantieneAccesoHastaFinPrueba()
        {
            await SembrarBaseAsync();
            var ahora = TimeHelper.GetArgentinaTime();
            using (TenantAccessor.BeginSystemScope("test"))
            {
                var licencia = await DbContext.Licencias.SingleAsync(l => l.Id == 1);
                licencia.EsPrueba = true;
                licencia.FechaFinPrueba = ahora.AddDays(5);
                await DbContext.SaveChangesAsync();
            }
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-pend-cancel", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-pend-cancel", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-pend-cancel",
                    Estado = "cancelled",
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    FechaInicio = ahora
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(
                Evento("subscription_preapproval", "pre-pend-cancel", "evt-pend-trial"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }

        [Fact]
        public async Task ReintentoDePagoRechazadoConDistintoEventKey_NoRecalculaNiPisaGracia()
        {
            await SembrarBaseAsync();
            await AddTestDataAsync(new Usuario
            {
                Id = 10, IdLicencia = 1, Nombre = "Admin", Email = "admin@test.local",
                Rol = Roles.Administrador, Activo = true, EmailConfirmed = true
            });
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-rej",
                estado: "authorized", fechaFinPeriodo: TimeHelper.GetArgentinaTime().AddDays(-2)));
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-rej", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-rej",
                    PreapprovalId = "pre-rej",
                    Estado = "rejected",
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime()
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true), CrearConfig(graciaDias: 5));
            var primero = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-rej", "evt-rej-1"));
            Assert.True(primero.Success, primero.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.NotNull((await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync()).GraciaHasta);

            using (TenantAccessor.BeginSystemScope("test"))
            {
                var suscripcion = await DbContext.SuscripcionesMercadoPago.SingleAsync();
                suscripcion.GraciaHasta = new DateTime(2027, 1, 1);
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();

            var segundo = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-rej", "evt-rej-2"));
            Assert.True(segundo.Success, segundo.ErrorMessage);
            Assert.True(segundo.Data!.Duplicado);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(new DateTime(2027, 1, 1),
                (await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync()).GraciaHasta);
            Assert.Equal(1, await DbContext.Notificaciones.CountAsync());
            Assert.Equal(1, await DbContext.AuditoriasAdmin.CountAsync());

            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-ok", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-ok",
                    PreapprovalId = "pre-rej",
                    Estado = "approved",
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1)
                });
            var aprobado = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-ok", "evt-ok-1"));
            Assert.True(aprobado.Success, aprobado.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Null((await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync()).GraciaHasta);

            var tercero = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-rej", "evt-rej-3"));
            Assert.True(tercero.Success, tercero.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            Assert.Null((await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync()).GraciaHasta);
        }

        [Fact]
        public async Task ReintentoDePagoAprobadoConDistintoEventKey_NoRetrocedePeriodoNiReactivar()
        {
            await SembrarBaseAsync();
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-ok",
                estado: "authorized", fechaFinPeriodo: TimeHelper.GetArgentinaTime().AddDays(5)));
            var ahora = TimeHelper.GetArgentinaTime();
            var periodo1 = ahora.AddMonths(1);
            var periodo2 = ahora.AddMonths(2);
            var pago1 = new MercadoPagoPagoDto
            {
                Id = "pay-ok-1", PreapprovalId = "pre-ok", Estado = "approved",
                Importe = 29900m, Moneda = "ARS", FechaPago = ahora,
                PeriodoDesde = ahora, PeriodoHasta = periodo1, ProximoPago = periodo1
            };
            var pago2 = new MercadoPagoPagoDto
            {
                Id = "pay-ok-2", PreapprovalId = "pre-ok", Estado = "approved",
                Importe = 29900m, Moneda = "ARS", FechaPago = ahora,
                PeriodoDesde = periodo1, PeriodoHasta = periodo2, ProximoPago = periodo2
            };
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-ok-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pago1);
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-ok-2", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pago2);

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            Assert.True((await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-ok-1", "evt-ok-1"))).Success);
            Assert.True((await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-ok-2", "evt-ok-2"))).Success);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(periodo2,
                (await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync()).FechaFinPeriodo);

            // Simula licencia suspendida y reintento del primer pago aprobado.
            using (TenantAccessor.BeginSystemScope("test"))
            {
                var licencia = await DbContext.Licencias.SingleAsync(l => l.Id == 1);
                licencia.Activo = false;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-ok-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pago1);
            var reintento = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-ok-1", "evt-ok-1-retry"));

            Assert.True(reintento.Success, reintento.ErrorMessage);
            Assert.True(reintento.Data!.Duplicado);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(periodo2,
                (await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync()).FechaFinPeriodo);
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
        }
        [Fact]
        public async Task PagosAprobadosDistintosEnOrdenInverso_NoRetrocedePeriodoNiReactiva()
        {
            await SembrarBaseAsync();
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-orden",
                estado: "authorized", fechaFinPeriodo: TimeHelper.GetArgentinaTime().AddDays(5)));
            var ahora = TimeHelper.GetArgentinaTime();
            var periodo1 = ahora.AddMonths(1);
            var periodo2 = ahora.AddMonths(2);
            var pagoViejo = new MercadoPagoPagoDto
            {
                Id = "pay-viejo", PreapprovalId = "pre-orden", Estado = "approved",
                Importe = 29900m, Moneda = "ARS", FechaPago = ahora,
                PeriodoDesde = ahora, PeriodoHasta = periodo1, ProximoPago = periodo1
            };
            var pagoNuevo = new MercadoPagoPagoDto
            {
                Id = "pay-nuevo", PreapprovalId = "pre-orden", Estado = "approved",
                Importe = 29900m, Moneda = "ARS", FechaPago = ahora,
                PeriodoDesde = ahora, PeriodoHasta = periodo2, ProximoPago = periodo2
            };
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-viejo", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pagoViejo);
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-nuevo", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pagoNuevo);
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            Assert.True((await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-nuevo", "evt-nuevo-1"))).Success);
            var viejo = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-viejo", "evt-viejo-1"));

            Assert.True(viejo.Success, viejo.ErrorMessage);
            Assert.False(viejo.Data!.Duplicado);
            DbContext.ChangeTracker.Clear();
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(periodo2, suscripcion.FechaFinPeriodo);
            Assert.Equal(periodo2, suscripcion.FechaProximoPago);
            Assert.Equal(2, await DbContext.PagosSuscripcion.CountAsync());
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);

            // Licencia suspendida y gracia posterior: otro pago viejo no reactiva
            // ni borra la gracia.
            var gracia = ahora.AddDays(3);
            using (TenantAccessor.BeginSystemScope("test"))
            {
                var licencia = await DbContext.Licencias.SingleAsync(l => l.Id == 1);
                licencia.Activo = false;
                var susc = await DbContext.SuscripcionesMercadoPago.SingleAsync();
                susc.GraciaHasta = gracia;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-mas-viejo", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-mas-viejo", PreapprovalId = "pre-orden", Estado = "approved",
                    Importe = 29900m, Moneda = "ARS", FechaPago = ahora,
                    PeriodoDesde = ahora, PeriodoHasta = ahora.AddDays(10), ProximoPago = ahora.AddDays(10)
                });

            var masViejo = await service.ProcesarWebhookAsync(
                Evento("subscription_authorized_payment", "auth-mas-viejo", "evt-mas-viejo-1"));

            Assert.True(masViejo.Success, masViejo.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(periodo2, suscripcion.FechaFinPeriodo);
            Assert.Equal(periodo2, suscripcion.FechaProximoPago);
            Assert.Equal(gracia, suscripcion.GraciaHasta);
            Assert.False((await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1)).Activo);
            Assert.Equal(3, await DbContext.PagosSuscripcion.CountAsync());
        }
    }
}
