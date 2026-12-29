using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2CoberturaCierreNuevosOrdenTrabajoControllerTests
    {
        private readonly Mock<IOrdenTrabajoService> _service = new();
        private readonly Mock<IOrdenTrabajoAdjuntoService> _adjuntoService = new();
        private readonly Mock<ILogger<OrdenTrabajoController>> _logger = new();
        private readonly OrdenTrabajoController _controller;

        public Fase2CoberturaCierreNuevosOrdenTrabajoControllerTests()
        {
            _controller = new OrdenTrabajoController(_logger.Object, _service.Object, _adjuntoService.Object);
            ConfigurarUsuario(Roles.Administrador);
        }

        private void ConfigurarUsuario(Roles? rol, bool autenticado = true, bool incluirNombre = true)
        {
            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                if (incluirNombre)
                    claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                if (rol.HasValue)
                    claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));
            }

            var identidad = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identidad)
            };
            httpContext.Request.Scheme = "https";
            httpContext.Request.Host = new HostString("localhost", 7001);

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(OrdenTrabajoController),
                    ActionName = "Test"
                }
            };
        }

        private static OrdenTrabajoInputDto CrearDto() => new()
        {
            Id = 5,
            IdCampo = 1,
            IdLote = 1,
            TipoLabor = TipoActividadEnum.Pulverizacion,
            FechaPlanificada = new DateOnly(2026, 12, 26),
            Detalles = new List<OrdenTrabajoDetalleDto>
            {
                new() { IdProducto = 1, Dosis = 2.5m, IdDeposito = 1 }
            }
        };

        [Theory]
        [InlineData(null)]
        [InlineData(Roles.Lectura)]
        [InlineData(Roles.Contador)]
        public void Index_SinRolPermitido_LanzaAccessViolationException(Roles? rol)
        {
            ConfigurarUsuario(rol);

            Assert.Throws<AccessViolationException>(() => _controller.Index());
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.SuperAdmin)]
        public void Index_ConRolPermitido_RetornaVista(Roles rol)
        {
            ConfigurarUsuario(rol);

            Assert.IsType<ViewResult>(_controller.Index());
        }

        [Fact]
        public async Task EditarEnviarCancelarCrearEnlaceYRevocarEnlace_Excepciones_Devuelven500SinDetalles()
        {
            const string secreto = "detalle-secreto";
            _service.Setup(s => s.EditarAsync(It.IsAny<OrdenTrabajoInputDto>()))
                .ThrowsAsync(new InvalidOperationException(secreto));
            _service.Setup(s => s.EnviarAsync(It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException(secreto));
            _service.Setup(s => s.CancelarAsync(It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException(secreto));
            _service.Setup(s => s.CrearEnlaceAsync(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int?>()))
                .ThrowsAsync(new InvalidOperationException(secreto));
            _service.Setup(s => s.RevocarEnlaceAsync(It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException(secreto));

            var results = new IActionResult[]
            {
                await _controller.Editar(CrearDto()),
                await _controller.Enviar(new OrdenTrabajoAccionRequest { Id = 1 }),
                await _controller.Cancelar(new OrdenTrabajoAccionRequest { Id = 1 }),
                await _controller.CrearEnlace(new CrearEnlaceOrdenTrabajoRequest
                {
                    IdOrdenTrabajo = 1,
                    PermiteConfirmar = true
                }),
                await _controller.RevocarEnlace(new RevocarEnlaceOrdenTrabajoRequest { Id = 1 })
            };

            foreach (var result in results)
            {
                var objectResult = Assert.IsType<ObjectResult>(result);
                Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
                var body = Assert.IsType<GenericResponse<object>>(objectResult.Value);
                Assert.False(body.Success);
                Assert.DoesNotContain(secreto, body.Message);
            }
        }

        [Fact]
        public async Task ListarAdjuntos_ErroresExcepcionYDataNula_MapeanRespuesta()
        {
            _adjuntoService.Setup(s => s.ListarAsync(20, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OrdenTrabajoAdjuntoDto>>.Failure(
                    "Validación", "VALIDATION_ERROR"));
            var bad = Assert.IsType<BadRequestObjectResult>(await _controller.ListarAdjuntos(20));
            Assert.Equal("Validación", ((GenericResponse<OrdenTrabajoAdjuntoDto>)bad.Value!).Message);

            _adjuntoService.Setup(s => s.ListarAsync(21, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OrdenTrabajoAdjuntoDto>>.Failure(
                    "Base", "DATABASE_ERROR"));
            var unavailable = Assert.IsAssignableFrom<ObjectResult>(await _controller.ListarAdjuntos(21));
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, unavailable.StatusCode);

            _adjuntoService.Setup(s => s.ListarAsync(22, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle-secreto"));
            var error = Assert.IsType<ObjectResult>(await _controller.ListarAdjuntos(22));
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            Assert.DoesNotContain("detalle-secreto", ((GenericResponse<object>)error.Value!).Message);

            _adjuntoService.Setup(s => s.ListarAsync(23, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OrdenTrabajoAdjuntoDto>>.SuccessResult(null!));
            var ok = Assert.IsType<OkObjectResult>(await _controller.ListarAdjuntos(23));
            Assert.Empty(Assert.IsType<GenericResponse<OrdenTrabajoAdjuntoDto>>(ok.Value).ListObject!);

            _adjuntoService.Setup(s => s.ListarAsync(24, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<OrdenTrabajoAdjuntoDto>>.Failure(
                    null!, "VALIDATION_ERROR"));
            var nullMessage = Assert.IsType<BadRequestObjectResult>(await _controller.ListarAdjuntos(24));
            Assert.Equal(
                "No se pudo procesar la solicitud.",
                ((GenericResponse<OrdenTrabajoAdjuntoDto>)nullMessage.Value!).Message);
        }

        [Fact]
        public async Task ListarListarEnlacesYObtener_DataNulaYMensajeNulo_UsanValoresPorDefecto()
        {
            _service.Setup(s => s.ListarAsync())
                .ReturnsAsync(OperationResult<List<OrdenTrabajoDto>>.SuccessResult(null!));
            var okList = Assert.IsType<OkObjectResult>(await _controller.Listar());
            Assert.Empty(Assert.IsType<GenericResponse<OrdenTrabajoDto>>(okList.Value).ListObject!);

            _service.Setup(s => s.ListarEnlacesAsync(1))
                .ReturnsAsync(OperationResult<List<EnlaceOrdenTrabajoItemDto>>.SuccessResult(null!));
            var okEnlaces = Assert.IsType<OkObjectResult>(await _controller.ListarEnlaces(1));
            Assert.Empty(Assert.IsType<GenericResponse<EnlaceOrdenTrabajoItemDto>>(okEnlaces.Value).ListObject!);

            _service.Setup(s => s.ObtenerAsync(1))
                .ReturnsAsync(OperationResult<OrdenTrabajoDto>.Failure(null!, "VALIDATION_ERROR"));
            var bad = Assert.IsType<BadRequestObjectResult>(await _controller.Obtener(1));
            Assert.Equal(
                "No se pudo procesar la solicitud.",
                Assert.IsType<GenericResponse<OrdenTrabajoDto>>(bad.Value!).Message);
        }

        [Fact]
        public async Task Listar_SinClaimDeNombre_UsaNombreVacioYRespondeOk()
        {
            ConfigurarUsuario(Roles.Administrador, incluirNombre: false);
            _service.Setup(s => s.ListarAsync())
                .ReturnsAsync(OperationResult<List<OrdenTrabajoDto>>.SuccessResult(new List<OrdenTrabajoDto>()));

            var ok = Assert.IsType<OkObjectResult>(await _controller.Listar());
            var response = Assert.IsType<GenericResponse<OrdenTrabajoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Órdenes de trabajo obtenidas correctamente.", response.Message);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
            _service.Verify(s => s.ListarAsync(), Times.Once);
        }

        [Fact]
        public async Task SubirAdjunto_TipoYMetadataNulos_LlamaAlServicioConVacios()
        {
            var archivo = new Mock<IFormFile>();
            archivo.SetupGet(f => f.Length).Returns(3);
            archivo.SetupGet(f => f.FileName).Returns((string)null!);
            archivo.SetupGet(f => f.ContentType).Returns((string)null!);
            archivo.Setup(f => f.OpenReadStream()).Returns(() => new MemoryStream(new byte[] { 1, 2, 3 }));
            _adjuntoService.Setup(s => s.SubirAsync(
                    5, "", "", "", It.IsAny<Stream>(), 3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "Validación", "VALIDATION_ERROR"));

            var result = await _controller.SubirAdjunto(archivo.Object, 5, null);

            Assert.IsType<BadRequestObjectResult>(result);
            _adjuntoService.Verify(s => s.SubirAsync(
                5, "", "", "", It.IsAny<Stream>(), 3, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
