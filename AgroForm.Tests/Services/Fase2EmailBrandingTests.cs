using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Business.Utilities;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2EmailBrandingTests
    {
        private const string LogoPngDataUri =
            "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

        private static IConfiguration CrearConfig(Dictionary<string, string?> valores)
            => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

        private static MarcaEmailDto MarcaValida() => new()
        {
            NombreComercial = "Agro Norter",
            EmailContacto = "asesor@agronorter.test",
            TelefonoContacto = "+54 11 5555 0000",
            ColorPrimario = "#0d6efd",
            ColorSecundario = "#20c997",
            TextoPie = "Asesoría agronómica independiente",
            LogoDataUri = LogoPngDataUri
        };

        private static Mock<IEmailAuditoriaService> CrearAuditoria(out Func<EmailEnviado?> capturado)
        {
            EmailEnviado? ultimo = null;
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) => ultimo = e)
                .Returns(Task.CompletedTask);
            capturado = () => ultimo;
            return auditoria;
        }

        [Fact]
        public void EmailMarcaHelper_CrearDesdePublica_SaneaCamposYDescartaValoresInseguros()
        {
            var publica = new MarcaAsesorPublicaDto
            {
                NombreComercial = "  Asesor <script>& \"Cía\"\r\n  ",
                EmailContacto = "  contacto@asesor.test  ",
                TelefonoContacto = " +54 11 5555 0000 ",
                ColorPrimario = "#0d6efd",
                ColorSecundario = "#ffffff",
                TextoPie = "  Pie\ncon control  ",
                LogoDataUri = "javascript:alert(1)"
            };

            var dto = EmailMarcaHelper.CrearDesdePublica(publica);

            Assert.NotNull(dto);
            Assert.Equal("Asesor <script>& \"Cía\"", dto!.NombreComercial);
            Assert.Equal("contacto@asesor.test", dto.EmailContacto);
            Assert.Equal("+54 11 5555 0000", dto.TelefonoContacto);
            Assert.Equal("#0D6EFD", dto.ColorPrimario);
            Assert.Null(dto.ColorSecundario);
            Assert.Equal("Pie con control", dto.TextoPie);
            Assert.Null(dto.LogoDataUri);

            Assert.Null(EmailMarcaHelper.CrearDesdePublica(null));
            Assert.Null(EmailMarcaHelper.CrearDesdePublica(new MarcaAsesorPublicaDto { NombreComercial = "   " }));

            var conLogo = EmailMarcaHelper.CrearDesdePublica(new MarcaAsesorPublicaDto
            {
                NombreComercial = "Agro",
                LogoDataUri = LogoPngDataUri
            });
            Assert.NotNull(conLogo);
            Assert.Equal(LogoPngDataUri, conLogo!.LogoDataUri);

            var svg = EmailMarcaHelper.CrearDesdePublica(new MarcaAsesorPublicaDto
            {
                NombreComercial = "Agro",
                LogoDataUri = "data:image/svg+xml;base64,PHN2Zz4="
            });
            Assert.Null(svg!.LogoDataUri);
        }

        [Fact]
        public void EmailMarcaHelper_CrearDesdeMarca_UsaMapeoPublicoYLogoValidado()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "Campo Asesor",
                EmailContacto = "hola@campo.test",
                ColorPrimario = "#0d6efd",
                TextoPie = "Pie",
                LogoContenido = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 }
            };

            var dto = EmailMarcaHelper.CrearDesdeMarca(marca);

            Assert.NotNull(dto);
            Assert.Equal("Campo Asesor", dto!.NombreComercial);
            Assert.NotNull(dto.LogoDataUri);
            Assert.StartsWith("data:image/png;base64,", dto.LogoDataUri);
            Assert.Null(EmailMarcaHelper.CrearDesdeMarca(null));
        }

        [Fact]
        public void ActivacionCuentaBodyConMarca_EscapaMarcaYUsaColoresLogoYSubtitulo()
        {
            var marca = new MarcaEmailDto
            {
                NombreComercial = "<script>alert(1)</script> & \"Cía\"",
                EmailContacto = "contacto<script>@x.test",
                TelefonoContacto = "<b>+54</b> & \"11\"",
                ColorPrimario = "#0d6efd",
                ColorSecundario = "#20c997",
                TextoPie = "Pie <img src=x onerror=alert(1)> & \"fin\"",
                LogoDataUri = LogoPngDataUri
            };
            const string url = "https://app.agroform.test/Access/Activar?token=abc123";

            var html = EmailService.ActivacionCuentaBodyConMarca(
                "Juan <b>", url, "https://app.agroform.test/images/logo.png", 24, marca);

            Assert.DoesNotContain("<script>alert(1)</script>", html);
            Assert.DoesNotContain("<img src=x", html);
            var nombreEsperado = WebUtility.HtmlEncode(
                EmailMarcaHelper.SanitizarTexto(marca.NombreComercial, EmailMarcaHelper.MaxNombre));
            Assert.Contains(nombreEsperado, html);
            Assert.Contains("vía RindeCampo", html);
            Assert.Contains("Enviado a través de RindeCampo", html);
            Assert.Contains("Este correo es de", html);
            Assert.Contains("background-color:#0D6EFD", html);
            Assert.Contains("border-top:4px solid #20C997", html);
            Assert.Contains($"src=\"{LogoPngDataUri}\"", html);
            Assert.Contains(WebUtility.HtmlEncode("contacto<script>@x.test"), html);
            Assert.Contains(WebUtility.HtmlEncode("<b>+54</b> & \"11\""), html);
            Assert.Contains(WebUtility.HtmlEncode("Pie <img src=x onerror=alert(1)> & \"fin\""), html);
            Assert.Contains("Hola Juan &lt;b&gt;", html);
            Assert.Contains("24 horas", html);
        }

        [Fact]
        public void ActivacionCuentaBodyConMarca_LogoInvalido_CaeAlLogoPublicoRindeCampo()
        {
            var marca = new MarcaEmailDto
            {
                NombreComercial = "Agro",
                LogoDataUri = "javascript:alert(1)"
            };

            var html = EmailService.ActivacionCuentaBodyConMarca(
                "Juan", "https://app.agroform.test/Access/Activar?token=abc",
                "https://app.agroform.test/images/logo.png", 24, marca);

            Assert.DoesNotContain("javascript:", html);
            Assert.Contains("src=\"https://app.agroform.test/images/logo.png\"", html);
        }

        [Fact]
        public void AvisoSuscripcionBodyConMarca_EscapaDatosYUsaPieYContacto()
        {
            var marca = MarcaValida();
            marca.NombreComercial = "Asesor <script>";
            marca.TextoPie = "Pie <b>&</b>";

            var html = EmailService.AvisoSuscripcionBodyConMarca(
                "<i>Admin</i>",
                "Asunto <b>",
                "Mensaje <img src=x onerror=alert(1)>",
                "https://app.agroform.test/images/logo.png",
                marca);

            Assert.DoesNotContain("<script>", html);
            Assert.DoesNotContain("<img src=x", html);
            Assert.Contains(WebUtility.HtmlEncode("Asesor <script>"), html);
            Assert.Contains(WebUtility.HtmlEncode("Asunto <b>"), html);
            Assert.Contains(WebUtility.HtmlEncode("Mensaje <img src=x onerror=alert(1)>"), html);
            Assert.Contains(WebUtility.HtmlEncode("Pie <b>&</b>"), html);
            Assert.Contains("asesor@agronorter.test", html);
            Assert.Contains("+54 11 5555 0000", html);
            Assert.Contains("vía RindeCampo", html);
            Assert.Contains("Enviado a través de RindeCampo", html);
        }

        [Fact]
        public async Task EnviarAvisoSuscripcionAsync_OmitirEnviosConMarca_AuditaEmisorYHtmlConMarca()
        {
            var auditoria = CrearAuditoria(out var capturado);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin", "Pago rechazado", "Regularizá el pago",
                "Licencia:1", MarcaValida());

            var mail = capturado();
            Assert.NotNull(mail);
            Assert.Equal(TipoEmail.AvisoSuscripcion, mail!.Tipo);
            Assert.Equal(EstadoEmailEnviado.Omitido, mail.Estado);
            Assert.Equal("Agro Norter vía RindeCampo", mail.Emisor);
            Assert.Equal("Pago rechazado", mail.Asunto);
            Assert.Equal("admin@test.local", mail.Destinatarios);
            Assert.Equal("Licencia:1", mail.Referencia);
            Assert.Contains("Agro Norter", mail.CuerpoHtml);
            Assert.Contains("vía RindeCampo", mail.CuerpoHtml);
            Assert.Contains(LogoPngDataUri, mail.CuerpoHtml);
            Assert.Contains("#0D6EFD", mail.CuerpoHtml);
            Assert.Contains(WebUtility.HtmlEncode("Asesoría agronómica independiente"), mail.CuerpoHtml);
            Assert.Contains("asesor@agronorter.test", mail.CuerpoHtml);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_SinMarcaOMarcaVacia_MantieneHtmlYEmisorRindeCampo()
        {
            var auditoria = CrearAuditoria(out var capturado);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true",
                ["Email:FromName"] = "Mi Campo"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);
            const string url = "https://app.agroform.test/Access/Activar?token=abc";
            var htmlEsperado = EmailService.ActivacionCuentaBody(
                "Juan", url, "https://app.agroform.test/images/logo.png", 24);

            await service.EnviarActivacionCuentaAsync("juan@example.com", "Juan", url, 24);
            var sinMarca = capturado();
            Assert.NotNull(sinMarca);
            Assert.Equal("Mi Campo", sinMarca!.Emisor);
            Assert.Equal(htmlEsperado, sinMarca.CuerpoHtml);

            await service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan", url, 24, null,
                new MarcaEmailDto { NombreComercial = "   ", ColorPrimario = "red" });
            var marcaVacia = capturado();
            Assert.NotNull(marcaVacia);
            Assert.Equal("Mi Campo", marcaVacia!.Emisor);
            Assert.Equal(htmlEsperado, marcaVacia.CuerpoHtml);
        }

        [Fact]
        public async Task EnviarAvisoSuscripcionAsync_SinMarca_MantieneHtmlYEmisorRindeCampo()
        {
            var auditoria = CrearAuditoria(out var capturado);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "true",
                ["Email:FromName"] = "   "
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);
            var htmlEsperado = EmailService.AvisoSuscripcionBody(
                "Admin", "Pago rechazado", "Regularizá el pago", "https://app.agroform.test/images/logo.png");

            await service.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin", "Pago rechazado", "Regularizá el pago");

            var mail = capturado();
            Assert.NotNull(mail);
            Assert.Equal("RindeCampo", mail!.Emisor);
            Assert.Equal(htmlEsperado, mail.CuerpoHtml);
        }

        [Fact]
        public void EmailMarcaHelper_SanitizarDisplayName_EliminaCrLfComillasYControles()
        {
            var limpio = EmailMarcaHelper.SanitizarDisplayName("Asesor\r\nBcc: victima@evil.test\t\"X\"  ");

            Assert.DoesNotContain("\r", limpio);
            Assert.DoesNotContain("\n", limpio);
            Assert.DoesNotContain("\"", limpio);
            Assert.DoesNotContain("\t", limpio);
            Assert.StartsWith("Asesor Bcc: victima@evil.test", limpio);
            Assert.EndsWith("X", limpio);
        }

        [Fact]
        public async Task EnviarAvisoSuscripcionAsync_ConMarca_SmtpUsaDisplayNameVíaRindeCampoYSinCabecerasInyectadas()
        {
            await using var servidor = new FakeSmtpServer();
            var auditoria = CrearAuditoria(out var capturado);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test",
                ["Email:OmitirEnvios"] = "false",
                ["Email:ResendKey"] = "re_test_key",
                ["Email:FromAddress"] = "no-reply@rindecampo.test",
                ["Email:FromName"] = "RindeCampo",
                ["Email:ReplyTo"] = "soporte@rindecampo.test",
                ["Email:ListUnsubscribe"] = "baja@rindecampo.test",
                ["Email:SmtpHost"] = "127.0.0.1",
                ["Email:SmtpPort"] = servidor.Port.ToString(CultureInfo.InvariantCulture),
                ["Email:SmtpEnableSsl"] = "false"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);
            var marca = MarcaValida();
            marca.NombreComercial = "Asesor Malo\r\nBcc: victima@evil.test \"X\"";

            await service.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin", "Asunto", "Mensaje", "Licencia:1", marca);
            await servidor.MensajeRecibidoTask.WaitAsync(TimeSpan.FromSeconds(10));

            var mensaje = servidor.MensajeRecibido;
            var from = ObtenerEncabezado(mensaje, "From");
            var fromDecodificado = DecodificarEncodedWords(from);
            Assert.Contains("no-reply@rindecampo.test", from);
            Assert.Contains("Asesor Malo Bcc: victima@evil.test X", fromDecodificado);
            Assert.Contains("vía RindeCampo", fromDecodificado);

            Assert.Equal(string.Empty, ObtenerEncabezado(mensaje, "Bcc"));
            Assert.DoesNotContain("\r\nBcc:", mensaje, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\nBcc:", mensaje, StringComparison.OrdinalIgnoreCase);

            Assert.Contains("soporte@rindecampo.test", ObtenerEncabezado(mensaje, "Reply-To"));
            Assert.Contains("baja@rindecampo.test", ObtenerEncabezado(mensaje, "List-Unsubscribe"));
            var cabeceras = ObtenerBloqueCabeceras(mensaje);
            Assert.DoesNotContain("asesor@agronorter.test", cabeceras);

            Assert.NotNull(capturado());
            Assert.Equal("Asesor Malo Bcc: victima@evil.test X vía RindeCampo", capturado()!.Emisor);
            Assert.DoesNotContain("\r", capturado()!.Emisor);
            Assert.DoesNotContain("\n", capturado()!.Emisor);
            Assert.Equal(EstadoEmailEnviado.Enviado, capturado()!.Estado);
        }

        private static string ObtenerBloqueCabeceras(string mensaje)
        {
            var indice = mensaje.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (indice < 0)
                indice = mensaje.IndexOf("\n\n", StringComparison.Ordinal);
            return indice >= 0 ? mensaje[..indice] : mensaje;
        }

        private static string ObtenerEncabezado(string mensaje, string nombre)
        {
            var cabeceras = ObtenerBloqueCabeceras(mensaje);
            var desplegadas = Regex.Replace(cabeceras, @"\r?\n[ \t]+", " ");
            var match = Regex.Match(
                desplegadas,
                $@"^{Regex.Escape(nombre)}:\s*(.+)$",
                RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.Trim() : string.Empty;
        }

        private static string DecodificarEncodedWords(string valor)
        {
            var sinEspaciosEntrePalabras = Regex.Replace(valor, @"(\?=)\s+(=\?)", "$1$2");
            return Regex.Replace(
                sinEspaciosEntrePalabras,
                @"=\?utf-?8\?([bq])\?([^?]+)\?=",
                match =>
                {
                    var codificacion = match.Groups[1].Value;
                    var texto = match.Groups[2].Value;
                    if (string.Equals(codificacion, "B", StringComparison.OrdinalIgnoreCase))
                        return Encoding.UTF8.GetString(Convert.FromBase64String(texto));

                    var bytes = new List<byte>();
                    var espacio = texto.Replace('_', ' ');
                    for (var i = 0; i < espacio.Length; i++)
                    {
                        if (espacio[i] == '=' && i + 2 < espacio.Length
                            && byte.TryParse(espacio.Substring(i + 1, 2), NumberStyles.HexNumber,
                                CultureInfo.InvariantCulture, out var byteHex))
                        {
                            bytes.Add(byteHex);
                            i += 2;
                            continue;
                        }

                        bytes.AddRange(Encoding.UTF8.GetBytes(espacio[i].ToString()));
                    }

                    return Encoding.UTF8.GetString(bytes.ToArray());
                },
                RegexOptions.IgnoreCase);
        }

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
    }

    public class Fase2EmailBrandingFlujosTests : ServiceTestBase
    {
        private const int PlanConMarcaId = 40;
        private const int PlanSinMarcaId = 41;

        private async Task SembrarPlanesAsync()
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = PlanConMarcaId,
                Codigo = PlanLicencia.CodigoAsesorEmpresa,
                Nombre = "Asesor/Empresa",
                PermiteMarcaAsesor = true,
                Activo = true
            });
            await AddTestDataAsync(new PlanLicencia
            {
                Id = PlanSinMarcaId,
                Codigo = PlanLicencia.CodigoGratuito,
                Nombre = "Gratuito",
                PermiteMarcaAsesor = false,
                Activo = true
            });
        }

        private async Task SembrarMarcaAsync(int idLicencia = 1)
        {
            await AddTestDataAsync(new MarcaAsesor
            {
                Id = 1,
                IdLicencia = idLicencia,
                NombreComercial = "Campo Asesor",
                EmailContacto = "asesor@campo.test",
                TelefonoContacto = "+54 11 5555 0000",
                ColorPrimario = "#0d6efd",
                ColorSecundario = "#20c997",
                TextoPie = "Pie asesor"
            });
        }

        private Mock<IEmailService> CrearEmailMockCapturandoMarca(out Func<MarcaEmailDto?> capturada)
        {
            MarcaEmailDto? ultima = null;
            var email = new Mock<IEmailService>();
            email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Callback<string, string, string, string, string?, MarcaEmailDto?>(
                    (_, _, _, _, _, marca) => ultima = marca)
                .Returns(Task.CompletedTask);
            capturada = () => ultima;
            return email;
        }

        private async Task<AlertasService> CrearAlertasConReglaEmailAsync(Mock<IEmailService> email)
        {
            await SembrarPlanesAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                IdPlan = PlanConMarcaId,
                EsPlanGratuito = false
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Campo Norte",
                Latitud = -34.6,
                Longitud = -58.4
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 1,
                IdLicencia = 1,
                Nombre = "Admin Uno",
                Email = "admin@test.local",
                Rol = Roles.Administrador,
                Activo = true
            });
            await AddTestDataAsync(new ReglaAlerta
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                Tipo = TipoAlerta.Helada,
                ParametrosJson = "{\"TemperaturaMinimaC\":0}",
                Canales = "email",
                IdUsuarioCreador = 1,
                Activa = true,
                Descripcion = "Regla helada"
            });

            var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(-34.6, -58.4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new OpenMeteoResponse
                {
                    Daily = new OpenMeteoDaily
                    {
                        Time = new List<string> { ahora.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                        Temperature2mMin = new List<double> { -1.0 }
                    }
                });

            return new AlertasService(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<ServiceBase<ReglaAlerta>>>(),
                GetService<IUserContext>(),
                TenantAccessor,
                openMeteo.Object,
                email.Object,
                null,
                null,
                new ConfigurationBuilder().Build());
        }

        [Fact]
        public async Task AlertasService_ConPlanQuePermiteMarca_PasaMarcaDeLaLicenciaAlEmail()
        {
            var email = CrearEmailMockCapturandoMarca(out var marcaCapturada);
            var servicio = await CrearAlertasConReglaEmailAsync(email);
            await SembrarMarcaAsync(1);

            var result = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
            var marca = marcaCapturada();
            Assert.NotNull(marca);
            Assert.Equal("Campo Asesor", marca!.NombreComercial);
            Assert.Equal("asesor@campo.test", marca.EmailContacto);
            Assert.Equal("#0D6EFD", marca.ColorPrimario);
            Assert.Equal("Pie asesor", marca.TextoPie);
        }

        [Fact]
        public async Task AlertasService_PlanGratuitoSinPermiso_NoAplicaMarcaAunqueExista()
        {
            var email = CrearEmailMockCapturandoMarca(out var marcaCapturada);
            var servicio = await CrearAlertasConReglaEmailAsync(email);
            // Cambiamos la licencia a Plan Gratuito y dejamos una MarcaAsesor cargada:
            // el plan debe ganar (fail-closed) y el email sale como RindeCampo.
            using (TenantAccessor.BeginSystemScope("ajustar plan"))
            {
                var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == 1);
                licencia.IdPlan = PlanSinMarcaId;
                licencia.EsPlanGratuito = true;
                await DbContext.SaveChangesAsync();
            }
            DbContext.ChangeTracker.Clear();
            await SembrarMarcaAsync(1);

            var result = await servicio.EvaluarLicenciaAsync(1, new DateTime(2026, 7, 10, 7, 0, 0));

            Assert.True(result.Success);
            Assert.Equal(1, result.Data!.AlertasEnviadas);
            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin@test.local", "Admin Uno", "Alerta de helada",
                It.Is<string>(m => m.Contains("Helada prevista")),
                It.Is<string>(r => r.StartsWith("Alerta:1:regla:1:helada:")),
                null), Times.Once);
            Assert.Null(marcaCapturada());
        }

        private async Task<SuscripcionVigenciaService> CrearSuscripcionAsync(
            int idPlan,
            Mock<IEmailService> email)
        {
            await SembrarPlanesAsync();
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia 1",
                Activo = true,
                EsPlanGratuito = false,
                IdPlan = idPlan
            });
            await AddTestDataAsync(new SuscripcionMercadoPago
            {
                Id = 1,
                IdLicencia = 1,
                IdPlan = idPlan,
                PreapprovalId = "pre-1",
                ExternalReference = "licencia-1-ref",
                Estado = "authorized",
                Monto = 29900m,
                Moneda = "ARS",
                FrecuenciaMeses = 1,
                FechaInicio = new DateTime(2026, 1, 1),
                FechaFinPeriodo = new DateTime(2026, 12, 22)
            });
            await AddTestDataAsync(new Usuario
            {
                Id = 10,
                IdLicencia = 1,
                Nombre = "Admin 1",
                Email = "admin1@test.local",
                Rol = Roles.Administrador,
                Activo = true,
                EmailConfirmed = true
            });

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:GraciaDias"] = "5"
                })
                .Build();

            return new SuscripcionVigenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<SuscripcionVigenciaService>.Instance,
                TenantAccessor,
                email.Object,
                config);
        }

        private Mock<IEmailService> CrearEmailMockSuscripcion(out Func<MarcaEmailDto?> capturada)
        {
            MarcaEmailDto? ultima = null;
            var email = new Mock<IEmailService>();
            email.Setup(e => e.EnviarAvisoSuscripcionAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Callback<string, string, string, string, string?, MarcaEmailDto?>(
                    (_, _, _, _, _, marca) => ultima = marca)
                .Returns(Task.CompletedTask);
            capturada = () => ultima;
            return email;
        }

        [Fact]
        public async Task SuscripcionAvisos_ConPlanQuePermiteMarca_PasaMarcaDeLicenciaAlEmail()
        {
            var email = CrearEmailMockSuscripcion(out var marcaCapturada);
            var servicio = await CrearSuscripcionAsync(PlanConMarcaId, email);
            await SembrarMarcaAsync(1);

            var cambios = await servicio.EvaluarAsync(new DateTime(2026, 12, 23, 10, 0, 0));

            Assert.Equal(1, cambios);
            var marca = marcaCapturada();
            Assert.NotNull(marca);
            Assert.Equal("Campo Asesor", marca!.NombreComercial);
            Assert.Equal("asesor@campo.test", marca.EmailContacto);
            Assert.Equal("#0D6EFD", marca.ColorPrimario);
        }

        [Fact]
        public async Task SuscripcionAvisos_PlanSinPermisoDeMarca_EnviaSinMarcaRindeCampo()
        {
            var email = CrearEmailMockSuscripcion(out var marcaCapturada);
            var servicio = await CrearSuscripcionAsync(PlanSinMarcaId, email);
            await SembrarMarcaAsync(1);

            var cambios = await servicio.EvaluarAsync(new DateTime(2026, 12, 23, 10, 0, 0));

            Assert.Equal(1, cambios);
            email.Verify(e => e.EnviarAvisoSuscripcionAsync(
                "admin1@test.local", "Admin 1", "Aviso de tu suscripción en RindeCampo",
                It.IsAny<string>(), "Licencia:1", null), Times.Once);
            Assert.Null(marcaCapturada());
        }

        [Fact]
        public async Task RegistroService_ActivacionPublica_EnviaSinMarcaRindeCampo()
        {
            MarcaEmailDto? marcaCapturada = null;
            var llamadas = 0;
            var email = new Mock<IEmailService>();
            email.Setup(e => e.EnviarActivacionCuentaAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<MarcaEmailDto?>()))
                .Callback<string, string, string, int, string?, MarcaEmailDto?>(
                    (_, _, _, _, _, marca) =>
                    {
                        marcaCapturada = marca;
                        llamadas++;
                    })
                .Returns(Task.CompletedTask);

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.agroform.test",
                    ["Registro:TokenHorasVigencia"] = "24"
                })
                .Build();
            var servicio = new RegistroService(
                GetService<IUnitOfWork>(),
                NullLogger<RegistroService>.Instance,
                TenantAccessor,
                email.Object,
                config);

            var result = await servicio.RegistrarAsync(new RegistroUsuarioRequest
            {
                Nombre = "Juan Pérez",
                Email = "juan@example.com",
                Password = "Password123!",
                RazonSocial = "Estancia La Esperanza",
                Telefono = "+5493410000000",
                AceptaTerminos = true
            });

            Assert.True(result.Success);
            Assert.Equal(1, llamadas);
            Assert.Null(marcaCapturada);
        }
    }
}
