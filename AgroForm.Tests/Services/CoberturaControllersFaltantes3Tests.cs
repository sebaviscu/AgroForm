using System.Security.Claims;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura de líneas/ramas faltantes de DocumentoExtraidoController,
    /// AutomationController, GastoController, CapturaController,
    /// AsistenteIAController y ConfiguracionController.
    /// </summary>
    public class CoberturaControllersFaltantes3DocumentoExtraidoTests
    {
        private sealed class StubFormFile : IFormFile
        {
            public string ContentType { get; set; } = "text/plain";
            public string ContentDisposition { get; set; } = string.Empty;
            public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
            public long Length { get; set; }
            public string Name { get; set; } = "archivo";
            public string FileName { get; set; } = "documento.txt";
            public Stream Stream { get; set; } = Stream.Null;
            public void CopyTo(Stream target) => Stream.CopyTo(target);
            public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
                => Stream.CopyToAsync(target, cancellationToken);
            public Stream OpenReadStream() => Stream;
        }

        private sealed class DocumentoExtraidoProbeController : DocumentoExtraidoController
        {
            public DocumentoExtraidoProbeController(
                ILogger<DocumentoExtraidoController> logger,
                IDocumentoExtraidoService service)
                : base(logger, service)
            {
            }

            public IActionResult ExponerHandleException(Exception? ex, string errorMessage, string endpoint = "")
                => HandleException(ex, errorMessage, endpoint);
        }

        private readonly Mock<IDocumentoExtraidoService> _service = new();

        public CoberturaControllersFaltantes3DocumentoExtraidoTests()
        {
            _service.SetupGet(s => s.Habilitado).Returns(true);
            _service.SetupGet(s => s.MaxBytes).Returns(1024 * 1024);
            _service.SetupGet(s => s.AcceptArchivo).Returns(".pdf,.txt");
        }

        private DocumentoExtraidoController CrearControlador(
            Roles? rol = Roles.Administrador,
            bool autenticado = true)
        {
            var controller = new DocumentoExtraidoController(
                Mock.Of<ILogger<DocumentoExtraidoController>>(),
                _service.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", "1"));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(DocumentoExtraidoController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static StubFormFile CrearArchivo() => new()
        {
            FileName = "documento.txt",
            ContentType = "text/plain",
            Length = 3,
            Stream = new MemoryStream(new byte[] { 1, 2, 3 })
        };

        [Fact]
        public async Task Listar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearControlador().Listar());
        }

        [Fact]
        public async Task Subir_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.SubirYProcesarAsync(
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<byte[]>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearControlador(Roles.Operador).Subir(CrearArchivo(), "auto"));
        }

        [Fact]
        public async Task Reintentar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ReintentarAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearControlador().Reintentar(7));
        }

        [Fact]
        public async Task Cancelar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.CancelarAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearControlador().Cancelar(7));
        }

        [Fact]
        public void HandleException_AccessViolation_Devuelve403SinDetalle()
        {
            var probe = new DocumentoExtraidoProbeController(
                Mock.Of<ILogger<DocumentoExtraidoController>>(),
                _service.Object);

            var result = probe.ExponerHandleException(
                new AccessViolationException("detalle interno"),
                "No se pudo cancelar el documento.",
                "Cancelar");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo cancelar el documento.", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message ?? string.Empty);
        }

        [Fact]
        public void HandleException_UnauthorizedAccess_RedirigeAlLogin()
        {
            var probe = new DocumentoExtraidoProbeController(
                Mock.Of<ILogger<DocumentoExtraidoController>>(),
                _service.Object);

            var result = probe.ExponerHandleException(
                new UnauthorizedAccessException("sin sesión"),
                "No autorizado");

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
        }
    }

    public class CoberturaControllersFaltantes3AutomationTests
    {
        private const string ApiKey = "clave-de-test-automation";

        private sealed class LoggerEspia<T> : ILogger<T>
        {
            public List<(LogLevel Nivel, string Mensaje)> Entradas { get; } = new();
            public Exception? ExcepcionAlInformar { get; set; }

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Information && ExcepcionAlInformar != null)
                    throw ExcepcionAlInformar;

                Entradas.Add((logLevel, formatter(state, exception)));
            }
        }

        private readonly Mock<IDolarApiService> _dolarService = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<ILluviaAutomaticaService> _lluviaService = new();

        private static IConfiguration CrearConfiguracion()
            => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Automation:ApiKey"] = ApiKey
                })
                .Build();

        private AutomationController CrearController(ILogger<AutomationController>? logger = null)
            => new(
                logger ?? Mock.Of<ILogger<AutomationController>>(),
                CrearConfiguracion(),
                _dolarService.Object,
                _monedaService.Object,
                _lluviaService.Object);

        private static string Serializar(object? value)
            => JsonSerializer.Serialize(value);

        [Fact]
        public async Task ActualizarDolar_CuandoDolarApiFalla_RegistraErrorYDevuelve500SinActualizarMonedas()
        {
            var logger = new LoggerEspia<AutomationController>();
            var controller = CrearController(logger);
            _dolarService.Setup(s => s.ObtenerCotizacionesAsync())
                .ReturnsAsync(OperationResult<List<DolarInfo>>.Failure("proveedor caído", "DATABASE_ERROR"));
            _monedaService.Setup(s => s.ActualizarMonedasCotizacionAsync(It.IsAny<List<DolarInfo>>()))
                .ReturnsAsync(true);
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1 });

            var result = await controller.ActualizarDolar(ApiKey);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var body = Serializar(objectResult.Value);
            Assert.Contains("\"ok\":false", body);
            _monedaService.Verify(s => s.ObtenerTipoCambioActualAsync(), Times.Never);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == LogLevel.Error
                && e.Mensaje.Contains("proveedor caído", StringComparison.Ordinal));
            _monedaService.Verify(
                s => s.ActualizarMonedasCotizacionAsync(It.IsAny<List<DolarInfo>>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarDolar_CuandoActualizarMonedasDevuelveFalse_Devuelve500YNoConsultaTipoCambio()
        {
            var logger = new LoggerEspia<AutomationController>();
            var controller = CrearController(logger);
            var cotizaciones = new List<DolarInfo> { new() { Nombre = "Oficial", Venta = 1500m } };
            _dolarService.Setup(s => s.ObtenerCotizacionesAsync())
                .ReturnsAsync(OperationResult<List<DolarInfo>>.SuccessResult(cotizaciones));
            _monedaService.Setup(s => s.ActualizarMonedasCotizacionAsync(cotizaciones))
                .ReturnsAsync(false);

            var result = await controller.ActualizarDolar(ApiKey);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var body = Serializar(objectResult.Value);
            Assert.Contains("\"ok\":false", body);
            _monedaService.Verify(s => s.ObtenerTipoCambioActualAsync(), Times.Never);
            Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Error);
        }

        [Fact]
        public async Task ActualizarDolar_CuandoAccessViolation_SePropaga()
        {
            _dolarService.Setup(s => s.ObtenerCotizacionesAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            var controller = CrearController();

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.ActualizarDolar(ApiKey));
        }

        [Fact]
        public async Task ActualizarDolar_CuandoExcepcionInesperada_Devuelve500SinDetalle()
        {
            var logger = new LoggerEspia<AutomationController>();
            var controller = CrearController(logger);
            _dolarService.Setup(s => s.ObtenerCotizacionesAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await controller.ActualizarDolar(ApiKey);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var body = Serializar(objectResult.Value);
            Assert.Contains("\"ok\":false", body);
            Assert.Contains("Error interno al procesar la solicitud.", body);
            Assert.DoesNotContain("detalle interno", body);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == LogLevel.Error
                && e.Mensaje.Contains("Error actualizando cotizaciones", StringComparison.Ordinal));
        }

        [Fact]
        public async Task GenerarResumenSemanal_CuandoLoggerLanzaAccessViolation_SePropaga()
        {
            var logger = new LoggerEspia<AutomationController>
            {
                ExcepcionAlInformar = new AccessViolationException("sin permiso")
            };
            var controller = CrearController(logger);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.GenerarResumenSemanal(ApiKey));
        }

        [Fact]
        public async Task GenerarResumenSemanal_CuandoLoggerLanzaExcepcionInesperada_Devuelve500SinDetalle()
        {
            var logger = new LoggerEspia<AutomationController>
            {
                ExcepcionAlInformar = new InvalidOperationException("detalle interno")
            };
            var controller = CrearController(logger);

            var result = await controller.GenerarResumenSemanal(ApiKey);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var body = Serializar(objectResult.Value);
            Assert.Contains("\"ok\":false", body);
            Assert.Contains("Error interno al procesar la solicitud.", body);
            Assert.DoesNotContain("detalle interno", body);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == LogLevel.Error
                && e.Mensaje.Contains("Error generando resumen semanal", StringComparison.Ordinal));
        }
    }

    public class CoberturaControllersFaltantes3GastoTests
    {
        private readonly Mock<IGastoService> _service = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<IOperacionIdempotenteService> _idempotenciaService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();

        private GastoController CrearController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var controller = new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                _service.Object,
                _monedaService.Object,
                _actividadService.Object,
                _idempotenciaService.Object,
                _campaniaService.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", "1"));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(GastoController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        [Fact]
        public async Task Index_ConAdministrador_DevuelveVista()
        {
            var result = await CrearController().Index();

            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task Index_ConOperador_LanzaAccessViolation()
        {
            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController(Roles.Operador).Index());
        }

        [Fact]
        public async Task GetGatosIndex_CuandoActividadFalla_DevuelveBadRequest()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, null, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.Failure("Error de labores", "DATABASE_ERROR"));

            var result = await CrearController().GetGatosIndex();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de labores", response.Message);
            _service.Verify(s => s.GetAllByCamapniaAsync(), Times.Never);
        }

        [Fact]
        public async Task GetGatosIndex_CuandoServiceDeGastosFalla_DevuelveBadRequest()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, null, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>()));
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<Gasto>>.Failure("Error de gastos", "DATABASE_ERROR"));

            var result = await CrearController().GetGatosIndex();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de gastos", response.Message);
        }

        [Fact]
        public async Task GetGatosIndex_CuandoAccessViolation_SePropaga()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, null, null))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().GetGatosIndex());
        }

        [Fact]
        public async Task GetGatosIndex_CuandoExcepcionInesperada_DevuelveBadRequestSinDetalle()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, null, null))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await CrearController().GetGatosIndex();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoDto>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ah ocurrido un error", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message ?? string.Empty);
        }
    }

    public class CoberturaControllersFaltantes3CapturaTests
    {
        private readonly Mock<ICapturaService> _service = new();
        private readonly Mock<IWhatsAppService> _whatsApp = new();

        private CapturaController CrearController(Roles rol = Roles.Administrador)
        {
            var controller = new CapturaController(
                Mock.Of<ILogger<CapturaController>>(),
                _service.Object,
                _whatsApp.Object);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Admin"),
                new(ClaimTypes.Role, ((int)rol).ToString()),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", "1")
            };
            var identity = new ClaimsIdentity(claims, "AgroFormAuth");

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(identity)
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(CapturaController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        [Fact]
        public async Task Listar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ListarAsync(It.IsAny<EstadoCaptura?>(), It.IsAny<TipoMensajeCaptura?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().Listar());
        }

        [Fact]
        public async Task Obtener_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ObtenerDetalleAsync(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().Obtener(1));
        }

        [Fact]
        public async Task Confirmar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.ConfirmarAsync(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().Confirmar(1));
        }

        [Fact]
        public async Task Editar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.EditarAsync(1, It.IsAny<BorradorCapturaDto?>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().Editar(1, new BorradorCapturaDto()));
        }

        [Fact]
        public async Task Cancelar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.CancelarAsync(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().Cancelar(1));
        }

        [Fact]
        public async Task Reintentar_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _whatsApp.Setup(s => s.ReintentarExtraccionAsync(1))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearController().Reintentar(1));
        }
    }

    public class CoberturaControllersFaltantes3AsistenteIATests
    {
        private sealed class AsistenteIAProbeController : AsistenteIAController
        {
            public AsistenteIAProbeController(
                ILogger<AsistenteIAController> logger,
                IAsistenteIAService service)
                : base(logger, service)
            {
            }

            public IActionResult ExponerHandleException(Exception? ex, string errorMessage, string endpoint = "")
                => HandleException(ex, errorMessage, endpoint);
        }

        [Fact]
        public void HandleException_AccessViolation_Devuelve403ConMensajeFuncional()
        {
            var probe = new AsistenteIAProbeController(
                Mock.Of<ILogger<AsistenteIAController>>(),
                Mock.Of<IAsistenteIAService>());

            var result = probe.ExponerHandleException(
                new AccessViolationException("detalle interno"),
                "No se pudo procesar la consulta.",
                "Consultar");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo procesar la consulta.", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message ?? string.Empty);
        }
    }

    public class CoberturaControllersFaltantes3ConfiguracionTests
    {
        private sealed class ConfiguracionProbeController : ConfiguracionController
        {
            public ConfiguracionProbeController(
                ILogger<ConfiguracionController> logger,
                ICultivoService cultivoService,
                IEstadoFenologicoService estadoFenologicoService,
                ICatalogoService catalogoService)
                : base(logger, cultivoService, estadoFenologicoService, catalogoService)
            {
            }

            public IActionResult ExponerHandleException(Exception? ex, string errorMessage, string endpoint = "")
                => HandleException(ex, errorMessage, endpoint);
        }

        [Fact]
        public void HandleException_AccessViolation_Devuelve403ConMensajeFuncional()
        {
            var probe = new ConfiguracionProbeController(
                Mock.Of<ILogger<ConfiguracionController>>(),
                Mock.Of<ICultivoService>(),
                Mock.Of<IEstadoFenologicoService>(),
                Mock.Of<ICatalogoService>());

            var result = probe.ExponerHandleException(
                new AccessViolationException("detalle interno"),
                "Error al obtener catálogos para configuración",
                "GetCatalogosConfig");

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener catálogos para configuración", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message ?? string.Empty);
        }
    }
}
