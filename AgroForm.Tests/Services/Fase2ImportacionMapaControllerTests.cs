using System.Reflection;
using System.Security.Claims;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2ImportacionMapaControllerTests
    {
        private sealed class StubFormFile : IFormFile
        {
            public string ContentType { get; set; } = "text/csv";
            public string ContentDisposition { get; set; } = string.Empty;
            public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
            public long Length { get; set; }
            public string Name { get; set; } = "archivo";
            public string FileName { get; set; } = "mapa.csv";
            public Stream Stream { get; set; } = Stream.Null;

            public void CopyTo(Stream target) => Stream.CopyTo(target);

            public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
                => Stream.CopyToAsync(target, cancellationToken);

            public Stream OpenReadStream() => Stream;
        }

        private sealed class StreamQueFalla : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => 0;
                set => throw new NotSupportedException();
            }

            public override void Flush()
            {
            }

            public override int Read(byte[] buffer, int offset, int count)
                => throw new IOException("stream roto");

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        private readonly Mock<IImportacionMapaService> _service = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ILoteService> _loteService = new();

        private Mock<IImportacionMapaService> CrearMockServicio(int maxBytes = 2 * 1024 * 1024, int maxFilas = 5000)
        {
            var mock = new Mock<IImportacionMapaService>();
            mock.SetupGet(s => s.MaxBytes).Returns(maxBytes);
            mock.SetupGet(s => s.MaxFilas).Returns(maxFilas);
            return mock;
        }

        private ImportacionMapaController Crear(
            Mock<IImportacionMapaService>? servicio = null,
            Roles? rol = Roles.Administrador,
            bool autenticado = true,
            string? rolClaim = null)
        {
            var controller = new ImportacionMapaController(
                Mock.Of<ILogger<ImportacionMapaController>>(),
                (servicio ?? _service).Object,
                _campaniaService.Object,
                _loteService.Object);
            Configurar(controller, rol, autenticado, rolClaim);
            return controller;
        }

        private static void Configurar(
            ImportacionMapaController controller,
            Roles? rol,
            bool autenticado = true,
            string? rolClaim = null)
        {
            var claims = new List<Claim>();
            if (autenticado)
            {
                claims.Add(new Claim(ClaimTypes.NameIdentifier, "1"));
                claims.Add(new Claim(ClaimTypes.Name, "Admin"));
                claims.Add(new Claim("Licencia", "1"));
                claims.Add(new Claim("Campania", "1"));
                claims.Add(new Claim("Moneda", "1"));
                var rolValor = rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : null);
                if (rolValor != null)
                    claims.Add(new Claim(ClaimTypes.Role, rolValor));
            }

            var identidad = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identidad) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ImportacionMapaController),
                    ActionName = "Test"
                }
            };
        }

        private static StubFormFile CrearArchivo(
            byte[]? contenido = null,
            string nombre = "mapa.csv",
            string contentType = "text/csv")
        {
            contenido ??= Encoding.UTF8.GetBytes("lote;rendimiento\nLote 1;8");
            return new StubFormFile
            {
                FileName = nombre,
                ContentType = contentType,
                Length = contenido.Length,
                Stream = new MemoryStream(contenido)
            };
        }

        private static GenericResponse<T> LeerRespuesta<T>(IActionResult result, int statusEsperado)
        {
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(statusEsperado, objectResult.StatusCode);
            return Assert.IsType<GenericResponse<T>>(objectResult.Value);
        }

        private void ConfigurarCatalogos()
        {
            _campaniaService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Campania>>.SuccessResult(new List<Campania>
                {
                    new() { Id = 2, Nombre = "2026/27" },
                    new() { Id = 1, Nombre = "2025/26" }
                }));
            _loteService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Lote>>.SuccessResult(new List<Lote>
                {
                    new() { Id = 1, Nombre = "Lote 1", IdCampo = 10, IdCampania = 1 }
                }));
            _service.Setup(s => s.ListarAsync(null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ImportacionMapaDto>>.SuccessResult(new List<ImportacionMapaDto>
                {
                    new() { Id = 5, NombreArchivo = "mapa.csv", Estado = "Listo" }
                }));
        }

        [Fact]
        public void Atributos_SeguridadRutaVerbosYLimites()
        {
            var tipo = typeof(ImportacionMapaController);
            var authorize = Assert.Single(tipo.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());
            Assert.Equal("AgroFormAuth", authorize.AuthenticationSchemes);
            var route = Assert.Single(tipo.GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>());
            Assert.Equal("[controller]/[action]", route.Template);

            Assert.NotNull(tipo.GetMethod(nameof(ImportacionMapaController.Index))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(tipo.GetMethod(nameof(ImportacionMapaController.Listar))!
                .GetCustomAttribute<HttpGetAttribute>());
            Assert.NotNull(tipo.GetMethod(nameof(ImportacionMapaController.DescargarPlantilla))!
                .GetCustomAttribute<HttpGetAttribute>());

            var procesar = tipo.GetMethod(nameof(ImportacionMapaController.Procesar))!;
            Assert.NotNull(procesar.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(procesar.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            Assert.NotNull(procesar.GetCustomAttribute<RequestSizeLimitAttribute>());
            Assert.NotNull(procesar.GetCustomAttribute<RequestFormLimitsAttribute>());
        }

        [Fact]
        public async Task Index_ConAdministrador_DevuelveDatosYCarga()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(2097152);
            _service.SetupGet(s => s.MaxFilas).Returns(5000);
            ConfigurarCatalogos();
            var controller = Crear(_service);

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ImportacionMapaIndexDto>(view.Model);
            Assert.Equal(2097152, vm.MaxBytes);
            Assert.Equal(5000, vm.MaxFilas);
            Assert.Equal("2 MB", vm.TamanoMaximoTexto);
            Assert.Equal(new[] { 2, 1 }, vm.Campanias.Select(c => c.Id).ToArray());
            Assert.Single(vm.Lotes);
            Assert.Single(vm.Importaciones);
        }

        [Fact]
        public async Task Index_ErroresYRoles()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(2048);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            _campaniaService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Campania>>.Failure("err", "DB"));
            _loteService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Lote>>.Failure("err", "DB"));
            _service.Setup(s => s.ListarAsync(null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ImportacionMapaDto>>.Failure("err", "DB"));
            var controller = Crear(_service);

            var view = Assert.IsType<ViewResult>(await controller.Index());
            var vm = Assert.IsType<ImportacionMapaIndexDto>(view.Model);
            Assert.Equal("2 KB", vm.TamanoMaximoTexto);
            Assert.Empty(vm.Campanias);
            Assert.Empty(vm.Lotes);
            Assert.Empty(vm.Importaciones);

            var falla = new Mock<ILoteService>();
            falla.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            var controllerFalla = new ImportacionMapaController(
                Mock.Of<ILogger<ImportacionMapaController>>(),
                _service.Object,
                _campaniaService.Object,
                falla.Object);
            Configurar(controllerFalla, Roles.Administrador);
            var viewFalla = Assert.IsType<ViewResult>(await controllerFalla.Index());
            Assert.Equal(2048, Assert.IsType<ImportacionMapaIndexDto>(viewFalla.Model).MaxBytes);

            var operador = Crear(_service, Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Index());

            var sinAuth = Crear(_service, Roles.Administrador, autenticado: false);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sinAuth.Index());

            var sinRol = Crear(_service, rol: null, autenticado: true, rolClaim: null);
            await Assert.ThrowsAsync<AccessViolationException>(() => sinRol.Index());
        }

        [Fact]
        public async Task Listar_ExitoErroresYExcepcion()
        {
            _service.Setup(s => s.ListarAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ImportacionMapaDto>>.SuccessResult(
                    new List<ImportacionMapaDto> { new() { Id = 7 } }));
            var controller = Crear(_service);

            var ok = await controller.Listar(1);
            var body = Assert.IsType<GenericResponse<ImportacionMapaDto>>(
                Assert.IsType<OkObjectResult>(ok).Value);
            Assert.True(body.Success);
            Assert.Single(body.ListObject!);

            _service.Setup(s => s.ListarAsync(2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ImportacionMapaDto>>.Failure("No existe", "NOT_FOUND"));
            LeerRespuesta<ImportacionMapaDto>(
                await controller.Listar(2), StatusCodes.Status404NotFound);

            _service.Setup(s => s.ListarAsync(3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<ImportacionMapaDto>>.Failure("", "VALIDATION_ERROR"));
            var bad = await controller.Listar(3);
            var badBody = LeerRespuesta<ImportacionMapaDto>(bad, StatusCodes.Status400BadRequest);
            Assert.Contains("No se pudieron obtener", badBody.Message);

            _service.Setup(s => s.ListarAsync(4, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var error = await controller.Listar(4);
            var errorBody = LeerRespuesta<object>(error, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudieron obtener las importaciones de mapas.", errorBody.Message);
            Assert.DoesNotContain("detalle interno", errorBody.Message);

            _service.Setup(s => s.ListarAsync(5, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("denegado"));
            LeerRespuesta<object>(await controller.Listar(5), StatusCodes.Status403Forbidden);

            _service.Setup(s => s.ListarAsync(6, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedAccessException("no auth"));
            Assert.IsType<RedirectToActionResult>(await controller.Listar(6));

            var operador = Crear(_service, Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Listar(1));
        }

        [Fact]
        public void DescargarPlantilla_DevuelveCsvConBomYRoles()
        {
            var controller = Crear(_service);

            var result = controller.DescargarPlantilla();

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("text/csv; charset=utf-8", file.ContentType);
            Assert.Equal("plantilla_importacion_mapas.csv", file.FileDownloadName);
            Assert.Equal(0xEF, file.FileContents[0]);
            Assert.Equal(0xBB, file.FileContents[1]);
            Assert.Equal(0xBF, file.FileContents[2]);
            var texto = Encoding.UTF8.GetString(file.FileContents, 3, file.FileContents.Length - 3);
            Assert.StartsWith("lote;rendimiento;superficie;cultivo;fecha;observacion", texto);
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());

            var operador = Crear(_service, Roles.Operador);
            Assert.Throws<AccessViolationException>(() => operador.DescargarPlantilla());
        }

        [Fact]
        public async Task Procesar_ArchivoValido_LlamaAlServicioYDevuelveOk()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(2048);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            var resumen = new ImportacionMapaResumenDto
            {
                Estado = "Listo",
                Importadas = 1,
                FilasProcesadas = 1
            };
            _service.Setup(s => s.ProcesarAsync("mapa.csv", It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.SuccessResult(resumen));
            var controller = Crear(_service);

            var result = await controller.Procesar(CrearArchivo(), null, null);

            var ok = Assert.IsType<OkObjectResult>(result);
            var body = Assert.IsType<GenericResponse<ImportacionMapaResumenDto>>(ok.Value);
            Assert.True(body.Success);
            Assert.Same(resumen, body.Object);
            Assert.Equal("Importación de mapa finalizada correctamente.", body.Message);
            _service.Verify(s => s.ProcesarAsync(
                "mapa.csv",
                It.Is<byte[]>(b => b.Length > 0),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Procesar_EstadoError_DevuelveMensajeConObservaciones()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(2048);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.SuccessResult(new ImportacionMapaResumenDto
                {
                    Estado = "Error",
                    Errores = 1
                }));
            var controller = Crear(_service);

            var result = await controller.Procesar(null, "lote;rendimiento\nLote 1;-1", null);

            var body = Assert.IsType<GenericResponse<ImportacionMapaResumenDto>>(
                Assert.IsType<OkObjectResult>(result).Value);
            Assert.Equal("Importación procesada con observaciones.", body.Message);
            _service.Verify(s => s.ProcesarAsync(
                "mapa_pegado.csv",
                It.IsAny<byte[]>(),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Procesar_EntradasInvalidas_DevuelveBadRequest()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(1024);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            var controller = Crear(_service);

            var sinNada = await controller.Procesar(null, null, null);
            var rSin = LeerRespuesta<ImportacionMapaResumenDto>(sinNada, StatusCodes.Status400BadRequest);
            Assert.Contains("Seleccioná un archivo", rSin.Message);

            var vacioArchivo = await controller.Procesar(CrearArchivo(Array.Empty<byte>()), null, null);
            Assert.Equal(StatusCodes.Status400BadRequest,
                Assert.IsAssignableFrom<ObjectResult>(vacioArchivo).StatusCode);

            var extension = await controller.Procesar(CrearArchivo(nombre: "mapa.pdf"), null, null);
            var rExt = LeerRespuesta<ImportacionMapaResumenDto>(extension, StatusCodes.Status400BadRequest);
            Assert.Contains("Formato no soportado", rExt.Message);

            var sinExtension = await controller.Procesar(CrearArchivo(nombre: "mapa"), null, null);
            Assert.Equal(StatusCodes.Status400BadRequest,
                Assert.IsAssignableFrom<ObjectResult>(sinExtension).StatusCode);

            var mime = await controller.Procesar(
                CrearArchivo(contentType: "image/png"), null, null);
            var rMime = LeerRespuesta<ImportacionMapaResumenDto>(mime, StatusCodes.Status400BadRequest);
            Assert.Contains("tipo de archivo", rMime.Message);

            var grande = await controller.Procesar(CrearArchivo(new byte[1025]), null, null);
            var rGrande = LeerRespuesta<ImportacionMapaResumenDto>(grande, StatusCodes.Status400BadRequest);
            Assert.Contains("tamaño máximo", rGrande.Message);

            var streamDeclarado = new StubFormFile
            {
                FileName = "mapa.csv",
                ContentType = "text/csv",
                Length = 10,
                Stream = new MemoryStream(new byte[2000])
            };
            var rStream = LeerRespuesta<ImportacionMapaResumenDto>(
                await controller.Procesar(streamDeclarado, null, null),
                StatusCodes.Status400BadRequest);
            Assert.Contains("tamaño máximo", rStream.Message);

            var streamVacio = new StubFormFile
            {
                FileName = "mapa.csv",
                ContentType = "text/csv",
                Length = 1,
                Stream = new MemoryStream()
            };
            var rVacio = LeerRespuesta<ImportacionMapaResumenDto>(
                await controller.Procesar(streamVacio, null, null),
                StatusCodes.Status400BadRequest);
            Assert.Contains("vacío", rVacio.Message);

            var textoGrande = await controller.Procesar(null, new string('a', 2000), null);
            var rTexto = LeerRespuesta<ImportacionMapaResumenDto>(textoGrande, StatusCodes.Status400BadRequest);
            Assert.Contains("tamaño máximo", rTexto.Message);
        }

        [Fact]
        public async Task Procesar_ArchivoConStreamRoto_Devuelve500Controlado()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(2048);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            var controller = Crear(_service);
            var archivoRoto = new StubFormFile
            {
                FileName = "mapa.csv",
                ContentType = "text/csv",
                Length = 10,
                Stream = new StreamQueFalla()
            };

            var result = await controller.Procesar(archivoRoto, null, null);

            var body = LeerRespuesta<object>(result, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo procesar la importación de mapas.", body.Message);
        }

        [Fact]
        public async Task Procesar_NombreArchivoTextoYContentTypeVariable_LleganAlServicio()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(2048);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.SuccessResult(
                    new ImportacionMapaResumenDto { Estado = "Listo" }));
            var controller = Crear(_service);

            foreach (var contentType in new[] { "text/csv; charset=utf-8", "application/octet-stream", "", null! })
            {
                var result = await controller.Procesar(
                    CrearArchivo(contentType: contentType, nombre: "mapa.csv"), null, null);
                var ok = Assert.IsType<OkObjectResult>(result);
                var response = Assert.IsType<GenericResponse<ImportacionMapaResumenDto>>(ok.Value);
                Assert.True(response.Success);
                Assert.Equal("Importación de mapa finalizada correctamente.", response.Message);
                Assert.NotNull(response.Object);
                Assert.Equal("Listo", response.Object!.Estado);
            }

            var textoConNombre = await controller.Procesar(
                null, "lote;rendimiento\nLote 1;8", "  mi_mapa.csv  ");
            var okTexto = Assert.IsType<OkObjectResult>(textoConNombre);
            var responseTexto = Assert.IsType<GenericResponse<ImportacionMapaResumenDto>>(okTexto.Value);
            Assert.True(responseTexto.Success);
            Assert.Equal("Importación de mapa finalizada correctamente.", responseTexto.Message);
            Assert.NotNull(responseTexto.Object);
            Assert.Equal("Listo", responseTexto.Object!.Estado);
            _service.Verify(s => s.ProcesarAsync(
                "mapa.csv", It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Exactly(4));
            _service.Verify(s => s.ProcesarAsync(
                "mi_mapa.csv", It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Procesar_ErroresDeServicio_MapeaStatus()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(1024);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            var controller = Crear(_service);
            var archivo = () => CrearArchivo();

            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.Failure("No existe", "NOT_FOUND"));
            LeerRespuesta<object>(
                await controller.Procesar(archivo(), null, null), StatusCodes.Status404NotFound);

            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.Failure("Error base", "DATABASE_ERROR"));
            LeerRespuesta<object>(
                await controller.Procesar(archivo(), null, null), StatusCodes.Status500InternalServerError);

            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.Failure("", "VALIDATION_ERROR"));
            var body = LeerRespuesta<object>(
                await controller.Procesar(archivo(), null, null), StatusCodes.Status400BadRequest);
            Assert.Contains("No se pudo procesar", body.Message);

            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.SuccessResult(null!));
            LeerRespuesta<object>(
                await controller.Procesar(archivo(), null, null), StatusCodes.Status400BadRequest);
        }

        [Fact]
        public async Task Procesar_Excepciones_Maneja403YRedirectYRoles()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(1024);
            _service.SetupGet(s => s.MaxFilas).Returns(10);
            var controller = Crear(_service);

            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var r500 = await controller.Procesar(CrearArchivo(), null, null);
            var body = LeerRespuesta<object>(r500, StatusCodes.Status500InternalServerError);
            Assert.DoesNotContain("detalle interno", body.Message);

            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("denegado"));
            LeerRespuesta<object>(
                await controller.Procesar(CrearArchivo(), null, null), StatusCodes.Status403Forbidden);

            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedAccessException("no auth"));
            Assert.IsType<RedirectToActionResult>(await controller.Procesar(CrearArchivo(), null, null));

            var operador = Crear(_service, Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Procesar(CrearArchivo(), null, null));
        }
    }
}
