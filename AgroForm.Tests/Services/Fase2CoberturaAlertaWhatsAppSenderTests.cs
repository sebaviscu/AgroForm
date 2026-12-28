using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using Microsoft.Extensions.Configuration;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class Fase2CoberturaAlertaWhatsAppSenderTests
    {
        private static IConfiguration Config(bool habilitado = true)
        {
            var dict = new Dictionary<string, string?>
            {
                ["WhatsApp:Habilitado"] = habilitado ? "true" : "false",
                ["WhatsApp:PhoneNumberId"] = "123456",
                ["WhatsApp:AccessToken"] = "token-test",
                ["WhatsApp:AppSecret"] = "secret-test",
                ["WhatsApp:VerifyToken"] = "verify-test"
            };
            return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("1234567")]
        [InlineData("1234567890123456")]
        [InlineData("sin-digitos")]
        public async Task EnviarAsync_TelefonoInvalido_DevuelveValidationSinLlamarCliente(string? telefono)
        {
            var client = new Mock<IWhatsAppCloudClient>(MockBehavior.Strict);
            var sender = new AlertaWhatsAppSenderService(client.Object, Config());

            var resultado = await sender.EnviarAsync(telefono!, "Alerta de helada");

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            client.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EnviarAsync_NoConfiguradoOMensajeVacio_ValidaAntesDeEnviar()
        {
            var client = new Mock<IWhatsAppCloudClient>(MockBehavior.Strict);
            var noConfigurado = new AlertaWhatsAppSenderService(client.Object, Config(habilitado: false));

            var rNoConfig = await noConfigurado.EnviarAsync("5491155551234", "Alerta");
            Assert.False(rNoConfig.Success);
            Assert.Equal("WHATSAPP_NOT_CONFIGURED", rNoConfig.ErrorCode);

            var configurado = new AlertaWhatsAppSenderService(client.Object, Config());
            foreach (var mensaje in new[] { null, "", "   " })
            {
                var rMensaje = await configurado.EnviarAsync("5491155551234", mensaje!);
                Assert.False(rMensaje.Success);
                Assert.Equal("VALIDATION_ERROR", rMensaje.ErrorCode);
            }

            client.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EnviarAsync_TelefonoConFormatoYExito_NormalizaYDelegaConMensajeTrim()
        {
            var client = new Mock<IWhatsAppCloudClient>();
            var llamada = default(CancellationToken);
            client.Setup(c => c.EnviarTextoAsync("+541155551234", "Alerta de helada", It.IsAny<CancellationToken>()))
                .Callback<string, string, CancellationToken>((_, _, ct) => llamada = ct)
                .ReturnsAsync(OperationResult.SuccessResult());
            var sender = new AlertaWhatsAppSenderService(client.Object, Config());
            using var cts = new CancellationTokenSource();

            var resultado = await sender.EnviarAsync("+54 (11) 5555-1234", "  Alerta de helada  ", cts.Token);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal(cts.Token, llamada);
            client.Verify(c => c.EnviarTextoAsync("+541155551234", "Alerta de helada", cts.Token), Times.Once);
        }

        [Fact]
        public async Task EnviarAsync_PropagaFalloDelCliente()
        {
            var client = new Mock<IWhatsAppCloudClient>();
            client.Setup(c => c.EnviarTextoAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("proveedor caido", "WHATSAPP_ERROR"));
            var sender = new AlertaWhatsAppSenderService(client.Object, Config());

            var resultado = await sender.EnviarAsync("5491155551234", "Alerta");

            Assert.False(resultado.Success);
            Assert.Equal("WHATSAPP_ERROR", resultado.ErrorCode);
            Assert.Equal("proveedor caido", resultado.ErrorMessage);
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", null)]
        [InlineData("1234567", null)]
        [InlineData("1234567890123456", null)]
        [InlineData("+54 9 11 5555-1234", "+5491155551234")]
        [InlineData("1155551234", "+1155551234")]
        public void NormalizarTelefono_ValidaCantidadDeDigitos(string? entrada, string? esperado)
        {
            Assert.Equal(esperado, AlertaWhatsAppSenderService.NormalizarTelefono(entrada));
        }
    }
}
