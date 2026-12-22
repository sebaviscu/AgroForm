using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Claims;
using Xunit;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Endurecimiento de los endpoints satelitales usados por Activepieces:
    /// API key, existencia del lote antes del rate limit y aislamiento.
    /// </summary>
    public class SateliteControllerSecurityTests
    {
        private readonly Mock<ISateliteService> _sateliteService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<IApiKeyService> _apiKeyService = new();
        private readonly TenantScopeAccessor _accessor = new();
        private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
        private readonly SateliteController _controller;

        public SateliteControllerSecurityTests()
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Automation:ApiKey"] = "clave-de-test"
                })
                .Build();

            _apiKeyService
                .Setup(s => s.ValidarAsync(It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<ApiKeyValidadaDto>.Failure(
                    "API key inválida.", "API_KEY_INVALID"));

            // El endpoint con cookie exige rol administrativo. [Authorize] ya
            // rechaza anónimos en el pipeline; los tests invocan la acción
            // directamente, por eso simulan un Administrador autenticado.
            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "tester"),
                new Claim(ClaimTypes.Role, ((int)AgroForm.Model.EnumClass.Roles.Administrador).ToString()),
                new Claim("Licencia", "1")
            }, "AgroFormAuth"));

            _controller = new SateliteController(
                _sateliteService.Object,
                _loteService.Object,
                _campoService.Object,
                _accessor,
                config,
                _cache,
                Mock.Of<ILogger<SateliteController>>(),
                _apiKeyService.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = httpContext
                }
            };
        }

        private void ConApiKey(string? valor)
        {
            if (valor != null)
                _controller.Request.Headers["x-api-key"] = valor;
        }

        private void ConApiKeyValida(string valor = "clave-de-test", int idLicencia = 1)
        {
            ConApiKey(valor);
            _apiKeyService
                .Setup(s => s.ValidarAsync(valor))
                .ReturnsAsync(OperationResult<ApiKeyValidadaDto>.SuccessResult(new ApiKeyValidadaDto
                {
                    Id = 1,
                    IdLicencia = idLicencia,
                    Prefijo = "0123456789ABCDEF",
                    Nombre = "scheduler"
                }));
        }

        [Fact]
        public async Task ActualizarApi_SinApiKey_DevuelveUnauthorized()
        {
            var result = await _controller.ActualizarIndicesLoteApi(5);

            Assert.IsType<UnauthorizedObjectResult>(result);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarApi_ApiKeyIncorrecta_DevuelveUnauthorized()
        {
            ConApiKey("clave-equivocada");

            var result = await _controller.ActualizarIndicesLoteApi(5);

            Assert.IsType<UnauthorizedObjectResult>(result);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarApi_ModelStateInvalido_DevuelveBadRequest()
        {
            ConApiKeyValida();
            _controller.ModelState.AddModelError("FechaDesde", "Formato inválido");

            var result = await _controller.ActualizarIndicesLoteApi(5);

            Assert.IsType<BadRequestObjectResult>(result);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarApi_FechasInvertidas_DevuelveBadRequest()
        {
            ConApiKeyValida();
            var request = new IndicesSatelitalesRequest
            {
                FechaDesde = new DateTime(2026, 2, 1),
                FechaHasta = new DateTime(2026, 1, 1)
            };

            var result = await _controller.ActualizarIndicesLoteApi(5, request);

            Assert.IsType<BadRequestObjectResult>(result);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task ActualizarApi_ErrorEnPrecheckLote_Devuelve500SinExponerDetalle()
        {
            ConApiKeyValida();
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle interno SQL"));

            var result = await _controller.ActualizarIndicesLoteApi(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var json = System.Text.Json.JsonSerializer.Serialize(error.Value);
            Assert.DoesNotContain("detalle interno SQL", json);
        }

        [Fact]
        public async Task ActualizarConCookie_ErrorCopernicus_DevuelveBadGateway()
        {
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, null, null))
                .ReturnsAsync(OperationResult<int>.Failure(
                    "Copernicus no devolvió estadísticas completas para el lote.", "COPERNICUS_API_ERROR"));

            var result = await _controller.ActualizarIndicesLote(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status502BadGateway, error.StatusCode);
        }

        [Fact]
        public void ActualizarApi_BodyRequest_PermiteBodyVacio()
        {
            var method = typeof(SateliteController).GetMethod(nameof(SateliteController.ActualizarIndicesLoteApi));
            Assert.NotNull(method);
            var requestParam = method!.GetParameters().Single(p => p.Name == "request");
            var fromBody = requestParam.GetCustomAttribute<FromBodyAttribute>();

            Assert.NotNull(fromBody);
            Assert.Equal(EmptyBodyBehavior.Allow, fromBody!.EmptyBodyBehavior);
        }

        [Fact]
        public async Task ActualizarApi_LoteInexistente_DevuelveNotFoundAntesDelRateLimit()
        {
            ConApiKeyValida();
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.Failure("No se encontró el registro", "NOT_FOUND"));

            var result = await _controller.ActualizarIndicesLoteApi(5);

            Assert.IsType<NotFoundObjectResult>(result);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarApi_LoteValido_ActualizaYRespetaRateLimit()
        {
            ConApiKeyValida();
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, null, null))
                .ReturnsAsync(OperationResult<int>.SuccessResult(3));

            var primera = await _controller.ActualizarIndicesLoteApi(5);
            var segunda = await _controller.ActualizarIndicesLoteApi(5);

            Assert.IsType<OkObjectResult>(primera);
            var limitada = Assert.IsType<ObjectResult>(segunda);
            Assert.Equal(StatusCodes.Status429TooManyRequests, limitada.StatusCode);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(5, null, null),
                Times.Once);
        }

        [Fact]
        public async Task ActualizarApi_ErrorDeCopernicus_DevuelveBadGatewaySinExponerDetalle()
        {
            ConApiKeyValida();
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, null, null))
                .ReturnsAsync(OperationResult<int>.Failure(
                    "No se pudo autenticar contra Copernicus.", "COPERNICUS_AUTH_FAILED"));

            var result = await _controller.ActualizarIndicesLoteApi(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status502BadGateway, error.StatusCode);
            var json = System.Text.Json.JsonSerializer.Serialize(error.Value);
            Assert.Contains("success", json);
            Assert.Contains("false", json);
        }

        [Fact]
        public async Task ActualizarApi_LoteSinGeometria_DevuelveConflict()
        {
            ConApiKeyValida();
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, null, null))
                .ReturnsAsync(OperationResult<int>.Failure(
                    "El lote no tiene geometría simplificada cargada.", "GEOMETRY_MISSING"));

            var result = await _controller.ActualizarIndicesLoteApi(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status409Conflict, error.StatusCode);
        }

        [Fact]
        public async Task ActualizarConCookie_NoExponeMensajeDeExcepcion()
        {
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, null, null))
                .ThrowsAsync(new InvalidOperationException("detalle interno de SQL Server"));

            var result = await _controller.ActualizarIndicesLote(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var json = System.Text.Json.JsonSerializer.Serialize(error.Value);
            Assert.DoesNotContain("detalle interno de SQL Server", json);
        }

        [Fact]
        public async Task ActualizarApi_ClaveDeLicencia1SobreLoteDeLicencia2_DevuelveNotFoundYNoActualiza()
        {
            ConApiKeyValida(idLicencia: 1);
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 2 }));

            var result = await _controller.ActualizarIndicesLoteApi(5);

            Assert.IsType<NotFoundObjectResult>(result);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarApi_AutomationApiKeyLegacy_NoSeAceptaParaSatelite()
        {
            ConApiKey("clave-de-test");

            var result = await _controller.ActualizarIndicesLoteApi(5);

            Assert.IsType<UnauthorizedObjectResult>(result);
            _apiKeyService.Verify(s => s.ValidarAsync("clave-de-test"), Times.Once);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetLotesPendientes_ConApiKeyEIdLicenciaDistinto_DevuelveBadRequest()
        {
            _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            ConApiKeyValida(idLicencia: 1);

            var result = await _controller.GetLotesPendientes(5, idLicencia: 2);

            Assert.IsType<BadRequestObjectResult>(result);
            _sateliteService.Verify(
                s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()),
                Times.Never);
        }

        [Fact]
        public async Task GetLotesPendientes_ConApiKeySinIdLicencia_UsaLicenciaDeLaClave()
        {
            _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            ConApiKeyValida(idLicencia: 2);
            var pendientes = new List<LotePendienteActualizacionDto>
            {
                new() { IdLote = 7, IdCampo = 3, NombreLote = "Lote", NombreCampo = "Campo", DiasSinActualizar = 9 }
            };
            _sateliteService
                .Setup(s => s.GetLotesPendientesAsync(5, 2))
                .ReturnsAsync(pendientes);

            var result = await _controller.GetLotesPendientes(5);

            Assert.IsType<OkObjectResult>(result);
            _sateliteService.Verify(s => s.GetLotesPendientesAsync(5, 2), Times.Once);
        }

        [Fact]
        public async Task GetLotesPendientes_SinApiKeyValida_DevuelveUnauthorized()
        {
            _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

            var result = await _controller.GetLotesPendientes(5, idLicencia: 1);

            Assert.IsType<UnauthorizedObjectResult>(result);
            _sateliteService.Verify(
                s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()),
                Times.Never);
        }

        [Fact]
        public void Health_TieneRateLimitEspecificoYNoUsaElDeSatelite()
        {
            var method = typeof(SateliteController).GetMethod(nameof(SateliteController.Health));
            Assert.NotNull(method);
            var attr = method!.GetCustomAttribute<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>();
            Assert.NotNull(attr);
            Assert.Equal(AgroForm.Web.Utilities.RateLimitPolicies.SateliteHealth, attr!.PolicyName);
        }

        [Fact]
        public async Task Health_DevuelveEstadoYConectividadCopernicus()
        {
            _sateliteService.Setup(s => s.HealthCheckAsync()).ReturnsAsync(true);

            var result = await _controller.Health();

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"status\":\"healthy\"", json);
            Assert.Contains("\"copernicusConnected\":true", json);
        }

        [Fact]
        public async Task ActualizarApi_SinServicioDeApiKeys_Devuelve503FailClosed()
        {
            var controller = new SateliteController(
                _sateliteService.Object,
                _loteService.Object,
                _campoService.Object,
                _accessor,
                new ConfigurationBuilder().Build(),
                _cache,
                Mock.Of<ILogger<SateliteController>>())
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            controller.Request.Headers["x-api-key"] = "clave-de-test";

            var result = await controller.ActualizarIndicesLoteApi(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, error.StatusCode);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task ActualizarApi_ErrorDeBaseAlValidarKey_Devuelve503No401()
        {
            ConApiKey("clave-de-test");
            _apiKeyService
                .Setup(s => s.ValidarAsync("clave-de-test"))
                .ReturnsAsync(OperationResult<ApiKeyValidadaDto>.Failure(
                    "No se pudo validar la API key.", "DATABASE_ERROR"));

            var result = await _controller.ActualizarIndicesLoteApi(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, error.StatusCode);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetLotesPendientes_ErrorDeBaseAlValidarKey_Devuelve503No401()
        {
            _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            ConApiKey("clave-de-test");
            _apiKeyService
                .Setup(s => s.ValidarAsync("clave-de-test"))
                .ReturnsAsync(OperationResult<ApiKeyValidadaDto>.Failure(
                    "No se pudo validar la API key.", "DATABASE_ERROR"));

            var result = await _controller.GetLotesPendientes(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, error.StatusCode);
            _sateliteService.Verify(
                s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()),
                Times.Never);
        }

        [Fact]
        public async Task GetLotesPendientes_ConCookie_UsaLicenciaDelContexto()
        {
            var pendientes = new List<LotePendienteActualizacionDto> { new() { IdLote = 3 } };
            _sateliteService.Setup(s => s.GetLotesPendientesAsync(5, null)).ReturnsAsync(pendientes);

            var result = await _controller.GetLotesPendientes(5);

            Assert.IsType<OkObjectResult>(result);
            _sateliteService.Verify(s => s.GetLotesPendientesAsync(5, null), Times.Once);
        }
    }
}
