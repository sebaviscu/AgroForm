using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class AdjuntoControllerTests
    {
        private readonly Mock<IAdjuntoOperacionService> _service = new();
        private readonly Mock<ILogger<AdjuntoController>> _logger = new();

        private AdjuntoController CrearController(
            bool autenticado = true,
            Roles? rol = Roles.Administrador,
            string? rolClaim = null)
        {
            var controller = new AdjuntoController(_logger.Object, _service.Object);

            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "7"));
                claims.Add(new Claim(ClaimTypes.Name, "admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", ((int)Monedas.Peso).ToString()));
                var claimRol = rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : null);
                if (claimRol != null)
                    claims.Add(new Claim(ClaimTypes.Role, claimRol));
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
                    ControllerName = nameof(AdjuntoController),
                    ActionName = "Test"
                }
            };

            return controller;
        }

        private static IFormFile CrearArchivo(
            byte[] contenido,
            string? nombre = "foto.jpg",
            string? contentType = "image/jpeg")
        {
            var mock = new Mock<IFormFile>();
            mock.SetupGet(f => f.Length).Returns(contenido.Length);
            mock.SetupGet(f => f.FileName).Returns(nombre!);
            mock.SetupGet(f => f.ContentType).Returns(contentType!);
            mock.Setup(f => f.OpenReadStream()).Returns(() => new MemoryStream(contenido));
            return mock.Object;
        }

        private static byte[] JpegBytes() => new byte[]
        {
            0xFF, 0xD8,
            0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x10,
            0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
            0xFF, 0xD9
        };

        private void ConfigurarSubidaOk(int id = 5)
        {
            _service.Setup(s => s.SubirAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<Stream>(),
                    It.IsAny<long>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<AdjuntoOperacionDto>.SuccessResult(new AdjuntoOperacionDto
                {
                    Id = id,
                    TipoEntidad = TiposAdjuntoOperacion.Siembra,
                    IdEntidad = 10,
                    NombreArchivo = "foto.jpg",
                    ContentType = "image/jpeg",
                    TamanoBytes = 8
                }));
        }

        private static GenericResponse<T> LeerObjectResult<T>(IActionResult result, int status)
        {
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            return Assert.IsType<GenericResponse<T>>(objectResult.Value);
        }

        // ============================================================
        // Atributos y autorización
        // ============================================================

        [Fact]
        public void Controller_TieneAuthorizeRouteYVerbosEsperados()
        {
            var tipo = typeof(AdjuntoController);

            var authorize = tipo.GetCustomAttribute<AuthorizeAttribute>(inherit: true);
            Assert.NotNull(authorize);
            Assert.Equal("AgroFormAuth", authorize!.AuthenticationSchemes);

            var route = tipo.GetCustomAttribute<RouteAttribute>(inherit: true);
            Assert.NotNull(route);
            Assert.Equal("[controller]/[action]", route!.Template);

            var subir = tipo.GetMethod(nameof(AdjuntoController.Subir))!;
            Assert.NotNull(subir.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(subir.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            var sizeLimit = subir.GetCustomAttribute<RequestSizeLimitAttribute>();
            Assert.NotNull(sizeLimit);
            Assert.Equal(
                AdjuntoOperacionService.LimiteBytesSolicitud,
                ((Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata)sizeLimit!).MaxRequestBodySize);
            var formLimits = subir.GetCustomAttribute<RequestFormLimitsAttribute>();
            Assert.NotNull(formLimits);
            Assert.Equal(AdjuntoOperacionService.LimiteBytesSolicitud, formLimits!.MultipartBodyLengthLimit);

            var descargar = tipo.GetMethod(nameof(AdjuntoController.Descargar))!;
            Assert.NotNull(descargar.GetCustomAttribute<HttpGetAttribute>());

            var obtener = tipo.GetMethod(nameof(AdjuntoController.ObtenerPorOperacion))!;
            Assert.NotNull(obtener.GetCustomAttribute<HttpGetAttribute>());

            var eliminar = tipo.GetMethod(nameof(AdjuntoController.Eliminar))!;
            Assert.NotNull(eliminar.GetCustomAttribute<HttpDeleteAttribute>());
            Assert.NotNull(eliminar.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }

        [Fact]
        public async Task Subir_ConOperador_EsRechazado()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("NoExiste")]
        public async Task Subir_SinRolValido_EsRechazado(string? rolClaim)
        {
            var controller = CrearController(rol: null, rolClaim: rolClaim);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10));
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Subir_ConRolAutorizado_LlegaAlServicio(Roles rol)
        {
            ConfigurarSubidaOk();
            var controller = CrearController(rol: rol);

            var result = await controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AdjuntoOperacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Foto adjuntada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            Assert.Equal(TiposAdjuntoOperacion.Siembra, response.Object.TipoEntidad);
            Assert.Equal(10, response.Object.IdEntidad);
            Assert.Equal("foto.jpg", response.Object.NombreArchivo);
            Assert.Equal("image/jpeg", response.Object.ContentType);
            Assert.Equal(8, response.Object.TamanoBytes);
            _service.Verify(s => s.SubirAsync(
                "siembra", 10, "foto.jpg", "image/jpeg",
                It.IsAny<Stream>(), JpegBytes().Length, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Subir_SinAutenticacion_RedirigeAlLogin()
        {
            var controller = CrearController(autenticado: false);

            var result = await controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Descargar_ConOperador_EsRechazado()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Descargar(1));
        }

        [Fact]
        public async Task ObtenerPorOperacion_ConOperador_EsRechazado()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.ObtenerPorOperacion("siembra", 10));
        }

        [Fact]
        public async Task Eliminar_ConOperador_EsRechazado()
        {
            var controller = CrearController(rol: Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Eliminar(1));
        }

        // ============================================================
        // Subir
        // ============================================================

        [Fact]
        public async Task Subir_SinArchivo_DevuelveBadRequestSinLlamarAlServicio()
        {
            var controller = CrearController();

            var result = await controller.Subir(null, "siembra", 10);

            var response = LeerObjectResult<AdjuntoOperacionDto>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            Assert.Contains("foto", response.Message);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Subir_ArchivoVacio_DevuelveBadRequestSinLlamarAlServicio()
        {
            var controller = CrearController();

            var result = await controller.Subir(CrearArchivo(Array.Empty<byte>()), "siembra", 10);

            var response = LeerObjectResult<AdjuntoOperacionDto>(result, StatusCodes.Status400BadRequest);
            Assert.False(response.Success);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Subir_Exitosa_DevuelveOkConDtoYMensaje()
        {
            ConfigurarSubidaOk(55);
            var controller = CrearController();

            var result = await controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AdjuntoOperacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(55, response.Object!.Id);
            Assert.Equal("Foto adjuntada correctamente.", response.Message);
        }

        [Fact]
        public async Task Subir_SinNombreDeUsuarioEnClaims_UsaCadenaVacia()
        {
            ConfigurarSubidaOk();
            var controller = CrearController();
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1")
            }, "AgroFormAuth");
            controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(identity);

            var result = await controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AdjuntoOperacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Foto adjuntada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            _service.Verify(s => s.SubirAsync(
                "siembra", 10, "foto.jpg", "image/jpeg",
                It.IsAny<Stream>(), JpegBytes().Length, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Subir_SinContextoHttp_RedirigeAlLogin()
        {
            var controller = CrearController();
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = null!,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(AdjuntoController),
                    ActionName = "Test"
                }
            };

            var result = await controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10);

            Assert.IsType<RedirectToActionResult>(result);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Subir_SinUsuarioNiIdentidad_RedirigeAlLogin()
        {
            var controllerSinUsuario = CrearController();
            var httpContextSinUsuario = new Mock<HttpContext>();
            httpContextSinUsuario.SetupGet(h => h.User).Returns((ClaimsPrincipal)null!);
            controllerSinUsuario.ControllerContext = new ControllerContext
            {
                HttpContext = httpContextSinUsuario.Object,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(AdjuntoController),
                    ActionName = "Test"
                }
            };
            var resultSinUsuario = await controllerSinUsuario.Subir(
                CrearArchivo(JpegBytes()), "siembra", 10);
            Assert.IsType<RedirectToActionResult>(resultSinUsuario);

            var controllerSinIdentidad = CrearController();
            controllerSinIdentidad.ControllerContext.HttpContext.User = new ClaimsPrincipal();
            var resultSinIdentidad = await controllerSinIdentidad.Subir(
                CrearArchivo(JpegBytes()), "siembra", 10);
            Assert.IsType<RedirectToActionResult>(resultSinIdentidad);

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Subir_ConArchivoNombreDeFormulario_UsaEseNombre()
        {
            ConfigurarSubidaOk();
            var controller = CrearController();

            var result = await controller.Subir(
                CrearArchivo(JpegBytes(), nombre: "camara.jpg"),
                "siembra",
                10,
                archivoNombre: "foto de campo.jpg");

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AdjuntoOperacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Foto adjuntada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            _service.Verify(s => s.SubirAsync(
                "siembra", 10, "foto de campo.jpg", "image/jpeg",
                It.IsAny<Stream>(), JpegBytes().Length, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Subir_ConArchivoNombreBlanco_UsaNombreDelArchivo()
        {
            ConfigurarSubidaOk();
            var controller = CrearController();

            var result = await controller.Subir(
                CrearArchivo(JpegBytes(), nombre: "camara.jpg"),
                "siembra",
                10,
                archivoNombre: "   ");

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AdjuntoOperacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Foto adjuntada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            _service.Verify(s => s.SubirAsync(
                "siembra", 10, "camara.jpg", "image/jpeg",
                It.IsAny<Stream>(), JpegBytes().Length, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Subir_TipoYNombreNulos_LosNormalizaAVacios()
        {
            ConfigurarSubidaOk();
            var controller = CrearController();

            var result = await controller.Subir(
                CrearArchivo(JpegBytes(), nombre: null, contentType: null),
                tipo: null,
                idEntidad: 10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AdjuntoOperacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Foto adjuntada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            _service.Verify(s => s.SubirAsync(
                string.Empty, 10, string.Empty, string.Empty,
                It.IsAny<Stream>(), JpegBytes().Length, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("SAVE_FAILED", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("TIMEOUT", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("TRANSIENT_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("CONCURRENCY_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task Subir_CuandoServicioFalla_MapeaEstado(string errorCode, int status)
        {
            _service.Setup(s => s.SubirAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<Stream>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<AdjuntoOperacionDto>.Failure("Error controlado", errorCode));
            var controller = CrearController();

            var result = await controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10);

            var response = LeerObjectResult<AdjuntoOperacionDto>(result, status);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
        }

        [Fact]
        public async Task Subir_CuandoServicioLanzaExcepcion_Devuelve500SinDetalle()
        {
            _service.Setup(s => s.SubirAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<Stream>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle-secreto"));
            var controller = CrearController();

            var result = await controller.Subir(CrearArchivo(JpegBytes()), "siembra", 10);

            var response = LeerObjectResult<object>(result, StatusCodes.Status500InternalServerError);
            Assert.False(response.Success);
            Assert.Equal("No se pudo adjuntar la foto.", response.Message);
            Assert.DoesNotContain("detalle-secreto", response.Message);
        }

        // ============================================================
        // Descargar
        // ============================================================

        [Fact]
        public async Task Descargar_Exitosa_DevuelveArchivoYHeadersSeguros()
        {
            var contenido = JpegBytes();
            _service.Setup(s => s.DescargarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<AdjuntoOperacionDescargaDto>.SuccessResult(
                    new AdjuntoOperacionDescargaDto
                    {
                        Id = 5,
                        TipoEntidad = TiposAdjuntoOperacion.Siembra,
                        IdEntidad = 10,
                        NombreArchivo = "foto.jpg",
                        ContentType = "image/jpeg",
                        TamanoBytes = contenido.Length,
                        Contenido = contenido
                    }));
            var controller = CrearController();

            var result = await controller.Descargar(5);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal(contenido, file.FileContents);
            Assert.Equal("image/jpeg", file.ContentType);
            Assert.Equal("foto.jpg", file.FileDownloadName);
            var headers = controller.ControllerContext.HttpContext.Response.Headers;
            Assert.Equal("private, no-store", headers["Cache-Control"].ToString());
            Assert.Equal("no-cache", headers["Pragma"].ToString());
            Assert.Equal("nosniff", headers["X-Content-Type-Options"].ToString());
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        public async Task Descargar_CuandoServicioFalla_MapeaEstado(string errorCode, int status)
        {
            _service.Setup(s => s.DescargarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<AdjuntoOperacionDescargaDto>.Failure(
                    "No se encontró el adjunto", errorCode));
            var controller = CrearController();

            var result = await controller.Descargar(5);

            var response = LeerObjectResult<object>(result, status);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el adjunto", response.Message);
        }

        [Fact]
        public async Task Descargar_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.DescargarAsync(5, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var controller = CrearController();

            var result = await controller.Descargar(5);

            var response = LeerObjectResult<object>(result, StatusCodes.Status500InternalServerError);
            Assert.False(response.Success);
            Assert.Equal("No se pudo descargar la foto.", response.Message);
        }

        // ============================================================
        // ObtenerPorOperacion
        // ============================================================

        [Fact]
        public async Task ObtenerPorOperacion_Existente_DevuelveMetadata()
        {
            _service.Setup(s => s.ObtenerPorOperacionAsync(
                    TiposAdjuntoOperacion.Siembra, 10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<AdjuntoOperacionDto?>.SuccessResult(new AdjuntoOperacionDto
                {
                    Id = 8,
                    TipoEntidad = TiposAdjuntoOperacion.Siembra,
                    IdEntidad = 10,
                    NombreArchivo = "foto.jpg",
                    ContentType = "image/jpeg",
                    TamanoBytes = 8
                }));
            var controller = CrearController();

            var result = await controller.ObtenerPorOperacion("siembra", 10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<AdjuntoOperacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(8, response.Object!.Id);
            Assert.Equal("Foto encontrada.", response.Message);
        }

        [Fact]
        public async Task ObtenerPorOperacion_SinAdjunto_DevuelveNotFound()
        {
            _service.Setup(s => s.ObtenerPorOperacionAsync(
                    TiposAdjuntoOperacion.Siembra, 10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<AdjuntoOperacionDto?>.SuccessResult(null));
            var controller = CrearController();

            var result = await controller.ObtenerPorOperacion("siembra", 10);

            var response = LeerObjectResult<AdjuntoOperacionDto>(result, StatusCodes.Status404NotFound);
            Assert.False(response.Success);
            Assert.Contains("No se encontró una foto", response.Message);
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        public async Task ObtenerPorOperacion_CuandoServicioFalla_MapeaEstado(string errorCode, int status)
        {
            _service.Setup(s => s.ObtenerPorOperacionAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<AdjuntoOperacionDto?>.Failure("Error", errorCode));
            var controller = CrearController();

            var result = await controller.ObtenerPorOperacion("siembra", 10);

            var response = LeerObjectResult<AdjuntoOperacionDto>(result, status);
            Assert.False(response.Success);
            Assert.Equal("Error", response.Message);
        }

        [Fact]
        public async Task ObtenerPorOperacion_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.ObtenerPorOperacionAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var controller = CrearController();

            var result = await controller.ObtenerPorOperacion("siembra", 10);

            var response = LeerObjectResult<object>(result, StatusCodes.Status500InternalServerError);
            Assert.False(response.Success);
        }

        // ============================================================
        // Eliminar
        // ============================================================

        [Fact]
        public async Task Eliminar_Exitosa_DevuelveOk()
        {
            _service.Setup(s => s.EliminarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            var controller = CrearController();

            var result = await controller.Eliminar(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Foto eliminada correctamente.", response.Message);
            _service.Verify(s => s.EliminarAsync(5, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        public async Task Eliminar_CuandoServicioFalla_MapeaEstado(string errorCode, int status)
        {
            _service.Setup(s => s.EliminarAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult.Failure("Error al eliminar", errorCode));
            var controller = CrearController();

            var result = await controller.Eliminar(5);

            var response = LeerObjectResult<int>(result, status);
            Assert.False(response.Success);
            Assert.Equal("Error al eliminar", response.Message);
        }

        [Fact]
        public async Task Eliminar_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            _service.Setup(s => s.EliminarAsync(5, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var controller = CrearController();

            var result = await controller.Eliminar(5);

            var response = LeerObjectResult<object>(result, StatusCodes.Status500InternalServerError);
            Assert.False(response.Success);
            Assert.Equal("No se pudo eliminar la foto.", response.Message);
        }
    }
}
