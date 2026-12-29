using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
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
        private readonly Mock<IUserContext> _userContext = new();
        private readonly Mock<IPlanLicenciaService> _planLicenciaService = new();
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

            _userContext.SetupGet(u => u.IdLicencia).Returns(1);
            _planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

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
                _userContext.Object,
                _planLicenciaService.Object,
                _apiKeyService.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = httpContext
                }
            };
        }

        private static void AssertPlanLimit(IActionResult result)
        {
            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, error.StatusCode);
            var json = System.Text.Json.JsonSerializer.Serialize(error.Value);
            Assert.Contains("\"success\":false", json);
            Assert.Contains("\"code\":\"PLAN_LIMIT\"", json);
            Assert.Contains("Tu plan actual no incluye la funcionalidad satelital", json);
        }

        private static void AssertServicioNoDisponible(IActionResult result)
        {
            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, error.StatusCode);
            var json = System.Text.Json.JsonSerializer.Serialize(error.Value);
            Assert.Contains("\"success\":false", json);
            Assert.Contains("\"code\":\"SERVICE_UNAVAILABLE\"", json);
            Assert.Contains("No se pudo verificar el plan en este momento", json);
            Assert.DoesNotContain("Error DB", json);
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
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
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
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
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
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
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
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 1, null, null))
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
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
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
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 1, null, null))
                .ReturnsAsync(OperationResult<int>.SuccessResult(3));

            var primera = await _controller.ActualizarIndicesLoteApi(5);
            var segunda = await _controller.ActualizarIndicesLoteApi(5);

            var ok = Assert.IsType<OkObjectResult>(primera);
            var jsonOk = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"success\":true", jsonOk);
            Assert.Contains("\"registrosInsertados\":3", jsonOk);
            Assert.Contains("3 registros insertados", jsonOk);
            var limitada = Assert.IsType<ObjectResult>(segunda);
            Assert.Equal(StatusCodes.Status429TooManyRequests, limitada.StatusCode);
            var jsonLimitada = System.Text.Json.JsonSerializer.Serialize(limitada.Value);
            Assert.Contains("\"success\":false", jsonLimitada);
            Assert.Contains("en curso o solicitada recientemente", jsonLimitada);
            _loteService.Verify(s => s.GetByIdAsync(5), Times.Exactly(2));
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(5, 1, null, null),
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
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 1, null, null))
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
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 1, null, null))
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
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 1, null, null))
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
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarConCookie_LoteDeOtraLicencia_DevuelveNotFoundYNoActualiza()
        {
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 2 }));

            var result = await _controller.ActualizarIndicesLote(5);

            Assert.IsType<NotFoundObjectResult>(result);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task ActualizarConCookie_PasaLicenciaDelUsuarioComoEsperada()
        {
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 1, null, null))
                .ReturnsAsync(OperationResult<int>.SuccessResult(0));

            var result = await _controller.ActualizarIndicesLote(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("\"registrosInsertados\":0", json);
            Assert.Contains("0 registros insertados", json);
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(1), Times.Once);
            _loteService.Verify(s => s.GetByIdAsync(5), Times.Once);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(5, 1, null, null),
                Times.Once);
        }

        [Fact]
        public async Task ActualizarApi_PasaLicenciaDeLaApiKeyComoEsperada()
        {
            _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            ConApiKeyValida(idLicencia: 2);
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 2 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 2, null, null))
                .ReturnsAsync(OperationResult<int>.SuccessResult(1));

            var result = await _controller.ActualizarIndicesLoteApi(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"success\":true", json);
            Assert.Contains("\"registrosInsertados\":1", json);
            Assert.Contains("1 registros insertados", json);
            _loteService.Verify(s => s.GetByIdAsync(5), Times.Once);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(5, 2, null, null),
                Times.Once);
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(2), Times.Once);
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

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<List<LotePendienteActualizacionDto>>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Se encontraron 1 lotes pendientes de actualización", response.Message);
            Assert.Same(pendientes, response.Object);
            Assert.Equal(7, Assert.Single(response.Object!).IdLote);
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(2), Times.Once);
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
                Mock.Of<ILogger<SateliteController>>(),
                _userContext.Object,
                _planLicenciaService.Object)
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

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<List<LotePendienteActualizacionDto>>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Se encontraron 1 lotes pendientes de actualización", response.Message);
            Assert.Same(pendientes, response.Object);
            Assert.Equal(3, Assert.Single(response.Object!).IdLote);
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(1), Times.Once);
            _sateliteService.Verify(s => s.GetLotesPendientesAsync(5, null), Times.Once);
        }

        [Fact]
        public async Task GetTile_ConPlanPermitido_DevuelveTileYValidaParametros()
        {
            _sateliteService
                .Setup(s => s.GetTileAsync(10, 1, 2, "NDVI", "2026-01-01"))
                .ReturnsAsync(new byte[] { 1, 2, 3 });

            var ok = await _controller.GetTile(10, 1, 2, "NDVI", "2026-01-01");
            var file = Assert.IsType<FileContentResult>(ok);
            Assert.Equal("image/png", file.ContentType);
            Assert.Equal(new byte[] { 1, 2, 3 }, file.FileContents);

            Assert.IsType<BadRequestObjectResult>(await _controller.GetTile(10, 1, 2, "NDVI", ""));
            Assert.IsType<BadRequestObjectResult>(await _controller.GetTile(10, 1, 2, "INVALIDO", "2026-01-01"));

            _sateliteService
                .Setup(s => s.GetTileAsync(10, 1, 2, "NDWI", "2026-01-01"))
                .ReturnsAsync((byte[]?)null);
            Assert.IsType<NotFoundResult>(await _controller.GetTile(10, 1, 2, "NDWI", "2026-01-01"));
        }

        [Fact]
        public async Task GetTile_ErrorDelServicio_Devuelve500SinExponerDetalle()
        {
            _sateliteService
                .Setup(s => s.GetTileAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno tile"));

            var result = await _controller.GetTile(10, 1, 2, "NDVI", "2026-01-01");

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var json = System.Text.Json.JsonSerializer.Serialize(error.Value);
            Assert.DoesNotContain("detalle interno tile", json);
        }

        [Fact]
        public async Task GetIndicesLote_ConPlanPermitido_DevuelveDatosONoData()
        {
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.GetIndicesLoteAsync(5, null))
                .ReturnsAsync(new IndicesSatelitalesLoteDto { NDVIPromedio = 0.5m });

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetIndicesLote(5));
            var response = Assert.IsType<GenericResponse<IndicesSatelitalesLoteDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(0.5m, response.Object!.NDVIPromedio);

            _sateliteService
                .Setup(s => s.GetIndicesLoteAsync(5, null))
                .ReturnsAsync((IndicesSatelitalesLoteDto?)null);
            var sinDatos = Assert.IsType<OkObjectResult>(await _controller.GetIndicesLote(5));
            Assert.False(((GenericResponse<IndicesSatelitalesLoteDto>)sinDatos.Value!).Success);

            _loteService
                .Setup(s => s.GetByIdAsync(6))
                .ReturnsAsync(OperationResult<Lote>.Failure("No existe", "NOT_FOUND"));
            var ajeno = Assert.IsType<OkObjectResult>(await _controller.GetIndicesLote(6));
            Assert.False(((GenericResponse<IndicesSatelitalesLoteDto>)ajeno.Value!).Success);
        }

        [Fact]
        public async Task GetIndicesCampo_ConPlanPermitido_DevuelveDatosONoData()
        {
            _campoService
                .Setup(s => s.GetByIdAsync(3))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(new Campo { Id = 3, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.GetIndicesCampoAsync(3, null))
                .ReturnsAsync(new IndicesSatelitalesLoteDto { NDWIPromedio = 0.25m });

            var ok = Assert.IsType<OkObjectResult>(await _controller.GetIndicesCampo(3));
            var response = Assert.IsType<GenericResponse<IndicesSatelitalesLoteDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(0.25m, response.Object!.NDWIPromedio);

            _sateliteService
                .Setup(s => s.GetIndicesCampoAsync(3, null))
                .ReturnsAsync((IndicesSatelitalesLoteDto?)null);
            var sinDatos = Assert.IsType<OkObjectResult>(await _controller.GetIndicesCampo(3));
            Assert.False(((GenericResponse<IndicesSatelitalesLoteDto>)sinDatos.Value!).Success);

            _campoService
                .Setup(s => s.GetByIdAsync(4))
                .ReturnsAsync(OperationResult<Campo>.Failure("No existe", "NOT_FOUND"));
            var ajeno = Assert.IsType<OkObjectResult>(await _controller.GetIndicesCampo(4));
            Assert.False(((GenericResponse<IndicesSatelitalesLoteDto>)ajeno.Value!).Success);
        }

        [Fact]
        public async Task EndpointsConCookie_SinCapacidadSatelital_DevuelvePlanLimit()
        {
            _planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(1))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(false));

            AssertPlanLimit(await _controller.GetTile(10, 1, 2, "NDVI", "2026-01-01"));
            AssertPlanLimit(await _controller.GetIndicesLote(5));
            AssertPlanLimit(await _controller.GetIndicesCampo(3));
            AssertPlanLimit(await _controller.GetLotesPendientes(5));
            AssertPlanLimit(await _controller.ActualizarIndicesLote(5));

            _sateliteService.Verify(
                s => s.GetTileAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()),
                Times.Never);
            _sateliteService.Verify(
                s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()),
                Times.Never);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _campoService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task EndpointsConCookie_SinLicenciaEnContexto_DevuelvePlanLimit()
        {
            _userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);

            AssertPlanLimit(await _controller.GetIndicesLote(5));
            AssertPlanLimit(await _controller.ActualizarIndicesLote(5));

            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(It.IsAny<int>()), Times.Never);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task EndpointsConApiKey_SinCapacidadSatelital_DevuelvePlanLimitConScopeSistema()
        {
            _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            ConApiKeyValida(idLicencia: 2);
            var scopeSistema = false;
            _planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(2))
                .Callback(() => scopeSistema = _accessor.Current?.EsScopeSistema == true)
                .ReturnsAsync(OperationResult<bool>.SuccessResult(false));

            AssertPlanLimit(await _controller.GetLotesPendientes(5));
            AssertPlanLimit(await _controller.ActualizarIndicesLoteApi(5));

            Assert.True(scopeSistema);
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(2), Times.Exactly(2));
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(1), Times.Never);
            _sateliteService.Verify(
                s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()),
                Times.Never);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task Health_SinCapacidadSatelital_SigueRespondiendoSinConsultarPlan()
        {
            _planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(false));
            _sateliteService.Setup(s => s.HealthCheckAsync()).ReturnsAsync(true);

            var result = await _controller.Health();

            var ok = Assert.IsType<OkObjectResult>(result);
            var json = System.Text.Json.JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"status\":\"healthy\"", json);
            Assert.Contains("\"service\":\"satelite\"", json);
            Assert.Contains("\"copernicusConnected\":true", json);
            _sateliteService.Verify(s => s.HealthCheckAsync(), Times.Once);
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task EndpointsConCookie_ErrorAlValidarPlan_Devuelve503FailClosed()
        {
            _planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(1))
                .ReturnsAsync(OperationResult<bool>.Failure("Error DB", "DATABASE_ERROR"));

            AssertServicioNoDisponible(await _controller.GetTile(10, 1, 2, "NDVI", "2026-01-01"));
            AssertServicioNoDisponible(await _controller.GetIndicesLote(5));
            AssertServicioNoDisponible(await _controller.GetIndicesCampo(3));
            AssertServicioNoDisponible(await _controller.GetLotesPendientes(5));
            AssertServicioNoDisponible(await _controller.ActualizarIndicesLote(5));

            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(1), Times.Exactly(5));
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _campoService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _sateliteService.Verify(
                s => s.GetTileAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()),
                Times.Never);
            _sateliteService.Verify(
                s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()),
                Times.Never);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }

        [Fact]
        public async Task EndpointsConApiKey_ErrorAlValidarPlan_Devuelve503FailClosed()
        {
            _controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            ConApiKeyValida(idLicencia: 2);
            var scopeSistema = false;
            _planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(2))
                .Callback(() => scopeSistema = _accessor.Current?.EsScopeSistema == true)
                .ReturnsAsync(OperationResult<bool>.Failure("Error DB", "DATABASE_ERROR"));

            AssertServicioNoDisponible(await _controller.GetLotesPendientes(5));
            AssertServicioNoDisponible(await _controller.ActualizarIndicesLoteApi(5));

            Assert.True(scopeSistema);
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(2), Times.Exactly(2));
            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(1), Times.Never);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _sateliteService.Verify(
                s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()),
                Times.Never);
            _sateliteService.Verify(
                s => s.ActualizarIndicesLoteAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<DateTime?>()),
                Times.Never);
        }
    }
}
