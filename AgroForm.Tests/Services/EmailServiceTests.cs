using AgroForm.Business.Contracts;
using AgroForm.Business.Utilities;
using AgroForm.Model.Auditoria;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class EmailServiceTests
    {
        private static IConfiguration CrearConfig(Dictionary<string, string?> valores)
            => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

        [Fact]
        public void ActivacionCuentaBody_EscapaNombreYIncluyeLinkLogoYVigencia()
        {
            var url = "https://app.agroform.test/Access/Activar?token=abc123";
            var html = EmailService.ActivacionCuentaBody(
                "<script>alert(1)</script>", url, "https://app.agroform.test/images/logo.png", 24);

            Assert.DoesNotContain("<script>alert(1)</script>", html);
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
            Assert.Contains(url, html);
            Assert.Contains("https://app.agroform.test/images/logo.png", html);
            Assert.Contains("24 horas", html);
            Assert.Contains("una sola vez", html);
        }

        [Fact]
        public void HtmlToPlainText_ConvierteBloquesYSaltos()
        {
            var texto = EmailService.HtmlToPlainText("<p>Hola <strong>Juan</strong> &amp; familia</p><div>Dos</div>");

            Assert.Contains("Hola Juan & familia", texto);
            Assert.Contains("Dos", texto);
            Assert.DoesNotContain("<p>", texto);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_ConOmitirEnvios_AuditaOmitidoSinConfigurarSmtp()
        {
            var auditoria = new Mock<IEmailAuditoriaService>();
            EmailEnviado? capturado = null;
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);

            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            var url = "https://app.agroform.test/Access/Activar?token=abc123";
            await service.EnviarActivacionCuentaAsync("juan@example.com", "Juan", url, 24, "Licencia:1;Usuario:2");

            Assert.NotNull(capturado);
            Assert.Equal(TipoEmail.ActivacionCuenta, capturado!.Tipo);
            Assert.Equal("juan@example.com", capturado.Destinatarios);
            Assert.Contains("Activá tu cuenta", capturado.Asunto);
            Assert.Equal(EstadoEmailEnviado.Omitido, capturado.Estado);
            Assert.Equal("Envío omitido por configuración.", capturado.Error);
            Assert.Equal("RindeCampo", capturado.Emisor);
            Assert.Equal("Licencia:1;Usuario:2", capturado.Referencia);
            Assert.Contains(url, capturado.CuerpoHtml);
            Assert.Contains("https://app.agroform.test/images/logo.png", capturado.CuerpoHtml);
            Assert.NotEqual(default, capturado.Fecha);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_SinResendKey_AuditaErrorYRelanza()
        {
            var auditoria = new Mock<IEmailAuditoriaService>();
            EmailEnviado? capturado = null;
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);

            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "false",
                ["Email:FromAddress"] = "no-reply@agroform.test"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan", "https://app.agroform.test/Access/Activar?token=abc", 24));

            Assert.Contains("ResendKey", ex.Message);
            Assert.NotNull(capturado);
            Assert.Equal(EstadoEmailEnviado.Error, capturado!.Estado);
            Assert.Contains("ResendKey", capturado.Error);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_FalloDeAuditoriaNoRompeElFlujoOmitido()
        {
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("auditoría caída"));

            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan", "https://app.agroform.test/Access/Activar?token=abc", 24);

            auditoria.Verify(
                a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
