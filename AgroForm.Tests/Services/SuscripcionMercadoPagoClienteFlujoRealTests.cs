using System.Net;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.MercadoPago;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Flujo webhook -> cliente HTTP real con la forma de respuesta real de
    /// GET /authorized_payments/{id}: estado raíz "processed" y resultado en
    /// payment.status ("approved"/"rejected").
    /// </summary>
    public class SuscripcionMercadoPagoClienteFlujoRealTests : SuscripcionMercadoPagoTestBase
    {
        private sealed class JsonFijoHandler : HttpMessageHandler
        {
            private readonly string _json;
            public JsonFijoHandler(string json) => _json = json;

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(_json, Encoding.UTF8, "application/json")
                });
        }

        private async Task SembrarAsync()
        {
            await AgregarPlanAsync(1, PlanLicencia.CodigoGratuito, "Gratuito", 0m, 1, true, 1);
            await AgregarPlanAsync(2, PlanLicencia.CodigoPremium, "Premium", 29900m, 1, true, 2);
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-1", estado: "authorized"));
        }

        private SuscripcionMercadoPagoService CrearServicioConCliente(string json, IEmailService? email = null)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:BaseUrl"] = "https://api.mercadopago.test",
                    ["MercadoPago:AccessToken"] = "token-test",
                    ["MercadoPago:GraciaDias"] = "5",
                    ["App:PublicBaseUrl"] = "https://app.test"
                })
                .Build();
            var http = new HttpClient(new JsonFijoHandler(json));
            var client = new MercadoPagoSuscripcionClient(
                http, config, NullLogger<MercadoPagoSuscripcionClient>.Instance);
            return new SuscripcionMercadoPagoService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionMercadoPagoService>.Instance,
                CrearUserContext(null, superAdmin: true),
                TenantAccessor,
                client,
                config,
                email);
        }

        private static ProcesarWebhookRequest Evento(string eventId) => new()
        {
            Tipo = "subscription_authorized_payment",
            ResourceId = "555",
            EventId = eventId,
            Accion = "updated",
            Payload = "{\"id\":555}"
        };

        [Fact]
        public async Task Webhook_PagoRealProcesadoYAprobado_ActivaPeriodoSinAvisoPendiente()
        {
            await SembrarAsync();
            var json = """
            {
              "id": 555,
              "preapproval_id": "pre-1",
              "external_reference": "licencia-1-abc",
              "status": "processed",
              "status_detail": "processed",
              "transaction_amount": 29900,
              "currency_id": "ars",
              "date_approved": "2027-01-23T10:00:00.000-03:00",
              "period_start": "2027-01-23T00:00:00.000-03:00",
              "period_end": "2027-02-23T00:00:00.000-03:00",
              "next_payment_date": "2027-02-23T00:00:00.000-03:00",
              "payment": {
                "id": 987654321,
                "status": "approved",
                "status_detail": "accredited_payment",
                "transaction_amount": 29900,
                "currency_id": "ars",
                "date_approved": "2027-01-23T10:05:00.000-03:00",
                "money_release_date": "2027-01-25T10:00:00.000-03:00",
                "transaction_details": { "net_received_amount": 28255.50 }
              }
            }
            """;
            var email = new Mock<IEmailService>();
            var service = CrearServicioConCliente(json, email.Object);

            var result = await service.ProcesarWebhookAsync(Evento("evt-real-approved"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var pago = await DbContext.PagosSuscripcion.AsNoTracking().SingleAsync();
            Assert.Equal("approved", pago.Estado);
            Assert.Equal("987654321", pago.MpPaymentId);
            Assert.Equal(28255.50m, pago.Neto);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.Equal(new DateTime(2027, 2, 23), suscripcion.FechaFinPeriodo);
            Assert.Null(suscripcion.GraciaHasta);
            var licencia = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(licencia.Activo);
            Assert.Equal(2, licencia.IdPlan);
            Assert.Empty(await DbContext.Notificaciones.AsNoTracking().ToListAsync());
            email.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Webhook_PagoRealProcesadoYRechazado_AplicaGraciaYNotificaRechazo()
        {
            await SembrarAsync();
            await AddTestDataAsync(new Usuario
            {
                Id = 10, IdLicencia = 1, Nombre = "Admin", Email = "admin@test.local",
                Rol = Roles.Administrador, Activo = true, EmailConfirmed = true
            });
            var json = """
            {
              "id": 555,
              "preapproval_id": "pre-1",
              "external_reference": "licencia-1-abc",
              "status": "processed",
              "status_detail": "processed",
              "transaction_amount": 29900,
              "currency_id": "ars",
              "period_start": "2027-01-23T00:00:00.000-03:00",
              "period_end": "2027-02-23T00:00:00.000-03:00",
              "payment": {
                "id": 987654322,
                "status": "rejected",
                "status_detail": "cc_rejected_insufficient_amount",
                "transaction_amount": 29900,
                "currency_id": "ars"
              }
            }
            """;
            var email = new Mock<IEmailService>();
            var service = CrearServicioConCliente(json, email.Object);

            var result = await service.ProcesarWebhookAsync(Evento("evt-real-rejected"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var pago = await DbContext.PagosSuscripcion.AsNoTracking().SingleAsync();
            Assert.Equal("rejected", pago.Estado);
            Assert.Equal("cc_rejected_insufficient_amount", pago.Motivo);
            var suscripcion = await DbContext.SuscripcionesMercadoPago.AsNoTracking().SingleAsync();
            Assert.NotNull(suscripcion.GraciaHasta);
            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.Contains("rechazado", notificacion.Mensaje);
            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin", "Pago rechazado - RindeCampo",
                It.Is<string>(m => m.Contains("rechazado")), "Licencia:1"), Times.Once);
        }
    }
}
