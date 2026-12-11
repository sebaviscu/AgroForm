using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using System.Collections.Generic;
using System.Security.Claims;
using Xunit;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Endurecimiento de los endpoints satelitales usados por n8n:
    /// API key, existencia del lote antes del rate limit y aislamiento.
    /// </summary>
    public class SateliteControllerSecurityTests
    {
        private readonly Mock<ISateliteService> _sateliteService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<ICampoService> _campoService = new();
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
                Mock.Of<ILogger<SateliteController>>())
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
        public async Task ActualizarApi_LoteInexistente_DevuelveNotFoundAntesDelRateLimit()
        {
            ConApiKey("clave-de-test");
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
            ConApiKey("clave-de-test");
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, null, null))
                .ReturnsAsync(3);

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
    }
}
