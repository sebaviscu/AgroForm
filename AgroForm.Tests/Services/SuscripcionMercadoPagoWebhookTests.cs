using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class SuscripcionMercadoPagoWebhookTests : SuscripcionMercadoPagoTestBase
    {
        private static MercadoPagoPreapprovalDto PreapprovalDto(
            string id,
            string estado,
            string? externalReference = null,
            string? preapprovalPlanId = null,
            string? payerEmail = null,
            decimal monto = 29900m,
            string moneda = "ARS",
            int frecuencia = 1,
            string? statusDetail = null,
            DateTime? fechaInicio = null,
            DateTime? fechaProximoPago = null)
        {
            return new MercadoPagoPreapprovalDto
            {
                Id = id,
                Estado = estado,
                ExternalReference = externalReference,
                PreapprovalPlanId = preapprovalPlanId,
                PayerEmail = payerEmail,
                Monto = monto,
                Moneda = moneda,
                FrecuenciaMeses = frecuencia,
                StatusDetail = statusDetail,
                FechaInicio = fechaInicio,
                FechaProximoPago = fechaProximoPago
            };
        }

        private async Task SembrarBaseAsync()
        {
            await AgregarPlanAsync(1, PlanLicencia.CodigoGratuito, "Gratuito", 0m, 1, true, 1);
            await AgregarPlanAsync(2, PlanLicencia.CodigoPremium, "Premium", 29900m, 1, true, 2, "mp-plan-2");
            await AgregarPlanAsync(3, PlanLicencia.CodigoAsesorEmpresa, "Asesor/Empresa", 59900m, 1, true, 3);
        }

        private static ProcesarWebhookRequest Evento(
            string tipo,
            string? resourceId,
            string? eventId = "evt-1",
            string? accion = "updated",
            string payload = "{\"id\":1}")
            => new()
            {
                Tipo = tipo,
                ResourceId = resourceId,
                EventId = eventId,
                Accion = accion,
                Payload = payload
            };

        // ============================================================
        // Validaciones / idempotencia básica
        // ============================================================

        [Fact]
        public async Task ProcesarWebhook_ValidacionesBasicas()
        {
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            Assert.Equal("VALIDATION_ERROR", (await service.ProcesarWebhookAsync(null!)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ProcesarWebhookAsync(new ProcesarWebhookRequest { Tipo = " " })).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.ProcesarWebhookAsync(new ProcesarWebhookRequest { Tipo = new string('a', 61) })).ErrorCode);
            Assert.Equal(0, await DbContext.EventosWebhookMercadoPago.CountAsync());
        }

        [Fact]
        public async Task ProcesarWebhook_TipoDesconocido_RegistraYEsIdempotentePorEventKey()
        {
            var service = CrearServicio(CrearUserContext(null, superAdmin: true, userName: ""));
            var request = Evento(
                "subscription_preapproval_plan",
                new string('r', 150),
                eventId: "evt-plan-1",
                accion: "created",
                payload: "{\"tipo\":\"plan\"}");

            var primera = await service.ProcesarWebhookAsync(request);
            var repetida = await service.ProcesarWebhookAsync(request);

            Assert.True(primera.Success, primera.ErrorMessage);
            Assert.True(primera.Data!.Procesado);
            Assert.False(primera.Data.Duplicado);
            Assert.Equal(64, primera.Data.EventKey.Length);
            Assert.True(repetida.Success);
            Assert.True(repetida.Data!.Duplicado);
            Assert.Equal(primera.Data.EventKey, repetida.Data.EventKey);

            var evento = await DbContext.EventosWebhookMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal("subscription_preapproval_plan", evento.Tipo);
            Assert.Equal(new string('r', 100), evento.ResourceId);
            Assert.True(evento.Procesado);
            Assert.Null(evento.Error);
            Assert.NotNull(evento.FechaProcesamiento);
            Assert.Equal("sistema", evento.RegistrationUser);

            var distinto = await service.ProcesarWebhookAsync(Evento(
                "subscription_preapproval_plan",
                "resource-2",
                eventId: "evt-plan-2",
                accion: "updated",
                payload: "{}"));
            Assert.True(distinto.Success);
            Assert.Equal(2, await DbContext.EventosWebhookMercadoPago.CountAsync());
        }

        // ============================================================
        // subscription_preapproval
        // ============================================================

        [Fact]
        public async Task ProcesarWebhook_SubscriptionPreapproval_Autorizada_ActivaLicenciaYPlan()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: false, esPlanGratuito: true, idPlan: 1);
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 10,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-wh",
                ExternalReference = "licencia-1-abc",
                Estado = "pending",
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 1,
                FechaPausa = TimeHelper.GetArgentinaTime(),
                FechaCancelacion = TimeHelper.GetArgentinaTime(),
                GraciaHasta = TimeHelper.GetArgentinaTime(),
                PayerEmail = "viejo@test.local",
                Motivo = "motivo-viejo"
            });

            var fechaInicio = new DateTime(2026, 12, 1, 8, 0, 0);
            var fechaProximoPago = new DateTime(2027, 1, 1, 8, 0, 0);
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-wh", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-wh",
                    estado: "authorized",
                    externalReference: "licencia-1-abc",
                    preapprovalPlanId: "mp-plan-2",
                    payerEmail: "nuevo@test.local",
                    monto: 29900m,
                    moneda: "ars",
                    frecuencia: 1,
                    statusDetail: "acreditado",
                    fechaInicio: fechaInicio,
                    fechaProximoPago: fechaProximoPago));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var request = Evento("subscription_preapproval", "pre-wh");
            var result = await service.ProcesarWebhookAsync(request);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(10, result.Data!.IdSuscripcion);
            Assert.Equal("authorized", result.Data.EstadoSuscripcion);
            Assert.False(result.Data.Duplicado);

            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal("authorized", suscripcion.Estado);
            Assert.Equal("mp-plan-2", suscripcion.PreapprovalPlanId);
            Assert.Equal("nuevo@test.local", suscripcion.PayerEmail);
            Assert.Equal("acreditado", suscripcion.Motivo);
            Assert.Equal(fechaInicio, suscripcion.FechaInicio);
            Assert.Equal(fechaProximoPago, suscripcion.FechaProximoPago);
            Assert.Null(suscripcion.FechaPausa);
            Assert.Null(suscripcion.FechaCancelacion);
            Assert.Null(suscripcion.GraciaHasta);

            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
            Assert.True(licencia.Activo);
            Assert.Equal(2, licencia.IdPlan);
            Assert.False(licencia.EsPlanGratuito);

            var repetida = await service.ProcesarWebhookAsync(request);
            Assert.True(repetida.Data!.Duplicado);
            MpClient.Verify(c => c.ObtenerPreapprovalAsync("pre-wh", It.IsAny<CancellationToken>()), Times.Once);

            var otroEvento = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-wh", eventId: "evt-2"));
            Assert.True(otroEvento.Success);
            Assert.Equal(1, await DbContext.SuscripcionesMercadoPago.CountAsync());
            Assert.Equal(2, await DbContext.EventosWebhookMercadoPago.CountAsync());
        }

        [Fact]
        public async Task ProcesarWebhook_SubscriptionPreapproval_CreaSuscripcionPorExternalReference()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(2, activo: false, esPlanGratuito: true);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-nueva", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-nueva",
                    estado: "authorized",
                    externalReference: "licencia-2-xyz",
                    monto: 29900m,
                    moneda: "ars",
                    frecuencia: 1));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-nueva"));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data!.IdSuscripcion);

            using (TenantAccessor.BeginSystemScope("verificar suscripcion de licencia 2"))
            {
                var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
                Assert.Equal(2, suscripcion.IdLicencia);
                Assert.Equal(2, suscripcion.IdPlan);
                Assert.Equal("pre-nueva", suscripcion.PreapprovalId);
                Assert.Equal("licencia-2-xyz", suscripcion.ExternalReference);
                Assert.Equal("authorized", suscripcion.Estado);
                Assert.Equal("ARS", suscripcion.Moneda);
                Assert.Equal("mp-plan-2", suscripcion.PreapprovalPlanId);
            }

            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 2);
            Assert.True(licencia.Activo);
            Assert.Equal(2, licencia.IdPlan);
            Assert.False(licencia.EsPlanGratuito);
        }

        [Fact]
        public async Task ProcesarWebhook_SubscriptionPreapproval_ErroresDeAsociacion()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-sin-formato", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto("pre-sin-formato", "authorized", externalReference: "sin-formato"));
            var sinFormato = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-sin-formato", eventId: "e1"));
            Assert.Equal("NOT_FOUND", sinFormato.ErrorCode);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-licencia-inexistente", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto("pre-licencia-inexistente", "authorized", externalReference: "licencia-999-x"));
            var sinLicencia = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-licencia-inexistente", eventId: "e2"));
            Assert.Equal("NOT_FOUND", sinLicencia.ErrorCode);

            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 50, idLicencia: 999, idPlan: 2, preapprovalId: "pre-licencia-borrada", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-licencia-borrada", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto("pre-licencia-borrada", "authorized", externalReference: "licencia-999-x"));
            var licenciaBorrada = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-licencia-borrada", eventId: "e3"));
            Assert.Equal("NOT_FOUND", licenciaBorrada.ErrorCode);

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("seed suscripcion sin licencia"))
            {
                DbContext.SuscripcionesMercadoPago.Add(new SuscripcionMercadoPago
                {
                    Id = 51,
                    IdLicencia = null,
                    IdPlan = 2,
                    PreapprovalId = "pre-sin-licencia",
                    ExternalReference = "x",
                    Estado = "pending",
                    Monto = 100m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1,
                    RegistrationDate = TimeHelper.GetArgentinaTime(),
                    RegistrationUser = "seed"
                });
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-sin-licencia", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto("pre-sin-licencia", "authorized", externalReference: null));
            var sinLicenciaFinal = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-sin-licencia", eventId: "e4"));
            Assert.Equal("NOT_FOUND", sinLicenciaFinal.ErrorCode);

            // El reintento del mismo evento no duplica el registro de auditoría.
            var repetido = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-sin-formato", eventId: "e1"));
            Assert.Equal("NOT_FOUND", repetido.ErrorCode);
            Assert.Equal(4, await DbContext.EventosWebhookMercadoPago.CountAsync());
            var evento = await DbContext.EventosWebhookMercadoPago.AsNoTracking()
                .SingleAsync(e => e.ResourceId == "pre-sin-formato");
            Assert.False(evento.Procesado);
            Assert.NotNull(evento.Error);
            Assert.Null(evento.FechaProcesamiento);
        }

        [Fact]
        public async Task ProcesarWebhook_PreapprovalPaused_MantieneAccesoYMarcaPausaIdempotente()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 10,
                IdLicencia = 1,
                IdPlan = 2,
                PreapprovalId = "pre-pausa",
                ExternalReference = "licencia-1-abc",
                Estado = "authorized",
                Monto = 0m,
                Moneda = "",
                FrecuenciaMeses = 0,
                FechaInicio = null,
                FechaProximoPago = null,
                PayerEmail = null,
                Motivo = null,
                PreapprovalPlanId = null
            });
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-pausa", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-pausa",
                    Estado = "paused",
                    ExternalReference = null,
                    PreapprovalPlanId = null,
                    PayerEmail = null,
                    Monto = 0,
                    Moneda = "",
                    FrecuenciaMeses = 0,
                    StatusDetail = null,
                    FechaInicio = null,
                    FechaProximoPago = null
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var primera = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-pausa", eventId: "p1"));
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            var fechaPausa = suscripcion.FechaPausa;

            Assert.True(primera.Success, primera.ErrorMessage);
            Assert.Equal("paused", suscripcion.Estado);
            Assert.NotNull(fechaPausa);
            Assert.Equal(29900m, suscripcion.Monto);
            Assert.Equal("ARS", suscripcion.Moneda);
            Assert.Equal(1, suscripcion.FrecuenciaMeses);
            Assert.Equal("mp-plan-2", suscripcion.PreapprovalPlanId);
            Assert.Equal("licencia-1-abc", suscripcion.ExternalReference);
            Assert.NotNull(suscripcion.FechaInicio);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);

            var segunda = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-pausa", eventId: "p2"));
            Assert.True(segunda.Success);
            var despues = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(fechaPausa, despues.FechaPausa);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
        }

        [Fact]
        public async Task ProcesarWebhook_PreapprovalCancelled_ConservaAccesoHastaFinDePeriodo()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-cancel",
                estado: "authorized", fechaFinPeriodo: TimeHelper.GetArgentinaTime().AddDays(10)));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-cancel", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-cancel",
                    estado: "cancelled",
                    externalReference: "licencia-1-abc",
                    payerEmail: "p@test.local",
                    monto: 29900m,
                    moneda: "ARS",
                    frecuencia: 1,
                    statusDetail: "cancelada"));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var primera = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-cancel", eventId: "c1"));
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            var fechaCancelacion = suscripcion.FechaCancelacion;

            Assert.True(primera.Success, primera.ErrorMessage);
            Assert.Equal("cancelled", suscripcion.Estado);
            Assert.NotNull(fechaCancelacion);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);

            var segunda = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-cancel", eventId: "c2"));
            Assert.True(segunda.Success);
            var despues = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(fechaCancelacion, despues.FechaCancelacion);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
        }

        [Fact]
        public async Task ProcesarWebhook_CancelledOExpiredConPeriodoVencido_DesactivaLicencia()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-exp",
                estado: "authorized", fechaFinPeriodo: TimeHelper.GetArgentinaTime().AddDays(-2)));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-exp", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto("pre-exp", "expired", externalReference: "licencia-1-abc"));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-exp"));

            Assert.True(result.Success, result.ErrorMessage);
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
            Assert.False(licencia.Activo);
            Assert.Equal(2, licencia.IdPlan);
        }

        [Fact]
        public async Task ProcesarWebhook_AuthorizedSinPlanYPending_NoRompenLicencia()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: false, esPlanGratuito: true, idPlan: null);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: null, preapprovalId: "pre-sin-plan", estado: "pending", monto: 100m, frecuencia: 0));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-sin-plan", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto(
                    id: "pre-sin-plan",
                    estado: "authorized",
                    externalReference: "licencia-1-abc",
                    monto: 9999m,
                    frecuencia: 0));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-sin-plan"));

            Assert.True(result.Success, result.ErrorMessage);
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
            Assert.True(licencia.Activo);
            Assert.Null(licencia.IdPlan);
            Assert.True(licencia.EsPlanGratuito);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Null(suscripcion.IdPlan);
            Assert.Equal(1, suscripcion.FrecuenciaMeses);

            // Un evento pending no cambia el estado de la licencia.
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 11, idLicencia: 1, idPlan: 2, preapprovalId: "pre-pend", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-pend", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto("pre-pend", "pending", externalReference: "licencia-1-abc"));
            var pending = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-pend", eventId: "pend-1"));
            Assert.True(pending.Success);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
        }

        // ============================================================
        // subscription_authorized_payment
        // ============================================================

        [Fact]
        public async Task ProcesarWebhook_PagoAutorizado_Aprobado_ActualizaPeriodoLicenciaYIdempotencia()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: false, esPlanGratuito: true, idPlan: 1);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-pay", estado: "pending"));

            var fechaPago = TimeHelper.GetArgentinaTime();
            var periodoDesde = fechaPago;
            var periodoHasta = fechaPago.AddMonths(1);
            var pago = new MercadoPagoPagoDto
            {
                Id = "pay-1",
                AuthorizedPaymentId = "auth-1",
                PreapprovalId = "pre-pay",
                ExternalReference = "licencia-1-abc",
                Estado = "approved",
                Importe = 29900m,
                Neto = 28255.5m,
                Moneda = "ars",
                FechaPago = fechaPago,
                FechaAcreditacion = fechaPago.AddDays(1),
                PeriodoDesde = periodoDesde,
                PeriodoHasta = periodoHasta,
                ProximoPago = periodoHasta,
                Motivo = "acreditado"
            };
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(pago);

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var request = Evento("subscription_authorized_payment", "auth-1", eventId: "pay-evt-1");
            var result = await service.ProcesarWebhookAsync(request);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(10, result.Data!.IdSuscripcion);
            Assert.Equal("authorized", result.Data.EstadoSuscripcion);
            Assert.False(result.Data.Duplicado);

            var guardado = await DbContext.PagosSuscripcion.AsNoTracking().SingleAsync();
            Assert.Equal(1, guardado.IdLicencia);
            Assert.Equal(10, guardado.IdSuscripcion);
            Assert.Equal("pre-pay", guardado.PreapprovalId);
            Assert.Equal("licencia-1-abc", guardado.ExternalReference);
            Assert.Equal("approved", guardado.Estado);
            Assert.Equal(29900m, guardado.Importe);
            Assert.Equal(28255.5m, guardado.Neto);
            Assert.Equal(1644.5m, guardado.Comision);
            Assert.Equal("ARS", guardado.Moneda);
            Assert.Equal(fechaPago, guardado.FechaPago);
            Assert.Equal(fechaPago.AddDays(1), guardado.FechaAcreditacion);
            Assert.Equal(periodoDesde, guardado.PeriodoDesde);
            Assert.Equal(periodoHasta, guardado.PeriodoHasta);
            Assert.Equal("acreditado", guardado.Motivo);

            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal("authorized", suscripcion.Estado);
            Assert.Equal(periodoHasta, suscripcion.FechaFinPeriodo);
            Assert.Equal(periodoHasta, suscripcion.FechaProximoPago);
            Assert.Null(suscripcion.GraciaHasta);

            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
            Assert.True(licencia.Activo);
            Assert.Equal(2, licencia.IdPlan);
            Assert.False(licencia.EsPlanGratuito);

            // Reintento exacto del webhook: idempotente, sin volver a consultar MP.
            var repetido = await service.ProcesarWebhookAsync(request);
            Assert.True(repetido.Data!.Duplicado);
            MpClient.Verify(c => c.ObtenerPagoAutorizadoAsync("auth-1", It.IsAny<CancellationToken>()), Times.Once);

            // Otro evento con el mismo pago: actualiza el pago existente sin duplicarlo.
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-1",
                    PreapprovalId = "pre-pay",
                    Estado = "approved",
                    Importe = 0,
                    Moneda = "",
                    FechaPago = null,
                    FechaAcreditacion = null,
                    PeriodoDesde = null,
                    PeriodoHasta = null
                });
            var otro = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-1", eventId: "pay-evt-2"));
            Assert.True(otro.Success, otro.ErrorMessage);
            Assert.True(otro.Data!.Duplicado);
            var pagoUnico = await DbContext.PagosSuscripcion.AsNoTracking().SingleAsync();
            Assert.Equal(29900m, pagoUnico.Importe);
            Assert.Equal(28255.5m, pagoUnico.Neto);
            Assert.Equal(1644.5m, pagoUnico.Comision);
            Assert.Equal("ARS", pagoUnico.Moneda);
            Assert.Equal(fechaPago, pagoUnico.FechaPago);
            Assert.Equal(fechaPago.AddDays(1), pagoUnico.FechaAcreditacion);
            Assert.Equal(periodoDesde, pagoUnico.PeriodoDesde);
            Assert.Equal(periodoHasta, pagoUnico.PeriodoHasta);
            Assert.Equal("acreditado", pagoUnico.Motivo);
            Assert.Equal("pre-pay", pagoUnico.PreapprovalId);
            Assert.Equal("licencia-1-abc", pagoUnico.ExternalReference);
        }

        [Fact]
        public async Task ProcesarWebhook_PagoAutorizado_Rechazado_AplicaGraciaConfigurada()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-rej", estado: "authorized"));
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-rej", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-rej",
                    PreapprovalId = "pre-rej",
                    Estado = "rejected",
                    Importe = 0,
                    Neto = null,
                    Comision = 50m,
                    Moneda = "",
                    FechaPago = null,
                    PeriodoDesde = null,
                    PeriodoHasta = null,
                    Motivo = "rechazado"
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true), CrearConfig(graciaDias: 7));
            var antes = TimeHelper.GetArgentinaTime();
            var result = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-rej", eventId: "rej-1"));

            Assert.True(result.Success, result.ErrorMessage);
            var pago = await DbContext.PagosSuscripcion.AsNoTracking().SingleAsync();
            Assert.Equal("rejected", pago.Estado);
            Assert.Equal(29900m, pago.Importe);
            Assert.Equal("ARS", pago.Moneda);
            Assert.NotNull(pago.FechaPago);
            Assert.NotNull(pago.PeriodoDesde);
            Assert.NotNull(pago.PeriodoHasta);
            Assert.Equal("rechazado", pago.Motivo);
            Assert.Equal(50m, pago.Comision);

            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.NotNull(suscripcion.GraciaHasta);
            Assert.InRange(suscripcion.GraciaHasta!.Value, antes.AddDays(7).AddMinutes(-1), antes.AddDays(7).AddMinutes(1));
            Assert.Equal("authorized", suscripcion.Estado);
            Assert.True((await DbContext.Licencias.AsNoTracking().SingleAsync()).Activo);
        }

        [Fact]
        public async Task ProcesarWebhook_PagoAutorizado_ErroresDeAsociacionYValidacion()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarLicenciaAsync(2, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-cross", estado: "authorized"));
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 11, idLicencia: 999, idPlan: 2, preapprovalId: "pre-sin-lic", estado: "authorized"));
            await AgregarPagoAsync(new PagoSuscripcion
            {
                Id = 200, IdLicencia = 2, IdSuscripcion = null, MpPaymentId = "pay-cross",
                Estado = "approved", Importe = 100m, Moneda = "ARS"
            });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var sinRecurso = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", null, eventId: "val-1"));
            Assert.Equal("VALIDATION_ERROR", sinRecurso.ErrorCode);

            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-vacio", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto { Id = "" });
            var pagoVacio = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-vacio", eventId: "val-2"));
            Assert.Equal("VALIDATION_ERROR", pagoVacio.ErrorCode);

            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-sin-susc", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto { Id = "pay-sin", PreapprovalId = "no-existe", Estado = "approved" });
            var sinSusc = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-sin-susc", eventId: "val-3"));
            Assert.Equal("NOT_FOUND", sinSusc.ErrorCode);

            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-cross", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-cross",
                    PreapprovalId = "pre-cross",
                    Estado = "approved",
                    Importe = 100m
                });
            var cross = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-cross", eventId: "val-4"));
            Assert.Equal("VALIDATION_ERROR", cross.ErrorCode);

            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-sin-lic", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-sin-lic",
                    PreapprovalId = "pre-sin-lic",
                    Estado = "approved",
                    Importe = 100m
                });
            var sinLicencia = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-sin-lic", eventId: "val-5"));
            Assert.Equal("NOT_FOUND", sinLicencia.ErrorCode);
        }

        [Fact]
        public async Task ProcesarWebhook_PagoAutorizado_PorExternalReferenceYMontoSinPlan()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: false, esPlanGratuito: true, idPlan: null);
            await AgregarSuscripcionAsync(new SuscripcionMercadoPago
            {
                Id = 10,
                IdLicencia = 1,
                IdPlan = null,
                PreapprovalId = "pre-ext-pay",
                ExternalReference = "licencia-1-ext",
                Estado = "pending",
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 0
            });
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-ext", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-ext",
                    PreapprovalId = null,
                    ExternalReference = "licencia-1-ext",
                    Estado = "approved",
                    Importe = 29900m,
                    Neto = 30000m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = null,
                    ProximoPago = null
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-ext", eventId: "ext-1"));

            Assert.True(result.Success, result.ErrorMessage);
            var pago = await DbContext.PagosSuscripcion.AsNoTracking().SingleAsync();
            Assert.Null(pago.Comision);
            Assert.Equal("pre-ext-pay", pago.PreapprovalId);
            Assert.Equal("licencia-1-ext", pago.ExternalReference);
            Assert.NotNull(pago.PeriodoHasta);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal("authorized", suscripcion.Estado);
            Assert.Equal(pago.PeriodoHasta, suscripcion.FechaFinPeriodo);
            Assert.Equal(pago.PeriodoHasta, suscripcion.FechaProximoPago);
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync();
            Assert.True(licencia.Activo);
            Assert.Null(licencia.IdPlan);
            Assert.True(licencia.EsPlanGratuito);
        }

        // ============================================================
        // payment (evento genérico)
        // ============================================================

        [Fact]
        public async Task ProcesarWebhook_Payment_ConciliaSuscripcionIgnoraDesconocidosYDuplica()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-gen", estado: "pending"));

            MpClient.Setup(c => c.ObtenerPagoAsync("pay-gen", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-gen",
                    PreapprovalId = "pre-gen",
                    ExternalReference = "licencia-1-abc",
                    Estado = "approved",
                    Importe = 29900m,
                    Neto = 28255.5m,
                    Moneda = "ars",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1),
                    Motivo = "payment"
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var result = await service.ProcesarWebhookAsync(Evento("payment", "pay-gen", eventId: "gen-1"));
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(10, result.Data!.IdSuscripcion);
            Assert.False(result.Data.Duplicado);
            Assert.Equal(1, await DbContext.PagosSuscripcion.CountAsync());

            var duplicado = await service.ProcesarWebhookAsync(Evento("payment", "pay-gen", eventId: "gen-2"));
            Assert.True(duplicado.Data!.Duplicado);

            MpClient.Setup(c => c.ObtenerPagoAsync("pay-ajeno", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-ajeno",
                    PreapprovalId = "no-existe",
                    Estado = "approved",
                    Importe = 10m
                });
            var ajeno = await service.ProcesarWebhookAsync(Evento("payment", "pay-ajeno", eventId: "gen-3"));
            Assert.True(ajeno.Success, ajeno.ErrorMessage);
            Assert.True(ajeno.Data!.Procesado);
            Assert.Null(ajeno.Data.IdSuscripcion);
            Assert.False(ajeno.Data.Duplicado);

            var sinRecurso = await service.ProcesarWebhookAsync(Evento("payment", null, eventId: "gen-4"));
            Assert.Equal("VALIDATION_ERROR", sinRecurso.ErrorCode);
        }

        // ============================================================
        // Reintentos y errores de procesamiento
        // ============================================================

        [Fact]
        public async Task ProcesarWebhook_ErrorDeMercadoPago_GuardaErrorYReintentaMismoEvento()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-retry", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-retry", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new MercadoPagoException("detalle", "MERCADO_PAGO_TIMEOUT"));

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var request = Evento("subscription_preapproval", "pre-retry", eventId: "retry-1");
            var fallida = await service.ProcesarWebhookAsync(request);

            Assert.False(fallida.Success);
            Assert.Equal("MERCADO_PAGO_ERROR", fallida.ErrorCode);
            Assert.Contains("no respondió a tiempo", fallida.ErrorMessage);
            var evento = await DbContext.EventosWebhookMercadoPago.AsNoTracking().SingleAsync();
            Assert.False(evento.Procesado);
            Assert.NotNull(evento.Error);
            Assert.Null(evento.FechaProcesamiento);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-retry", It.IsAny<CancellationToken>()))
                .ReturnsAsync(PreapprovalDto("pre-retry", "authorized", externalReference: "licencia-1-abc"));
            var reintento = await service.ProcesarWebhookAsync(request);

            Assert.True(reintento.Success, reintento.ErrorMessage);
            Assert.Equal(1, await DbContext.EventosWebhookMercadoPago.CountAsync());
            var eventoFinal = await DbContext.EventosWebhookMercadoPago.AsNoTracking().SingleAsync();
            Assert.True(eventoFinal.Procesado);
            Assert.Null(eventoFinal.Error);
            Assert.NotNull(eventoFinal.FechaProcesamiento);
        }

        [Fact]
        public async Task ProcesarWebhook_ExcepcionInesperadaDelCliente_SeRegistraComoError()
        {
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-boom", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom"));

            var result = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-boom"));

            Assert.False(result.Success);
            Assert.Equal("MERCADO_PAGO_ERROR", result.ErrorCode);
            var evento = await DbContext.EventosWebhookMercadoPago.AsNoTracking().SingleAsync();
            Assert.False(evento.Procesado);
            Assert.NotNull(evento.Error);
        }

        [Fact]
        public async Task ProcesarWebhook_ErrorDeBaseDeDatos_DevuelveDatabaseError()
        {
            var uow = new InterceptingUnitOfWork(
                GetService<IUnitOfWork>(),
                lanzarEnRepositorio: tipo => tipo == typeof(EventoWebhookMercadoPago));
            var service = CrearServicio(CrearUserContext(null, superAdmin: true), CrearConfig(), uow);

            var result = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", "pre-db"));

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task ProcesarWebhook_FaltantesYRespuestasInvalidasDeMercadoPago()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true);
            var service = CrearServicio(CrearUserContext(null, superAdmin: true));

            var sinRecurso = await service.ProcesarWebhookAsync(Evento("subscription_preapproval", null, eventId: "inv-1"));
            Assert.Equal("VALIDATION_ERROR", sinRecurso.ErrorCode);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-null-resp", It.IsAny<CancellationToken>()))
                .ReturnsAsync((MercadoPagoPreapprovalDto)null!);
            var respuestaNula = await service.ProcesarWebhookAsync(Evento(
                "subscription_preapproval", "pre-null-resp", eventId: "inv-2"));
            Assert.Equal("VALIDATION_ERROR", respuestaNula.ErrorCode);

            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-empty-id", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto { Id = " ", Estado = "pending" });
            var idVacio = await service.ProcesarWebhookAsync(Evento(
                "subscription_preapproval", "pre-empty-id", eventId: "inv-3"));
            Assert.Equal("VALIDATION_ERROR", idVacio.ErrorCode);

            MpClient.Setup(c => c.ObtenerPagoAsync("pay-id-vacio", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto { Id = "" });
            var pagoInvalido = await service.ProcesarWebhookAsync(Evento("payment", "pay-id-vacio", eventId: "inv-4"));
            Assert.Equal("VALIDATION_ERROR", pagoInvalido.ErrorCode);

            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-null-resp", It.IsAny<CancellationToken>()))
                .ReturnsAsync((MercadoPagoPagoDto)null!);
            var pagoAutorizadoNulo = await service.ProcesarWebhookAsync(Evento(
                "subscription_authorized_payment", "auth-null-resp", eventId: "inv-5"));
            Assert.Equal("VALIDATION_ERROR", pagoAutorizadoNulo.ErrorCode);
        }

        [Fact]
        public async Task ProcesarWebhook_PayloadNuloYEstadoNulo_UsaDefaults()
        {
            await SembrarBaseAsync();
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 60, idLicencia: 1, idPlan: 2, preapprovalId: "pre-null-state", estado: "pending"));
            MpClient.Setup(c => c.ObtenerPreapprovalAsync("pre-null-state", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPreapprovalDto
                {
                    Id = "pre-null-state",
                    Estado = null!,
                    ExternalReference = "licencia-1-abc",
                    Monto = 29900m,
                    Moneda = "ARS",
                    FrecuenciaMeses = 1
                });

            var service = CrearServicio(CrearUserContext(null, superAdmin: true));
            var sinPayload = await service.ProcesarWebhookAsync(new ProcesarWebhookRequest
            {
                Tipo = "subscription_preapproval_plan",
                ResourceId = "plan-sin-payload",
                Payload = null
            });
            Assert.True(sinPayload.Success, sinPayload.ErrorMessage);

            var estadoNulo = await service.ProcesarWebhookAsync(Evento(
                "subscription_preapproval", "pre-null-state", eventId: "null-state-1"));
            Assert.True(estadoNulo.Success, estadoNulo.ErrorMessage);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync(s => s.Id == 60);
            Assert.Equal("pending", suscripcion.Estado);
        }
    }
}
