using System.Net;
using System.Net.Sockets;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Business.Utilities;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace AgroForm.Tests.Services
{
    public class EmailSmtpAndAuditoriaEdgeTests
    {
        private sealed class FakeSmtpServer : IAsyncDisposable
        {
            private readonly TcpListener _listener;
            private readonly CancellationTokenSource _cts = new();
            private readonly Task _loop;
            private readonly TaskCompletionSource<bool> _mensajeRecibido =
                new(TaskCreationOptions.RunContinuationsAsynchronously);

            public int Port { get; }
            public string MensajeRecibido { get; private set; } = string.Empty;
            public Task MensajeRecibidoTask => _mensajeRecibido.Task;

            public FakeSmtpServer()
            {
                _listener = new TcpListener(IPAddress.Loopback, 0);
                _listener.Start();
                Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _loop = Task.Run(AceptarAsync);
            }

            private async Task AceptarAsync()
            {
                try
                {
                    using var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                    using var stream = client.GetStream();
                    var encodingSinBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                    using var reader = new StreamReader(stream, encodingSinBom, false, 1024, leaveOpen: true);
                    using var writer = new StreamWriter(stream, encodingSinBom, 1024, leaveOpen: true)
                    {
                        NewLine = "\r\n",
                        AutoFlush = true
                    };

                    await writer.WriteLineAsync("220 localhost ESMTP");

                    while (true)
                    {
                        var linea = await reader.ReadLineAsync();
                        if (linea == null)
                            break;

                        if (linea.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase)
                            || linea.StartsWith("HELO", StringComparison.OrdinalIgnoreCase))
                        {
                            await writer.WriteLineAsync("250-localhost");
                            await writer.WriteLineAsync("250 SIZE 10485760");
                        }
                        else if (linea.StartsWith("MAIL FROM", StringComparison.OrdinalIgnoreCase)
                                 || linea.StartsWith("RCPT TO", StringComparison.OrdinalIgnoreCase))
                        {
                            await writer.WriteLineAsync("250 OK");
                        }
                        else if (linea.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
                        {
                            await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                            var contenido = new StringBuilder();
                            while (true)
                            {
                                var lineaDatos = await reader.ReadLineAsync();
                                if (lineaDatos == null || lineaDatos == ".")
                                    break;
                                contenido.AppendLine(lineaDatos.StartsWith("..") ? lineaDatos[1..] : lineaDatos);
                            }

                            MensajeRecibido = contenido.ToString();
                            _mensajeRecibido.TrySetResult(true);
                            await writer.WriteLineAsync("250 OK queued");
                        }
                        else if (linea.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
                        {
                            await writer.WriteLineAsync("221 Bye");
                            break;
                        }
                        else
                        {
                            await writer.WriteLineAsync("250 OK");
                        }
                    }
                }
                catch
                {
                    // El test valida el contenido; si el cliente no completa el diálogo,
                    // el WaitAsync del test falla por timeout.
                }
            }

            public async ValueTask DisposeAsync()
            {
                _cts.Cancel();
                _listener.Stop();
                try
                {
                    await _loop;
                }
                catch
                {
                    // Ignorar errores de cierre del listener.
                }
                _cts.Dispose();
            }
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_EnvioSmtpExitoso_AuditaEnviadoYEnviaHeadersYMultipart()
        {
            await using var servidor = new FakeSmtpServer();
            EmailEnviado? capturado = null;
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.agroform.test",
                    ["Email:OmitirEnvios"] = "false",
                    ["Email:ResendKey"] = "re_test_key",
                    ["Email:FromAddress"] = "no-reply@agroform.test",
                    ["Email:FromName"] = "RindeCampo",
                    ["Email:ReplyTo"] = "soporte@agroform.test",
                    ["Email:ListUnsubscribe"] = "baja@agroform.test",
                    ["Email:SmtpHost"] = "127.0.0.1",
                    ["Email:SmtpPort"] = servidor.Port.ToString(),
                    ["Email:SmtpEnableSsl"] = "false"
                })
                .Build();

            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarActivacionCuentaAsync(
                "juan@example.com",
                "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123",
                24,
                "Licencia:1;Usuario:2");

            await servidor.MensajeRecibidoTask.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.NotNull(capturado);
            Assert.Equal(EstadoEmailEnviado.Enviado, capturado!.Estado);
            Assert.Null(capturado.Error);
            Assert.Equal(TipoEmail.ActivacionCuenta, capturado.Tipo);
            Assert.Equal("juan@example.com", capturado.Destinatarios);
            Assert.Contains("no-reply@agroform.test", servidor.MensajeRecibido);
            Assert.Contains("juan@example.com", servidor.MensajeRecibido);
            Assert.Contains("X-Entity-Ref-ID", servidor.MensajeRecibido);
            Assert.Contains("Reply-To: soporte@agroform.test", servidor.MensajeRecibido);
            Assert.Contains("List-Unsubscribe", servidor.MensajeRecibido);
            Assert.Contains("baja@agroform.test", servidor.MensajeRecibido);
            Assert.Contains("multipart/alternative", servidor.MensajeRecibido);
            Assert.Contains("text/html", servidor.MensajeRecibido);
            Assert.Contains("text/plain", servidor.MensajeRecibido);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_EnvioSmtpExitosoSinReplyToNiListUnsubscribe_NoAgregaEsosHeaders()
        {
            await using var servidor = new FakeSmtpServer();
            EmailEnviado? capturado = null;
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.agroform.test",
                    ["Email:OmitirEnvios"] = "false",
                    ["Email:ResendKey"] = "re_test_key",
                    ["Email:FromAddress"] = "no-reply@agroform.test",
                    ["Email:SmtpHost"] = "127.0.0.1",
                    ["Email:SmtpPort"] = servidor.Port.ToString(),
                    ["Email:SmtpEnableSsl"] = "false"
                })
                .Build();

            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);
            await service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan", "https://app.agroform.test/Access/Activar?token=abc123", 24);
            await servidor.MensajeRecibidoTask.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.NotNull(capturado);
            Assert.Equal(EstadoEmailEnviado.Enviado, capturado!.Estado);
            Assert.DoesNotContain("Reply-To:", servidor.MensajeRecibido);
            Assert.DoesNotContain("List-Unsubscribe", servidor.MensajeRecibido);
            Assert.Contains("From:", servidor.MensajeRecibido);
            Assert.Contains("no-reply@agroform.test", servidor.MensajeRecibido);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_SmtpRechazaConexion_AuditaErrorYRelanza()
        {
            var puertoLibre = ObtenerPuertoLibre();
            EmailEnviado? capturado = null;
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.agroform.test",
                    ["Email:OmitirEnvios"] = "false",
                    ["Email:ResendKey"] = "re_test_key",
                    ["Email:FromAddress"] = "no-reply@agroform.test",
                    ["Email:SmtpHost"] = "127.0.0.1",
                    ["Email:SmtpPort"] = puertoLibre.ToString(),
                    ["Email:SmtpEnableSsl"] = "false"
                })
                .Build();
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await Assert.ThrowsAnyAsync<Exception>(() => service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan", "https://app.agroform.test/Access/Activar?token=abc123", 24));

            Assert.NotNull(capturado);
            Assert.Equal(EstadoEmailEnviado.Error, capturado!.Estado);
            Assert.False(string.IsNullOrWhiteSpace(capturado.Error));
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_FromAddressInvalida_AuditaErrorYRelanza()
        {
            EmailEnviado? capturado = null;
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => capturado = e)
                .Returns(Task.CompletedTask);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.agroform.test",
                    ["Email:OmitirEnvios"] = "false",
                    ["Email:ResendKey"] = "re_test_key",
                    ["Email:FromAddress"] = "no-es-una-direccion"
                })
                .Build();
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await Assert.ThrowsAnyAsync<Exception>(() => service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan", "https://app.agroform.test/Access/Activar?token=abc123", 24));

            Assert.NotNull(capturado);
            Assert.Equal(EstadoEmailEnviado.Error, capturado!.Estado);
        }

        [Fact]
        public void ConfiguracionSmtp_DefaultsEInvalidos_UsaResend()
        {
            var sinConfig = new EmailService(
                new ConfigurationBuilder().Build(),
                NullLogger<EmailService>.Instance,
                Mock.Of<IEmailAuditoriaService>());
            Assert.Equal("smtp.resend.com", sinConfig.SmtpHostConfigurado());
            Assert.Equal(587, sinConfig.SmtpPuertoConfigurado());
            Assert.True(sinConfig.SmtpSslConfigurado());

            var configInvalida = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Email:SmtpHost"] = "   ",
                    ["Email:SmtpPort"] = "no-es-numero",
                    ["Email:SmtpEnableSsl"] = "no-es-bool"
                })
                .Build();
            var serviceInvalido = new EmailService(
                configInvalida,
                NullLogger<EmailService>.Instance,
                Mock.Of<IEmailAuditoriaService>());
            Assert.Equal("smtp.resend.com", serviceInvalido.SmtpHostConfigurado());
            Assert.Equal(587, serviceInvalido.SmtpPuertoConfigurado());
            Assert.True(serviceInvalido.SmtpSslConfigurado());

            foreach (var puertoInvalido in new[] { "0", "-5", "65536" })
            {
                var configPuerto = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Email:SmtpHost"] = " mail.ejemplo.test ",
                        ["Email:SmtpPort"] = puertoInvalido,
                        ["Email:SmtpEnableSsl"] = "false"
                    })
                    .Build();
                var service = new EmailService(
                    configPuerto,
                    NullLogger<EmailService>.Instance,
                    Mock.Of<IEmailAuditoriaService>());
                Assert.Equal("mail.ejemplo.test", service.SmtpHostConfigurado());
                Assert.Equal(587, service.SmtpPuertoConfigurado());
                Assert.False(service.SmtpSslConfigurado());
            }

            var configValida = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Email:SmtpPort"] = "2525",
                    ["Email:SmtpEnableSsl"] = "true"
                })
                .Build();
            var serviceValido = new EmailService(
                configValida,
                NullLogger<EmailService>.Instance,
                Mock.Of<IEmailAuditoriaService>());
            Assert.Equal(2525, serviceValido.SmtpPuertoConfigurado());
            Assert.True(serviceValido.SmtpSslConfigurado());
        }

        [Fact]
        public void LayoutEmail_LogoNulo_UsaStringVacio()
        {
            var html = EmailService.LayoutEmail("<p>Hola</p>", null!);

            Assert.Contains("<img src=\"\" alt=\"RindeCampo\"", html);
            Assert.Contains("<p>Hola</p>", html);
        }

        private static int ObtenerPuertoLibre()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var puerto = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return puerto;
        }

        [Fact]
        public void TipoEmail_Etiqueta_ConTipoConocidoYDesconocido()
        {
            Assert.Equal("Activación de cuenta", TipoEmail.Etiqueta(TipoEmail.ActivacionCuenta));
            Assert.Equal("OtroTipo", TipoEmail.Etiqueta("OtroTipo"));
            Assert.Equal("Sin tipo", TipoEmail.Etiqueta(null));
        }

        public class EmailAuditoriaServiceEdgeTests : ServiceTestBase
        {
            [Fact]
            public async Task RegistrarAsync_FechaDefault_CompletaHoraArgentina()
            {
                var repository = new Mock<IGenericRepository<EmailEnviado>>();
                var unitOfWork = new Mock<IUnitOfWork>();
                unitOfWork.Setup(u => u.Repository<EmailEnviado>()).Returns(repository.Object);
                unitOfWork.Setup(u => u.SaveAsync()).ReturnsAsync(1);

                var auditoria = new EmailAuditoriaService(
                    unitOfWork.Object,
                    NullLogger<EmailAuditoriaService>.Instance,
                    Mock.Of<IUserContext>(),
                    TenantAccessor);

                var mail = new EmailEnviado
                {
                    Fecha = default,
                    Tipo = TipoEmail.ActivacionCuenta,
                    Destinatarios = "juan@example.com",
                    Asunto = "Asunto",
                    CuerpoHtml = "<p>Hola</p>",
                    Estado = EstadoEmailEnviado.Omitido
                };

                await auditoria.RegistrarAsync(mail);

                Assert.NotEqual(default, mail.Fecha);
                repository.Verify(r => r.AddAsync(mail), Times.Once);
            }

            [Fact]
            public async Task RegistrarAsync_FalloDeContextoAlDesacoplar_NoPropaga()
            {
                var email = new EmailEnviado
                {
                    Fecha = TimeHelper.GetArgentinaTime(),
                    Tipo = TipoEmail.ActivacionCuenta,
                    Destinatarios = "juan@example.com",
                    Asunto = "Asunto",
                    CuerpoHtml = "<p>Hola</p>",
                    Estado = EstadoEmailEnviado.Enviado
                };

                var repository = new Mock<IGenericRepository<EmailEnviado>>();
                repository.Setup(r => r.AddAsync(email)).ReturnsAsync(email);

                var unitOfWork = new Mock<IUnitOfWork>();
                unitOfWork.Setup(u => u.Repository<EmailEnviado>()).Returns(repository.Object);
                unitOfWork.Setup(u => u.SaveAsync()).ThrowsAsync(new InvalidOperationException("save caído"));
                unitOfWork.SetupGet(u => u.Context).Throws(new InvalidOperationException("contexto caído"));

                var auditoria = new EmailAuditoriaService(
                    unitOfWork.Object,
                    NullLogger<EmailAuditoriaService>.Instance,
                    Mock.Of<IUserContext>(),
                    TenantAccessor);

                await auditoria.RegistrarAsync(email);
            }
        }
    }
}
