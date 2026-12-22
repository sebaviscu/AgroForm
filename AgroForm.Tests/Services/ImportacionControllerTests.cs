using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ImportacionControllerTests
    {
        private sealed class StubFormFile : IFormFile
        {
            public string ContentType { get; set; } = "text/csv";
            public string ContentDisposition { get; set; } = string.Empty;
            public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
            public long Length { get; set; }
            public string Name { get; set; } = "archivo";
            public string FileName { get; set; } = "archivo.csv";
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

        private static Mock<IImportacionService> CrearMockServicio(int maxBytes = 2097152, int maxFilas = 500)
        {
            var mock = new Mock<IImportacionService>(MockBehavior.Strict);
            mock.SetupGet(s => s.MaxBytes).Returns(maxBytes);
            mock.SetupGet(s => s.MaxFilas).Returns(maxFilas);
            return mock;
        }

        private static ImportacionController CrearControlador(
            Mock<IImportacionService>? servicio = null,
            Roles? rol = Roles.Administrador,
            bool autenticado = true,
            string? rolClaim = null)
        {
            servicio ??= CrearMockServicio();
            var controller = new ImportacionController(
                Mock.Of<ILogger<ImportacionController>>(),
                servicio.Object);

            Configurar(controller, rol, autenticado, rolClaim);
            return controller;
        }

        private static void Configurar(
            ImportacionController controller,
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

                var claimRol = rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : null);
                if (claimRol != null)
                    claims.Add(new Claim(ClaimTypes.Role, claimRol));
            }

            var identidad = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identidad)
            };

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ImportacionController),
                    ActionName = "Test"
                }
            };
        }

        private static StubFormFile CrearArchivo(
            byte[]? contenido = null,
            string nombre = "archivo.csv",
            string contentType = "text/csv")
        {
            contenido ??= Encoding.UTF8.GetBytes("Campo,Lote\nCampo A,Lote 1");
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

        // ============================================================
        // Autorización
        // ============================================================

        [Fact]
        public void Index_ConAdministrador_DevuelveVM()
        {
            var controller = CrearControlador(CrearMockServicio(2097152, 500), Roles.Administrador);

            var result = controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ImportacionVM>(view.Model);
            Assert.Equal(2097152, vm.MaxBytes);
            Assert.Equal(500, vm.MaxFilas);
            Assert.Equal("2 MB", vm.TamanoMaximoTexto);
            Assert.Contains(".csv", vm.AcceptArchivo);
            Assert.Contains(".xlsx", vm.AcceptArchivo);
            Assert.Contains(".geojson", vm.AcceptArchivo);
        }

        [Fact]
        public void Index_ConTamanoChico_FormateaKB()
        {
            var controller = CrearControlador(CrearMockServicio(2048, 10), Roles.SuperAdmin);

            var result = controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ImportacionVM>(view.Model);
            Assert.Equal("2 KB", vm.TamanoMaximoTexto);
        }

        [Fact]
        public void Index_ConRolOperador_EsRechazado()
        {
            var controller = CrearControlador(CrearMockServicio(), Roles.Operador);

            Assert.Throws<AccessViolationException>(() => controller.Index());
        }

        [Fact]
        public void Index_SinAutenticacion_EsRechazado()
        {
            var controller = CrearControlador(CrearMockServicio(), Roles.Administrador, autenticado: false);

            Assert.Throws<UnauthorizedAccessException>(() => controller.Index());
        }

        [Fact]
        public void Index_SinRolValido_EsRechazado()
        {
            var sinRol = CrearControlador(CrearMockServicio(), null, autenticado: true, rolClaim: null);
            Assert.Throws<AccessViolationException>(() => sinRol.Index());

            var rolInvalido = CrearControlador(CrearMockServicio(), null, autenticado: true, rolClaim: "NoExiste");
            Assert.Throws<AccessViolationException>(() => rolInvalido.Index());
        }

        [Fact]
        public void Index_ConUsuarioSinNombreOSinIdentidad_SeComportaSegunCorresponde()
        {
            var mock = CrearMockServicio();
            var controller = new ImportacionController(Mock.Of<ILogger<ImportacionController>>(), mock.Object);
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1"),
                new Claim("Moneda", "1")
            };
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ImportacionController),
                    ActionName = "Test"
                }
            };

            Assert.IsType<ViewResult>(controller.Index());

            var contextoUsuarioNulo = new Mock<HttpContext>();
            contextoUsuarioNulo
                .SetupGet(h => h.User)
                .Returns((ClaimsPrincipal)null!);
            var sinUsuario = new ImportacionController(Mock.Of<ILogger<ImportacionController>>(), mock.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = contextoUsuarioNulo.Object,
                    ActionDescriptor = new ControllerActionDescriptor
                    {
                        ControllerName = nameof(ImportacionController),
                        ActionName = "Test"
                    }
                }
            };
            Assert.Throws<UnauthorizedAccessException>(() => sinUsuario.Index());

            var sinIdentidad = new ImportacionController(Mock.Of<ILogger<ImportacionController>>(), mock.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal() },
                    ActionDescriptor = new ControllerActionDescriptor
                    {
                        ControllerName = nameof(ImportacionController),
                        ActionName = "Test"
                    }
                }
            };
            Assert.Throws<UnauthorizedAccessException>(() => sinIdentidad.Index());
        }

        [Fact]
        public async Task Acciones_ConOperador_SonRechazadas()
        {
            var controller = CrearControlador(CrearMockServicio(), Roles.Operador);

            Assert.Throws<AccessViolationException>(() => controller.DescargarPlantilla());
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Previsualizar(CrearArchivo(), null));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Confirmar(CrearArchivo(), null));
        }

        [Fact]
        public void DescargarPlantilla_ConAdministrador_DevuelveCsvConBom()
        {
            var controller = CrearControlador(CrearMockServicio(), Roles.Administrador);

            var result = controller.DescargarPlantilla();

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("text/csv; charset=utf-8", file.ContentType);
            Assert.Equal("plantilla_importacion_campos_lotes.csv", file.FileDownloadName);
            Assert.True(file.FileContents.Length > 3);
            Assert.Equal(0xEF, file.FileContents[0]);
            Assert.Equal(0xBB, file.FileContents[1]);
            Assert.Equal(0xBF, file.FileContents[2]);
            var texto = Encoding.UTF8.GetString(file.FileContents, 3, file.FileContents.Length - 3);
            Assert.StartsWith("Campo;Lote;Superficie (Ha);Latitud;Longitud;Ubicacion", texto);
            Assert.Contains("Campo Norte;Lote 1", texto);
        }

        [Fact]
        public void Acciones_DeclaranVerboPostAntiforgeryYLimite()
        {
            var tipo = typeof(ImportacionController);
            Assert.NotNull(tipo.GetCustomAttribute<AuthorizeAttribute>());

            foreach (var nombre in new[] { nameof(ImportacionController.Previsualizar), nameof(ImportacionController.Confirmar) })
            {
                var metodo = tipo.GetMethod(nombre);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<RequestSizeLimitAttribute>());
            }
        }

        // ============================================================
        // Previsualizar
        // ============================================================

        [Fact]
        public async Task Previsualizar_SinArchivoOArchivoVacio_DevuelveBadRequest()
        {
            var controller = CrearControlador(CrearMockServicio());

            var nulo = await controller.Previsualizar(null, null);
            var respuestaNulo = LeerRespuesta<ImportacionPreviewDto>(nulo, StatusCodes.Status400BadRequest);
            Assert.False(respuestaNulo.Success);
            Assert.Contains("Seleccioná un archivo", respuestaNulo.Message);

            var vacio = CrearArchivo(Array.Empty<byte>());
            var rVacio = await controller.Previsualizar(vacio, null);
            var respuestaVacio = LeerRespuesta<ImportacionPreviewDto>(rVacio, StatusCodes.Status400BadRequest);
            Assert.False(respuestaVacio.Success);
            Assert.Contains("Seleccioná un archivo", respuestaVacio.Message);
        }

        [Fact]
        public async Task Previsualizar_TamanoMayorAlMaximo_DevuelveBadRequest()
        {
            var controller = CrearControlador(CrearMockServicio(maxBytes: 1024));
            var archivo = CrearArchivo(new byte[1025]);

            var result = await controller.Previsualizar(archivo, null);

            var respuesta = LeerRespuesta<ImportacionPreviewDto>(result, StatusCodes.Status400BadRequest);
            Assert.False(respuesta.Success);
            Assert.Contains("tamaño máximo permitido", respuesta.Message);
        }

        [Fact]
        public async Task Previsualizar_StreamMayorAlTamanoDeclarado_DevuelveBadRequest()
        {
            var controller = CrearControlador(CrearMockServicio(maxBytes: 1024));
            var archivo = new StubFormFile
            {
                FileName = "grande.csv",
                ContentType = "text/csv",
                Length = 10,
                Stream = new MemoryStream(new byte[2000])
            };

            var result = await controller.Previsualizar(archivo, null);

            var respuesta = LeerRespuesta<ImportacionPreviewDto>(result, StatusCodes.Status400BadRequest);
            Assert.Contains("tamaño máximo permitido", respuesta.Message);
        }

        [Fact]
        public async Task Previsualizar_ExtensionMimeInvalidos_DevuelveBadRequest()
        {
            var controller = CrearControlador(CrearMockServicio());

            var pdf = await controller.Previsualizar(CrearArchivo(nombre: "archivo.pdf"), null);
            var rPdf = LeerRespuesta<ImportacionPreviewDto>(pdf, StatusCodes.Status400BadRequest);
            Assert.Contains("Formato no soportado", rPdf.Message);

            var sinExtension = await controller.Previsualizar(CrearArchivo(nombre: "archivo"), null);
            var rSin = LeerRespuesta<ImportacionPreviewDto>(sinExtension, StatusCodes.Status400BadRequest);
            Assert.Contains("Formato no soportado", rSin.Message);

            var archivoSinNombre = CrearArchivo();
            archivoSinNombre.FileName = null!;
            var sinFileName = await controller.Previsualizar(archivoSinNombre, null);
            var rSinFileName = LeerRespuesta<ImportacionPreviewDto>(sinFileName, StatusCodes.Status400BadRequest);
            Assert.Contains("Formato no soportado", rSinFileName.Message);

            var mimeInvalido = await controller.Previsualizar(
                CrearArchivo(contentType: "image/png"), null);
            var rMime = LeerRespuesta<ImportacionPreviewDto>(mimeInvalido, StatusCodes.Status400BadRequest);
            Assert.Contains("tipo de archivo no es válido", rMime.Message);
        }

        [Fact]
        public async Task Previsualizar_MimesPermitidosYContentTypeVacio_LLegaAlServicio()
        {
            var preview = new ImportacionPreviewDto
            {
                Formato = "CSV",
                TotalFilas = 1,
                FilasValidas = 1
            };

            foreach (var contentType in new[] { "text/csv; charset=utf-8", "application/octet-stream", "", null! })
            {
                var mock = CrearMockServicio();
                mock.Setup(s => s.PrevisualizarAsync(
                        It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(OperationResult<ImportacionPreviewDto>.SuccessResult(preview));

                var controller = CrearControlador(mock);
                var archivo = CrearArchivo(contentType: contentType);

                var result = await controller.Previsualizar(archivo, "Campo Default");

                var okResult = Assert.IsType<OkObjectResult>(result);
                var respuesta = Assert.IsType<GenericResponse<ImportacionPreviewDto>>(okResult.Value);
                Assert.True(respuesta.Success);
                Assert.Same(preview, respuesta.Object);
                Assert.Equal("Archivo analizado correctamente.", respuesta.Message);
                mock.Verify(s => s.PrevisualizarAsync(
                    "archivo.csv",
                    It.Is<byte[]>(b => b.Length > 0),
                    "Campo Default",
                    It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Fact]
        public async Task Previsualizar_ServicioFalla_DevuelveBadRequest()
        {
            var mock = CrearMockServicio();
            mock.Setup(s => s.PrevisualizarAsync(
                    It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionPreviewDto>.Failure("Archivo inválido", "FORMATO_INVALIDO"));

            var controller = CrearControlador(mock);

            var result = await controller.Previsualizar(CrearArchivo(), null);

            var respuesta = LeerRespuesta<ImportacionPreviewDto>(result, StatusCodes.Status400BadRequest);
            Assert.False(respuesta.Success);
            Assert.Equal("Archivo inválido", respuesta.Message);
        }

        [Fact]
        public async Task Previsualizar_Excepciones_ManejaRedirect403Y500()
        {
            var mockInesperado = CrearMockServicio();
            mockInesperado.Setup(s => s.PrevisualizarAsync(
                    It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var controller = CrearControlador(mockInesperado);
            var result = await controller.Previsualizar(CrearArchivo(), null);
            var respuesta = LeerRespuesta<object>(result, StatusCodes.Status500InternalServerError);
            Assert.False(respuesta.Success);
            Assert.Equal("No se pudo analizar el archivo.", respuesta.Message);
            Assert.DoesNotContain("detalle interno", respuesta.Message);

            var mock403 = CrearMockServicio();
            mock403.Setup(s => s.PrevisualizarAsync(
                    It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permisos"));
            var controller403 = CrearControlador(mock403);
            var r403 = await controller403.Previsualizar(CrearArchivo(), null);
            LeerRespuesta<object>(r403, StatusCodes.Status403Forbidden);

            var mockRedirect = CrearMockServicio();
            mockRedirect.Setup(s => s.PrevisualizarAsync(
                    It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedAccessException("no auth"));
            var controllerRedirect = CrearControlador(mockRedirect);
            var rRedirect = await controllerRedirect.Previsualizar(CrearArchivo(), null);
            Assert.IsType<RedirectToActionResult>(rRedirect);
        }

        [Fact]
        public async Task Previsualizar_StreamQueFalla_Devuelve500()
        {
            var controller = CrearControlador(CrearMockServicio());
            var archivo = new StubFormFile
            {
                FileName = "roto.csv",
                ContentType = "text/csv",
                Length = 10,
                Stream = new StreamQueFalla()
            };

            var result = await controller.Previsualizar(archivo, null);

            var respuesta = LeerRespuesta<object>(result, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo analizar el archivo.", respuesta.Message);
        }

        // ============================================================
        // Confirmar
        // ============================================================

        [Fact]
        public async Task Confirmar_ArchivoInvalido_ServicioFallaYServicioOk()
        {
            var resumen = new ImportacionResumenDto
            {
                Formato = "CSV",
                TotalFilas = 1,
                CamposCreados = 1,
                LotesCreados = 1
            };

            var controllerVacio = CrearControlador(CrearMockServicio());
            var nulo = await controllerVacio.Confirmar(null, null);
            LeerRespuesta<ImportacionResumenDto>(nulo, StatusCodes.Status400BadRequest);

            var mockFallo = CrearMockServicio();
            mockFallo.Setup(s => s.ConfirmarAsync(
                    It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionResumenDto>.Failure("No se pudo", "DATABASE_ERROR"));
            var controllerFallo = CrearControlador(mockFallo);
            var fallo = await controllerFallo.Confirmar(CrearArchivo(), null);
            var respuestaFallo = LeerRespuesta<ImportacionResumenDto>(fallo, StatusCodes.Status400BadRequest);
            Assert.Equal("No se pudo", respuestaFallo.Message);

            var mock = CrearMockServicio();
            mock.Setup(s => s.ConfirmarAsync(
                    It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionResumenDto>.SuccessResult(resumen));
            var controller = CrearControlador(mock);
            var ok = await controller.Confirmar(CrearArchivo(), "Campo X");
            var okResult = Assert.IsType<OkObjectResult>(ok);
            var respuestaOk = Assert.IsType<GenericResponse<ImportacionResumenDto>>(okResult.Value);
            Assert.True(respuestaOk.Success);
            Assert.Same(resumen, respuestaOk.Object);
            Assert.Equal("Importación finalizada correctamente.", respuestaOk.Message);
            mock.Verify(s => s.ConfirmarAsync(
                "archivo.csv",
                It.IsAny<byte[]>(),
                "Campo X",
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Confirmar_ExcepcionInesperada_Devuelve500()
        {
            var mock = CrearMockServicio();
            mock.Setup(s => s.ConfirmarAsync(
                    It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var controller = CrearControlador(mock);

            var result = await controller.Confirmar(CrearArchivo(), null);

            var respuesta = LeerRespuesta<object>(result, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo importar el archivo.", respuesta.Message);
            Assert.DoesNotContain("detalle", respuesta.Message);
        }

        [Fact]
        public async Task Confirmar_MimeInvalidoYExtensionInvalida_DevuelveBadRequest()
        {
            var controller = CrearControlador(CrearMockServicio());

            var mime = await controller.Confirmar(CrearArchivo(contentType: "application/pdf"), null);
            var rMime = LeerRespuesta<ImportacionResumenDto>(mime, StatusCodes.Status400BadRequest);
            Assert.Contains("tipo de archivo no es válido", rMime.Message);

            var extension = await controller.Confirmar(CrearArchivo(nombre: "x.exe"), null);
            var rExt = LeerRespuesta<ImportacionResumenDto>(extension, StatusCodes.Status400BadRequest);
            Assert.Contains("Formato no soportado", rExt.Message);
        }
    }
}
