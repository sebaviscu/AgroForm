using AgroForm.Business.Contracts;
using AgroForm.Business.Utilities;
using AgroForm.Model.Auditoria;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class EmailServiceAvisoSuscripcionTests
    {
        private static IConfiguration Config(bool omitir = true)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.agroform.test",
                    ["Email:OmitirEnvios"] = omitir ? "true" : "false",
                    ["Email:FromName"] = "RindeCampo"
                })
                .Build();

        [Fact]
        public void AvisoSuscripcionBody_EscapaDatosYUsaFallbacks()
        {
            var html = EmailService.AvisoSuscripcionBody(
                "<script>x</script>",
                "Asunto <b>",
                "Mensaje <img src=x onerror=alert(1)>",
                "https://app.agroform.test/images/logo.png");

            Assert.DoesNotContain("<script>x</script>", html);
            Assert.DoesNotContain("<img src=x", html);
            Assert.Contains("&lt;script&gt;x&lt;/script&gt;", html);
            Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html);
            Assert.Contains("Asunto &lt;b&gt;", html);

            var vacio = EmailService.AvisoSuscripcionBody(null, null, null, "https://app.agroform.test/images/logo.png");
            Assert.Contains("Hola:", vacio);
            Assert.Contains(System.Net.WebUtility.HtmlEncode("Aviso de tu suscripción"), vacio);
        }

        [Fact]
        public async Task EnviarAvisoSuscripcionAsync_OmitirEnvios_AuditaComoAvisoSuscripcion()
        {
            var auditoria = new Mock<IEmailAuditoriaService>();
            EmailEnviado? capturado = null;
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);

            var service = new EmailService(Config(), NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin", "Pago rechazado", "Regularizá el pago", "Licencia:1");

            Assert.NotNull(capturado);
            Assert.Equal(TipoEmail.AvisoSuscripcion, capturado!.Tipo);
            Assert.Equal("Pago rechazado", capturado.Asunto);
            Assert.Equal("admin@test.local", capturado.Destinatarios);
            Assert.Equal(EstadoEmailEnviado.Omitido, capturado.Estado);
            Assert.Equal("Licencia:1", capturado.Referencia);
            Assert.Contains(System.Net.WebUtility.HtmlEncode("Regularizá el pago"), capturado.CuerpoHtml);
        }

        [Fact]
        public async Task EnviarAvisoSuscripcionAsync_SinAsunto_UsaAsuntoPorDefecto()
        {
            var auditoria = new Mock<IEmailAuditoriaService>();
            EmailEnviado? capturado = null;
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);
            var service = new EmailService(Config(), NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarAvisoSuscripcionAsync("admin@test.local", "Admin", "  ", "Mensaje");

            Assert.NotNull(capturado);
            Assert.Equal("Aviso de tu suscripción en RindeCampo", capturado!.Asunto);
        }

        [Fact]
        public async Task EnviarAvisoSuscripcionAsync_SinConfiguracionSmtp_AuditaErrorYRelanza()
        {
            var auditoria = new Mock<IEmailAuditoriaService>();
            EmailEnviado? capturado = null;
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);
            var service = new EmailService(Config(omitir: false), NullLogger<EmailService>.Instance, auditoria.Object);

            await Assert.ThrowsAnyAsync<Exception>(() =>
                service.EnviarAvisoSuscripcionAsync("admin@test.local", "Admin", "Asunto", "Mensaje"));

            Assert.Equal(EstadoEmailEnviado.Error, capturado!.Estado);
            Assert.Equal(TipoEmail.AvisoSuscripcion, capturado.Tipo);
        }

        [Fact]
        public void TipoEmail_IncluyeAvisoSuscripcionYEtiqueta()
        {
            Assert.Contains(TipoEmail.AvisoSuscripcion, TipoEmail.Todos);
            Assert.Equal("Aviso de suscripción", TipoEmail.Etiqueta(TipoEmail.AvisoSuscripcion));
        }
    }
}
