using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class MailsEnviadosControllerTests
    {
        private readonly Mock<IEmailAuditoriaService> _service = new();
        private readonly Mock<ILogger<MailsEnviadosController>> _logger = new();
        private readonly MailsEnviadosController _controller;
        private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

        public MailsEnviadosControllerTests()
        {
            _controller = new MailsEnviadosController(_service.Object, _logger.Object);
            ConfigurarUsuario(Roles.SuperAdmin);
        }

        private void ConfigurarUsuario(Roles? rol)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Super")
            };

            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
            };

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext
            };
        }

        private void VerificarLogError()
        {
            _logger.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => true),
                    It.IsAny<Exception>(),
                    It.Is<Func<It.IsAnyType, Exception?, string>>((v, t) => true)),
                Times.AtLeastOnce);
        }

        // ============================================================
        // Index
        // ============================================================

        [Fact]
        public async Task Index_SuperAdminConFiltrosExplicitos_LlamaAlServicioYDevuelveViewConDatos()
        {
            var filtro = new EmailEnviadoFiltro
            {
                Desde = new DateTime(2026, 12, 1),
                Hasta = new DateTime(2026, 12, 10),
                Tipo = TipoEmail.ActivacionCuenta,
                Estado = EstadoEmailEnviado.Error,
                Texto = "juan",
                Tope = 50
            };
            var mails = new List<EmailEnviadoResumen>
            {
                new()
                {
                    Id = 1,
                    Fecha = new DateTime(2026, 12, 2),
                    Tipo = TipoEmail.ActivacionCuenta,
                    Destinatarios = "a@example.com",
                    Asunto = "Asunto A",
                    Estado = EstadoEmailEnviado.Enviado
                },
                new()
                {
                    Id = 2,
                    Fecha = new DateTime(2026, 12, 3),
                    Tipo = TipoEmail.ActivacionCuenta,
                    Destinatarios = "b@example.com",
                    Asunto = "Asunto B",
                    Estado = EstadoEmailEnviado.Error,
                    Error = "boom"
                },
                new()
                {
                    Id = 3,
                    Fecha = new DateTime(2026, 12, 4),
                    Tipo = TipoEmail.ActivacionCuenta,
                    Destinatarios = "c@example.com",
                    Asunto = "Asunto C",
                    Estado = EstadoEmailEnviado.Omitido
                }
            };
            EmailEnviadoFiltro? filtroRecibido = null;
            _service
                .Setup(s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviadoFiltro, CancellationToken>((f, _) => filtroRecibido = f)
                .ReturnsAsync(mails);

            var result = await _controller.Index(filtro);

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<MailsEnviadosVM>(view.Model);
            Assert.Same(filtro, filtroRecibido);
            Assert.Equal(filtro.Desde, filtroRecibido!.Desde);
            Assert.Equal(filtro.Hasta, filtroRecibido.Hasta);
            Assert.Equal(filtro.Tipo, filtroRecibido.Tipo);
            Assert.Equal(filtro.Estado, filtroRecibido.Estado);
            Assert.Equal(filtro.Texto, filtroRecibido.Texto);
            Assert.Equal(50, filtroRecibido.Tope);
            Assert.Same(filtro, vm.Filtro);
            Assert.Equal(3, vm.Mails.Count);
            Assert.Equal(3, vm.Total);
            Assert.Equal(1, vm.Enviados);
            Assert.Equal(1, vm.ConError);
            Assert.Equal(1, vm.Omitidos);
            Assert.Equal(TipoEmail.Todos, vm.Tipos);
            Assert.Equal(new[]
            {
                EstadoEmailEnviado.Enviado,
                EstadoEmailEnviado.Error,
                EstadoEmailEnviado.Omitido
            }, vm.Estados);
            Assert.Null(vm.Error);
            _service.Verify(s => s.ListarAsync(filtro, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Index_SinFechas_AplicaRangoPorDefectoDeUltimos30DiasYTopePorDefecto()
        {
            EmailEnviadoFiltro? filtroRecibido = null;
            _service
                .Setup(s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviadoFiltro, CancellationToken>((f, _) => filtroRecibido = f)
                .ReturnsAsync(Array.Empty<EmailEnviadoResumen>());

            var hoy = TimeHelper.GetArgentinaTime().Date;
            var result = await _controller.Index(new EmailEnviadoFiltro { Tope = 0 });

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<MailsEnviadosVM>(view.Model);
            Assert.NotNull(filtroRecibido);
            Assert.Equal(hoy.AddDays(-29), filtroRecibido!.Desde);
            Assert.Equal(hoy, filtroRecibido.Hasta);
            Assert.Equal(2000, filtroRecibido.Tope);
            Assert.Empty(vm.Mails);
            Assert.Equal(0, vm.Total);
        }

        [Fact]
        public async Task Index_TopeMayorAlMaximo_SeLimitaA5000ParaQueElAvisoDeTruncamientoFuncione()
        {
            EmailEnviadoFiltro? filtroRecibido = null;
            _service
                .Setup(s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviadoFiltro, CancellationToken>((f, _) => filtroRecibido = f)
                .ReturnsAsync(Array.Empty<EmailEnviadoResumen>());

            var result = await _controller.Index(new EmailEnviadoFiltro { Tope = 99999 });

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<MailsEnviadosVM>(view.Model);
            Assert.NotNull(filtroRecibido);
            Assert.Equal(5000, filtroRecibido!.Tope);
            Assert.Equal(5000, vm.Filtro.Tope);
        }

        [Fact]
        public async Task Index_FiltroNull_UsaRangoPorDefectoYTopePorDefecto()
        {
            EmailEnviadoFiltro? filtroRecibido = null;
            _service
                .Setup(s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviadoFiltro, CancellationToken>((f, _) => filtroRecibido = f)
                .ReturnsAsync(Array.Empty<EmailEnviadoResumen>());

            var hoy = TimeHelper.GetArgentinaTime().Date;
            var result = await _controller.Index(null!);

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<MailsEnviadosVM>(view.Model);
            Assert.NotNull(filtroRecibido);
            Assert.Equal(hoy.AddDays(-29), filtroRecibido!.Desde);
            Assert.Equal(hoy, filtroRecibido.Hasta);
            Assert.Equal(2000, filtroRecibido.Tope);
            Assert.Equal(2000, vm.Filtro.Tope);
        }

        [Fact]
        public async Task Index_SoloDesdeOSoloHasta_RespetaElFiltroParcialSinCompletarElOtroExtremo()
        {
            EmailEnviadoFiltro? filtroRecibido = null;
            _service
                .Setup(s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviadoFiltro, CancellationToken>((f, _) => filtroRecibido = f)
                .ReturnsAsync(Array.Empty<EmailEnviadoResumen>());

            await _controller.Index(new EmailEnviadoFiltro { Desde = new DateTime(2026, 12, 1) });
            Assert.NotNull(filtroRecibido);
            Assert.Equal(new DateTime(2026, 12, 1), filtroRecibido!.Desde);
            Assert.Null(filtroRecibido.Hasta);

            filtroRecibido = null;
            await _controller.Index(new EmailEnviadoFiltro { Hasta = new DateTime(2026, 12, 10) });
            Assert.NotNull(filtroRecibido);
            Assert.Null(filtroRecibido!.Desde);
            Assert.Equal(new DateTime(2026, 12, 10), filtroRecibido.Hasta);
        }

        [Theory]
        [InlineData(4999)]
        [InlineData(5000)]
        public async Task Index_TopeEnElLimite_SeConserva(int tope)
        {
            EmailEnviadoFiltro? filtroRecibido = null;
            _service
                .Setup(s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()))
                .Callback<EmailEnviadoFiltro, CancellationToken>((f, _) => filtroRecibido = f)
                .ReturnsAsync(Array.Empty<EmailEnviadoResumen>());

            await _controller.Index(new EmailEnviadoFiltro { Tope = tope });

            Assert.Equal(tope, filtroRecibido!.Tope);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(null)]
        public async Task Index_NoSuperAdmin_Devuelve403YSinConsultarServicio(Roles? rol)
        {
            ConfigurarUsuario(rol);

            var result = await _controller.Index(new EmailEnviadoFiltro());

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, status.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(status.Value);
            Assert.False(response.Success);
            _service.Verify(
                s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task Index_ErrorDelServicio_DevuelveVistaConErrorFuncionalYNoPropagaExcepcion()
        {
            _service
                .Setup(s => s.ListarAsync(It.IsAny<EmailEnviadoFiltro>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle técnico secreto"));

            var result = await _controller.Index(new EmailEnviadoFiltro());

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<MailsEnviadosVM>(view.Model);
            Assert.Equal("No se pudieron cargar los mails enviados.", vm.Error);
            Assert.DoesNotContain("secreto", vm.Error);
            Assert.Empty(vm.Mails);
            Assert.NotEmpty(vm.Tipos);
            Assert.NotEmpty(vm.Estados);
            VerificarLogError();
        }

        // ============================================================
        // GetMailEnviado
        // ============================================================

        [Fact]
        public async Task GetMailEnviado_SuperAdminConMailExistente_DevuelveOkConObject()
        {
            var mail = new EmailEnviado
            {
                Id = 7,
                Fecha = new DateTime(2026, 12, 20, 10, 0, 0),
                Tipo = TipoEmail.ActivacionCuenta,
                Destinatarios = "juan@example.com",
                Asunto = "Activá tu cuenta",
                CuerpoHtml = "<p>Hola</p>",
                Estado = EstadoEmailEnviado.Enviado,
                Emisor = "AgroForm",
                Referencia = "Licencia:1"
            };
            _service
                .Setup(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(mail);

            var result = await _controller.GetMailEnviado(7);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EmailEnviado>>(ok.Value);
            Assert.True(response.Success);
            Assert.Same(mail, response.Object);
            Assert.False(string.IsNullOrWhiteSpace(response.Message));
            _service.Verify(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()), Times.Once);

            var json = JsonSerializer.Serialize(ok.Value, JsonWeb);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("\"object\":{", json);
        }

        [Fact]
        public async Task GetMailEnviado_Inexistente_DevuelveNotFound()
        {
            _service
                .Setup(s => s.ObtenerAsync(99, It.IsAny<CancellationToken>()))
                .ReturnsAsync((EmailEnviado?)null);

            var result = await _controller.GetMailEnviado(99);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
            var response = Assert.IsType<GenericResponse<EmailEnviado>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el mail.", response.Message);
            Assert.Null(response.Object);
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(null)]
        public async Task GetMailEnviado_NoSuperAdmin_Devuelve403YSinConsultarServicio(Roles? rol)
        {
            ConfigurarUsuario(rol);

            var result = await _controller.GetMailEnviado(7);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, status.StatusCode);
            var response = Assert.IsType<GenericResponse<EmailEnviado>>(status.Value);
            Assert.False(response.Success);
            Assert.Null(response.Object);
            _service.Verify(
                s => s.ObtenerAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GetMailEnviado_ExcepcionDelServicio_Devuelve500ConMensajeFuncional()
        {
            _service
                .Setup(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle técnico secreto"));

            var result = await _controller.GetMailEnviado(7);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, status.StatusCode);
            var response = Assert.IsType<GenericResponse<EmailEnviado>>(status.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo obtener el mail enviado.", response.Message);
            Assert.DoesNotContain("secreto", response.Message);
            Assert.Null(response.Object);
            VerificarLogError();
        }

        // ============================================================
        // Seguridad / atributos
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeYRoute()
        {
            var tipo = typeof(MailsEnviadosController);

            var authorize = tipo.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(authorize);
            Assert.Equal("AgroFormAuth", authorize!.AuthenticationSchemes);

            var route = tipo.GetCustomAttribute<RouteAttribute>();
            Assert.NotNull(route);
            Assert.Equal("[controller]/[action]", route!.Template);

            var index = tipo.GetMethod(nameof(MailsEnviadosController.Index))!;
            Assert.NotNull(index.GetCustomAttribute<HttpGetAttribute>());

            var getMail = tipo.GetMethod(nameof(MailsEnviadosController.GetMailEnviado))!;
            var httpGet = getMail.GetCustomAttribute<HttpGetAttribute>();
            Assert.NotNull(httpGet);
            Assert.Equal("{id:long}", httpGet!.Template);
        }
    }
}
