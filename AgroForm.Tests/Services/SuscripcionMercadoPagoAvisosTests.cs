using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SuscripcionMercadoPagoAvisosTests : SuscripcionMercadoPagoTestBase
    {
        private readonly Mock<IEmailService> _email = new();

        private SuscripcionMercadoPagoService CrearServicioConEmail()
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionMercadoPagoService>.Instance,
                CrearUserContext(null, superAdmin: true),
                TenantAccessor,
                MpClient.Object,
                CrearConfig(graciaDias: 5),
                _email.Object);

        private async Task SembrarAsync(string estadoPago = "rejected")
        {
            await AgregarPlanAsync(1, PlanLicencia.CodigoGratuito, "Gratuito", 0m, 1, true, 1);
            await AgregarPlanAsync(2, PlanLicencia.CodigoPremium, "Premium", 29900m, 1, true, 2);
            await AgregarLicenciaAsync(1, activo: true, idPlan: 2);
            await AddTestDataAsync(new Usuario
            {
                Id = 10,
                IdLicencia = 1,
                Nombre = "Admin Uno",
                Email = "admin1@test.local",
                Rol = Roles.Administrador,
                Activo = true,
                EmailConfirmed = true
            });
            await AgregarSuscripcionAsync(NuevaSuscripcion(
                id: 10, idLicencia: 1, idPlan: 2, preapprovalId: "pre-aviso", estado: "authorized"));
            MpClient.Setup(c => c.ObtenerPagoAutorizadoAsync("auth-aviso", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new MercadoPagoPagoDto
                {
                    Id = "pay-aviso",
                    PreapprovalId = "pre-aviso",
                    Estado = estadoPago,
                    Importe = 29900m,
                    Moneda = "ARS",
                    FechaPago = TimeHelper.GetArgentinaTime(),
                    PeriodoDesde = TimeHelper.GetArgentinaTime(),
                    PeriodoHasta = TimeHelper.GetArgentinaTime().AddMonths(1)
                });
        }

        private static ProcesarWebhookRequest Evento(string eventId) => new()
        {
            Tipo = "subscription_authorized_payment",
            ResourceId = "auth-aviso",
            EventId = eventId,
            Accion = "updated",
            Payload = "{\"id\":1}"
        };

        [Fact]
        public async Task PagoRechazado_CreaNotificacionAuditoriaYEmailUnaSolaVez()
        {
            await SembrarAsync("rejected");
            var service = CrearServicioConEmail();

            var primera = await service.ProcesarWebhookAsync(Evento("evt-1"));
            Assert.True(primera.Success, primera.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.Equal(TipoNotificacion.Suscripcion, notificacion.Tipo);
            Assert.Equal(1, notificacion.IdLicencia);
            Assert.Equal(10, notificacion.IdUsuario);
            Assert.Contains("rechazado", notificacion.Mensaje);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Pago rechazado", auditoria.Accion);
            Assert.Equal(1, auditoria.IdLicenciaAfectada);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin1@test.local", "Admin Uno", "Pago rechazado - RindeCampo",
                It.Is<string>(m => m.Contains("rechazado")), "Licencia:1"), Times.Once);

            // Otro evento con el mismo pago/estado no repite aviso ni email.
            var segunda = await service.ProcesarWebhookAsync(Evento("evt-2"));
            Assert.True(segunda.Success, segunda.ErrorMessage);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(1, await DbContext.Notificaciones.CountAsync());
        }

        [Fact]
        public async Task PagoPendiente_NotificaComoPendienteYConAdminSinEmailNoEnvia()
        {
            await SembrarAsync("pending");
            await AddTestDataAsync(new Usuario
            {
                Id = 11,
                IdLicencia = 1,
                Nombre = "Admin sin email",
                Email = "",
                Rol = Roles.Administrador,
                Activo = true
            });
            var service = CrearServicioConEmail();

            var result = await service.ProcesarWebhookAsync(Evento("evt-pending"));

            Assert.True(result.Success, result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var notificaciones = await DbContext.Notificaciones.AsNoTracking().ToListAsync();
            Assert.Equal(2, notificaciones.Count);
            Assert.All(notificaciones, n => Assert.Contains("pendiente", n.Mensaje));
            Assert.Equal("Pago pendiente", (await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync()).Accion);
            _email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin1@test.local", "Admin Uno", "Pago pendiente - RindeCampo",
                It.IsAny<string>(), "Licencia:1"), Times.Once);
        }
    }
}
