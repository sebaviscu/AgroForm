using System.Net;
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
    public class EmailServiceCoverageTests
    {
        private static IConfiguration CrearConfig(Dictionary<string, string?> valores)
            => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

        private static Mock<IEmailAuditoriaService> CrearAuditoria(
            out Func<EmailEnviado?> capturado,
            out Func<int> llamadas,
            bool fallar = false)
        {
            EmailEnviado? ultimo = null;
            var total = 0;
            var auditoria = new Mock<IEmailAuditoriaService>();
            auditoria
                .Setup(a => a.RegistrarAsync(It.IsAny<EmailEnviado>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviado, CancellationToken>((e, _) =>
                {
                    ultimo = e;
                    total++;
                })
                .Returns(() => fallar
                    ? Task.FromException(new InvalidOperationException("auditoría caída"))
                    : Task.CompletedTask);

            capturado = () => ultimo;
            llamadas = () => total;
            return auditoria;
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void ActivacionCuentaBody_NombreNuloOVacio_UsaSaludoHola(string? nombre)
        {
            var html = EmailService.ActivacionCuentaBody(
                nombre,
                "https://app.agroform.test/Access/Activar?token=abc123",
                "https://app.agroform.test/images/logo.png",
                24);

            Assert.Contains("Hola, gracias por registrarte.", html);
            Assert.DoesNotContain("Hola ,", html);
        }

        [Fact]
        public void ActivacionCuentaBody_EscapaNombreYUrl()
        {
            var url = "https://app.agroform.test/Access/Activar?token=a&b=\"><script>alert(2)</script>";
            var logo = "https://app.agroform.test/images/logo.png";
            var nombre = "<script>alert(1)</script> & Cía";

            var html = EmailService.ActivacionCuentaBody(nombre, url, logo, 24);

            Assert.DoesNotContain("<script>alert(1)</script>", html);
            Assert.DoesNotContain("<script>alert(2)</script>", html);
            Assert.DoesNotContain(url, html);
            Assert.Contains(WebUtility.HtmlEncode(nombre), html);
            Assert.Contains(WebUtility.HtmlEncode(url), html);
            Assert.Contains(logo, html);
        }

        [Fact]
        public void ActivacionCuentaBody_LogoUrlConComillasSeEscapa()
        {
            var logo = "https://app.agroform.test/images/logo.png?x=\"><b>";

            var html = EmailService.ActivacionCuentaBody(
                "Juan", "https://app.agroform.test/Access/Activar?token=abc123", logo, 24);

            Assert.Contains($"src=\"{WebUtility.HtmlEncode(logo)}\"", html);
            Assert.DoesNotContain(logo, html);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void ActivacionCuentaBody_HorasCeroONegativas_MuestraUnaHora(int horas)
        {
            var html = EmailService.ActivacionCuentaBody(
                "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123",
                "https://app.agroform.test/images/logo.png",
                horas);

            Assert.Contains("<strong>1 horas</strong>", html);
            Assert.DoesNotContain($"{horas} horas", html);
        }

        [Fact]
        public void ActivacionCuentaBody_IncluyeBotonAvisoDeUnSoloUsoYUrlDeRespaldo()
        {
            const string url = "https://app.agroform.test/Access/Activar?token=abc123";
            var html = EmailService.ActivacionCuentaBody(
                "Juan",
                url,
                "https://app.agroform.test/images/logo.png",
                48);

            Assert.Contains("Activar mi cuenta", html);
            Assert.Contains($"href=\"{url}\"", html);
            Assert.Contains("48 horas", html);
            Assert.Contains("una sola vez", html);
            Assert.Contains("Si no fuiste vos, ignorá este mail", html);
            Assert.Contains("Si el botón no abre", html);
            Assert.True(html.Split(url).Length - 1 >= 2, "La URL debe aparecer en el botón y como respaldo.");
        }

        [Fact]
        public void LayoutEmail_EnvuelveContenidoConLogoYPieAutomatico()
        {
            var html = EmailService.LayoutEmail(
                "<p>Contenido del mail</p>",
                "https://app.agroform.test/images/logo.png");

            Assert.StartsWith("<!DOCTYPE html>", html);
            Assert.Contains("lang=\"es\"", html);
            Assert.Contains("<p>Contenido del mail</p>", html);
            Assert.Contains("src=\"https://app.agroform.test/images/logo.png\"", html);
            Assert.Contains("Este es un correo automático. Por favor no responder.", html);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("\t\n")]
        public void HtmlToPlainText_NullVacioOEspacios_DevuelveVacio(string? html)
        {
            Assert.Equal(string.Empty, EmailService.HtmlToPlainText(html));
        }

        [Fact]
        public void HtmlToPlainText_ConvierteBrParrafosListasYEntidades()
        {
            var texto = EmailService.HtmlToPlainText(
                "<p>Hola <strong>Juan</strong> &amp; familia</p><br/><ul><li>Uno</li><li>Dos</li></ul><div>Tres &lt;fin&gt;</div>");

            Assert.Contains("Hola Juan & familia", texto);
            Assert.Contains("Uno", texto);
            Assert.Contains("Dos", texto);
            Assert.Contains("Tres <fin>", texto);
            Assert.Contains("\n", texto);
            Assert.DoesNotContain("<p>", texto);
            Assert.DoesNotContain("<br", texto);
            Assert.DoesNotContain("&amp;", texto);
            Assert.DoesNotContain("&lt;", texto);
        }

        [Fact]
        public void HtmlToPlainText_ColapsaEspaciosYLineasVacias()
        {
            var texto = EmailService.HtmlToPlainText(
                "<p>  Hola    mundo\t\tcruel  </p><p></p><p>   </p><p>Fin</p>");

            Assert.Contains("Hola mundo cruel", texto);
            Assert.EndsWith("Fin", texto);
            Assert.DoesNotContain("  ", texto);
            Assert.DoesNotContain("\n\n\n", texto);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_OmitirEnviosConFromNameConfigurado_AuditaOmitidoConMarcaYNormalizaDestinatario()
        {
            var auditoria = CrearAuditoria(out var capturado, out _);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["App:PublicBaseUrl"] = "https://app.agroform.test/",
                ["Email:OmitirEnvios"] = "true",
                ["Email:FromName"] = "  Mi Campo  "
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarActivacionCuentaAsync(
                "  juan@example.com  ", "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123", 24,
                "Licencia:7;Usuario:9");

            var mail = capturado();
            Assert.NotNull(mail);
            Assert.Equal(TipoEmail.ActivacionCuenta, mail!.Tipo);
            Assert.Equal("juan@example.com", mail.Destinatarios);
            Assert.Equal("Activá tu cuenta en RindeCampo", mail.Asunto);
            Assert.Equal(EstadoEmailEnviado.Omitido, mail.Estado);
            Assert.Equal("Envío omitido por configuración.", mail.Error);
            Assert.Equal("Mi Campo", mail.Emisor);
            Assert.Equal("Licencia:7;Usuario:9", mail.Referencia);
            Assert.Contains("https://app.agroform.test/images/logo.png", mail.CuerpoHtml);
            Assert.Contains("https://app.agroform.test/Access/Activar?token=abc123", mail.CuerpoHtml);
            Assert.Contains("24 horas", mail.CuerpoHtml);
            Assert.InRange(
                mail.Fecha,
                TimeHelper.GetArgentinaTime().AddMinutes(-1),
                TimeHelper.GetArgentinaTime().AddMinutes(1));
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_FromNameVacio_UsaFallbackRindeCampo()
        {
            var auditoria = CrearAuditoria(out var capturado, out _);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["Email:OmitirEnvios"] = "true",
                ["Email:FromName"] = "   "
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            await service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123", 24);

            Assert.NotNull(capturado());
            Assert.Equal("RindeCampo", capturado()!.Emisor);
            Assert.Contains("https://localhost:7001/images/logo.png", capturado()!.CuerpoHtml);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_OmitirEnviosInvalido_SeTrataComoFalseYFallaSinResendKey()
        {
            var auditoria = CrearAuditoria(out var capturado, out var llamadas);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["Email:OmitirEnvios"] = "no-es-booleano",
                ["Email:FromAddress"] = "no-reply@agroform.test"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123", 24));

            Assert.Contains("ResendKey", ex.Message);
            Assert.Equal(1, llamadas());
            Assert.NotNull(capturado());
            Assert.Equal(EstadoEmailEnviado.Error, capturado()!.Estado);
            Assert.Contains("ResendKey", capturado()!.Error);
            Assert.Equal("juan@example.com", capturado()!.Destinatarios);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_SinFromAddressConResendKey_AuditaErrorYRelanza()
        {
            var auditoria = CrearAuditoria(out var capturado, out _);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["Email:OmitirEnvios"] = "false",
                ["Email:ResendKey"] = "re_clave_ficticia"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123", 24));

            Assert.Contains("FromAddress", ex.Message);
            Assert.IsType<InvalidOperationException>(ex.InnerException);
            Assert.NotNull(capturado());
            Assert.Equal(EstadoEmailEnviado.Error, capturado()!.Estado);
            Assert.Contains("FromAddress", capturado()!.Error);
            Assert.Equal("RindeCampo", capturado()!.Emisor);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_SinDestinatarios_AuditaErrorYRelanzaSinAbrirSmtp()
        {
            var auditoria = CrearAuditoria(out var capturado, out _);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["Email:OmitirEnvios"] = "false"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => service.EnviarActivacionCuentaAsync(
                "   ", "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123", 24));

            Assert.Contains("destinatarios", ex.Message);
            Assert.NotNull(capturado());
            Assert.Equal(EstadoEmailEnviado.Error, capturado()!.Estado);
            Assert.Equal(string.Empty, capturado()!.Destinatarios);
            Assert.Contains("destinatarios", capturado()!.Error);
        }

        [Fact]
        public async Task EnviarActivacionCuentaAsync_FalloDeAuditoriaEnCaminoDeErrorNoOcultaElErrorOriginal()
        {
            var auditoria = CrearAuditoria(out _, out var llamadas, fallar: true);
            var config = CrearConfig(new Dictionary<string, string?>
            {
                ["Email:OmitirEnvios"] = "false",
                ["Email:ResendKey"] = "re_clave_ficticia"
            });
            var service = new EmailService(config, NullLogger<EmailService>.Instance, auditoria.Object);

            var ex = await Assert.ThrowsAnyAsync<Exception>(() => service.EnviarActivacionCuentaAsync(
                "juan@example.com", "Juan",
                "https://app.agroform.test/Access/Activar?token=abc123", 24));

            Assert.Contains("FromAddress", ex.Message);
            Assert.DoesNotContain("auditoría caída", ex.Message);
            Assert.Equal(1, llamadas());
        }
    }

    public class EmailServiceCoverageTestsAuditoria : ServiceTestBase
    {
        private readonly EmailAuditoriaService _service;

        public EmailServiceCoverageTestsAuditoria()
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
            _service = new EmailAuditoriaService(
                GetService<IUnitOfWork>(),
                NullLogger<EmailAuditoriaService>.Instance,
                userContext.Object,
                TenantAccessor);
        }

        private static EmailEnviado CrearMail(
            string tipo,
            string estado,
            string destinatario,
            string asunto,
            DateTime fecha,
            string? referencia = null) => new()
        {
            Fecha = fecha,
            Tipo = tipo,
            Estado = estado,
            Destinatarios = destinatario,
            Asunto = asunto,
            CuerpoHtml = "<p>cuerpo</p>",
            Emisor = "RindeCampo",
            Referencia = referencia,
            Error = estado == EstadoEmailEnviado.Error ? "boom" : null
        };

        [Fact]
        public async Task ListarAsync_FiltrosCombinadosYBusquedaEnDestinatarioAsuntoYReferencia()
        {
            var baseFecha = TimeHelper.GetArgentinaTime().Date.AddHours(10);
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado, "ana@example.com",
                "Bienvenida Ana", baseFecha, "Licencia:1;Usuario:1"));
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Error, "bruno@example.com",
                "Bienvenida Bruno", baseFecha.AddHours(1), "Licencia:2"));
            await _service.RegistrarAsync(CrearMail(
                "Otro", EstadoEmailEnviado.Enviado, "carla@example.com",
                "Bienvenida Carla", baseFecha.AddHours(2)));
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado, "diego@example.com",
                "Otro asunto", baseFecha.AddDays(1), "Licencia:9"));

            var combinado = await _service.ListarAsync(new EmailEnviadoFiltro
            {
                Tipo = TipoEmail.ActivacionCuenta,
                Estado = EstadoEmailEnviado.Enviado,
                Texto = "Licencia:1",
                Desde = baseFecha.Date,
                Hasta = baseFecha.Date
            });
            var unico = Assert.Single(combinado);
            Assert.Equal("ana@example.com", unico.Destinatarios);
            Assert.Equal("Bienvenida Ana", unico.Asunto);
            Assert.Equal("Licencia:1;Usuario:1", unico.Referencia);

            var porDestinatario = await _service.ListarAsync(new EmailEnviadoFiltro { Texto = "ana@" });
            Assert.Single(porDestinatario);
            Assert.Equal("ana@example.com", porDestinatario[0].Destinatarios);

            var porAsunto = await _service.ListarAsync(new EmailEnviadoFiltro { Texto = "Bienvenida Carla" });
            Assert.Single(porAsunto);
            Assert.Equal("carla@example.com", porAsunto[0].Destinatarios);

            var porReferencia = await _service.ListarAsync(new EmailEnviadoFiltro { Texto = "Licencia:2" });
            Assert.Single(porReferencia);
            Assert.Equal("bruno@example.com", porReferencia[0].Destinatarios);

            var rango = await _service.ListarAsync(new EmailEnviadoFiltro
            {
                Desde = baseFecha.Date,
                Hasta = baseFecha.Date
            });
            Assert.Equal(3, rango.Count);

            var blancos = await _service.ListarAsync(new EmailEnviadoFiltro
            {
                Tipo = "   ",
                Estado = "   ",
                Texto = "   "
            });
            Assert.Equal(4, blancos.Count);

            var sinFiltro = await _service.ListarAsync(null!);
            Assert.Equal(4, sinFiltro.Count);
            Assert.Equal("diego@example.com", sinFiltro[0].Destinatarios);
        }

        [Fact]
        public async Task ListarAsync_TopeCeroNegativoYMayorA5000_SeClampea()
        {
            var baseFecha = TimeHelper.GetArgentinaTime().Date.AddHours(8);
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado, "uno@example.com",
                "Asunto uno", baseFecha));
            await _service.RegistrarAsync(CrearMail(
                TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado, "dos@example.com",
                "Asunto dos", baseFecha.AddMinutes(5)));

            var topeCero = await _service.ListarAsync(new EmailEnviadoFiltro { Tope = 0 });
            Assert.Single(topeCero);
            Assert.Equal("dos@example.com", topeCero[0].Destinatarios);

            var topeNegativo = await _service.ListarAsync(new EmailEnviadoFiltro { Tope = -10 });
            Assert.Single(topeNegativo);
            Assert.Equal("dos@example.com", topeNegativo[0].Destinatarios);

            var topeUno = await _service.ListarAsync(new EmailEnviadoFiltro { Tope = 1 });
            Assert.Single(topeUno);

            var topeHuge = await _service.ListarAsync(new EmailEnviadoFiltro { Tope = 99999 });
            Assert.Equal(2, topeHuge.Count);
        }

        [Fact]
        public async Task ObtenerAsync_IdInexistente_DevuelveNull()
        {
            var mail = await _service.ObtenerAsync(999999);

            Assert.Null(mail);
        }

        [Fact]
        public async Task RegistrarAsync_SaveFalla_NoPropagaYDesacoplaLaEntidad()
        {
            var email = CrearMail(
                TipoEmail.ActivacionCuenta, EstadoEmailEnviado.Enviado, "fallo@example.com",
                "Asunto fallo", TimeHelper.GetArgentinaTime());

            var repository = new Mock<IGenericRepository<EmailEnviado>>();
            repository
                .Setup(r => r.AddAsync(email))
                .Callback<EmailEnviado>(e => DbContext.EmailsEnviados.Add(e))
                .ReturnsAsync(email);

            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Repository<EmailEnviado>()).Returns(repository.Object);
            unitOfWork.SetupGet(u => u.Context).Returns(DbContext);
            unitOfWork.Setup(u => u.SaveAsync()).ThrowsAsync(new InvalidOperationException("save caído"));

            var service = new EmailAuditoriaService(
                unitOfWork.Object,
                NullLogger<EmailAuditoriaService>.Instance,
                Mock.Of<IUserContext>(),
                TenantAccessor);

            await service.RegistrarAsync(email);

            Assert.Equal(EntityState.Detached, DbContext.Entry(email).State);
            Assert.Equal(0, await DbContext.EmailsEnviados.CountAsync());
        }
    }
}
