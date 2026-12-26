using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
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
using System.Text;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2DocumentoExtraidoControllerTests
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

        private sealed class StreamQueFalla : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => 0; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new IOException("stream roto");
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        private readonly Mock<IDocumentoExtraidoService> _service = new();

        public Fase2DocumentoExtraidoControllerTests()
        {
            _service.SetupGet(s => s.Habilitado).Returns(true);
            _service.SetupGet(s => s.MaxBytes).Returns(5 * 1024 * 1024);
            _service.SetupGet(s => s.AcceptArchivo).Returns(".pdf,.png,.jpg,.jpeg,.webp,.txt,.csv");
        }

        private DocumentoExtraidoController CrearControlador(Roles? rol = Roles.Administrador, bool autenticado = true, string? rolClaim = null)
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
                var claimRol = rolClaim ?? (rol.HasValue ? ((int)rol.Value).ToString() : null);
                if (claimRol != null) claims.Add(new Claim(ClaimTypes.Role, claimRol));
            }

            var identity = autenticado ? new ClaimsIdentity(claims, "AgroFormAuth") : new ClaimsIdentity(claims);
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(DocumentoExtraidoController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static StubFormFile CrearArchivo(
            byte[]? contenido = null, string nombre = "documento.txt", string contentType = "text/plain")
        {
            contenido ??= Encoding.UTF8.GetBytes("pH: 6,5");
            return new StubFormFile
            {
                FileName = nombre,
                ContentType = contentType,
                Length = contenido.Length,
                Stream = new MemoryStream(contenido)
            };
        }

        private static GenericResponse<T> LeerRespuesta<T>(IActionResult result, int status)
        {
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            return Assert.IsType<GenericResponse<T>>(objectResult.Value);
        }

        private static DocumentoExtraidoDto DocumentoDto(string estado = "Procesado") => new()
        {
            Id = 7,
            NombreArchivo = "doc.txt",
            Estado = estado,
            TipoDocumento = "AnalisisSuelo"
        };

        // ============================================================
        // Index
        // ============================================================

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.Operador)]
        [InlineData(Roles.SuperAdmin)]
        public void Index_RolesPermitidos_DevuelveConfiguracion(Roles rol)
        {
            var controller = CrearControlador(rol);

            var result = controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<DocumentoIAIndexDto>(view.Model);
            Assert.True(vm.Habilitado);
            Assert.Equal(5 * 1024 * 1024, vm.MaxBytes);
            Assert.Equal("5 MB", vm.TamanoMaximoTexto);
            Assert.Equal(".pdf,.png,.jpg,.jpeg,.webp,.txt,.csv", vm.AcceptArchivo);
            Assert.Equal(rol == Roles.Administrador || rol == Roles.SuperAdmin, vm.PuedeConfirmar);
        }

        [Fact]
        public void Index_TamanoChico_FormateaKB_YRechazaNoAutenticado()
        {
            _service.SetupGet(s => s.MaxBytes).Returns(2048);
            var view = Assert.IsType<ViewResult>(CrearControlador().Index());
            var vm = Assert.IsType<DocumentoIAIndexDto>(view.Model);
            Assert.Equal("2 KB", vm.TamanoMaximoTexto);

            Assert.Throws<UnauthorizedAccessException>(() => CrearControlador(autenticado: false).Index());
            Assert.Throws<AccessViolationException>(() => CrearControlador(Roles.Administrador, rolClaim: "NoExiste").Index());
        }

        // ============================================================
        // Listar / Obtener
        // ============================================================

        [Fact]
        public async Task Listar_ExitoYFallos()
        {
            var docs = new List<DocumentoExtraidoDto> { DocumentoDto() };
            _service.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<DocumentoExtraidoDto>>.SuccessResult(docs));
            var controller = CrearControlador(Roles.Operador);

            var ok = Assert.IsType<OkObjectResult>(await controller.Listar());
            var response = Assert.IsType<GenericResponse<DocumentoExtraidoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);

            _service.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<DocumentoExtraidoDto>>.Failure("Error", "VALIDATION_ERROR"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Listar(), StatusCodes.Status400BadRequest);

            _service.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<DocumentoExtraidoDto>>.Failure("Error db", "DATABASE_ERROR"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Listar(), StatusCodes.Status500InternalServerError);

            _service.Setup(s => s.ListarAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var r500 = LeerRespuesta<object>(await CrearControlador().Listar(), StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudieron obtener los documentos.", r500.Message);
            Assert.DoesNotContain("detalle", r500.Message);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CrearControlador(autenticado: false).Listar());
        }

        [Fact]
        public async Task Obtener_ExitoYFallos()
        {
            _service.Setup(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.SuccessResult(DocumentoDto()));
            var ok = Assert.IsType<OkObjectResult>(await CrearControlador().Obtener(7));
            var response = Assert.IsType<GenericResponse<DocumentoExtraidoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(7, response.Object!.Id);

            _service.Setup(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("No encontrado", "NOT_FOUND"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Obtener(7), StatusCodes.Status404NotFound);

            _service.Setup(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("inválido", "VALIDATION_ERROR"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Obtener(7), StatusCodes.Status400BadRequest);

            _service.Setup(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            LeerRespuesta<object>(await CrearControlador().Obtener(7), StatusCodes.Status500InternalServerError);

            _service.Setup(s => s.ObtenerAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearControlador().Obtener(7));
        }

        // ============================================================
        // Subir
        // ============================================================

        [Fact]
        public async Task Subir_ArchivoInvalido_DevuelveBadRequestSinLlamarAlServicio()
        {
            var controller = CrearControlador(Roles.Operador);

            var nulo = LeerRespuesta<DocumentoExtraidoDto>(await controller.Subir(null, null), StatusCodes.Status400BadRequest);
            Assert.Contains("Seleccioná un archivo", nulo.Message);

            var vacio = CrearArchivo(Array.Empty<byte>());
            var rVacio = LeerRespuesta<DocumentoExtraidoDto>(await controller.Subir(vacio, null), StatusCodes.Status400BadRequest);
            Assert.Contains("Seleccioná un archivo", rVacio.Message);

            _service.SetupGet(s => s.MaxBytes).Returns(10);
            var grande = CrearArchivo(new byte[11]);
            var rGrande = LeerRespuesta<DocumentoExtraidoDto>(await controller.Subir(grande, null), StatusCodes.Status400BadRequest);
            Assert.Contains("tamaño máximo", rGrande.Message);

            var streamLargo = new StubFormFile
            {
                FileName = "d.txt",
                ContentType = "text/plain",
                Length = 5,
                Stream = new MemoryStream(new byte[50])
            };
            var rStream = LeerRespuesta<DocumentoExtraidoDto>(await controller.Subir(streamLargo, null), StatusCodes.Status400BadRequest);
            Assert.Contains("tamaño máximo", rStream.Message);
            _service.Verify(s => s.SubirYProcesarAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task Subir_StreamFalla_Devuelve500()
        {
            var controller = CrearControlador();
            var archivo = new StubFormFile
            {
                FileName = "roto.txt",
                ContentType = "text/plain",
                Length = 5,
                Stream = new StreamQueFalla()
            };

            var result = await controller.Subir(archivo, null);

            var response = LeerRespuesta<object>(result, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo subir el documento.", response.Message);
        }

        [Fact]
        public async Task Subir_ExitoProcesadoYErrorYFallosDeServicio()
        {
            _service.Setup(s => s.SubirYProcesarAsync(
                    "documento.txt", "text/plain", It.IsAny<byte[]>(), "auto", It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.SuccessResult(DocumentoDto("Procesado")));
            var ok = Assert.IsType<OkObjectResult>(await CrearControlador(Roles.Operador).Subir(CrearArchivo(), "auto"));
            var response = Assert.IsType<GenericResponse<DocumentoExtraidoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Documento procesado correctamente.", response.Message);

            _service.Setup(s => s.SubirYProcesarAsync(
                    "documento.txt", "text/plain", It.IsAny<byte[]>(), "auto", It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.SuccessResult(DocumentoDto("Error")));
            var errorEstado = Assert.IsType<OkObjectResult>(await CrearControlador().Subir(CrearArchivo(), "auto"));
            var responseError = Assert.IsType<GenericResponse<DocumentoExtraidoDto>>(errorEstado.Value);
            Assert.Equal("El documento se guardó con error de extracción.", responseError.Message);

            _service.Setup(s => s.SubirYProcesarAsync(
                    It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("formato", "FORMATO_NO_SOPORTADO"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Subir(CrearArchivo(), null), StatusCodes.Status400BadRequest);

            _service.Setup(s => s.SubirYProcesarAsync(
                    It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("db", "DATABASE_ERROR"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Subir(CrearArchivo(), null), StatusCodes.Status500InternalServerError);

            _service.Setup(s => s.SubirYProcesarAsync(
                    It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            LeerRespuesta<object>(await CrearControlador().Subir(CrearArchivo(), null), StatusCodes.Status500InternalServerError);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CrearControlador(autenticado: false).Subir(CrearArchivo(), null));
        }

        // ============================================================
        // Procesar / Reintentar / Cancelar
        // ============================================================

        [Fact]
        public async Task Procesar_ExitoYFallos()
        {
            _service.Setup(s => s.ProcesarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.SuccessResult(DocumentoDto()));
            var ok = Assert.IsType<OkObjectResult>(await CrearControlador(Roles.Operador).Procesar(7));
            var response = Assert.IsType<GenericResponse<DocumentoExtraidoDto>>(ok.Value);
            Assert.Equal("Documento procesado correctamente.", response.Message);

            _service.Setup(s => s.ProcesarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("x", "VALIDATION_ERROR"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Procesar(7), StatusCodes.Status400BadRequest);

            _service.Setup(s => s.ProcesarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("x", "NOT_FOUND"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Procesar(7), StatusCodes.Status404NotFound);

            _service.Setup(s => s.ProcesarAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            LeerRespuesta<object>(await CrearControlador().Procesar(7), StatusCodes.Status500InternalServerError);

            _service.Setup(s => s.ProcesarAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearControlador().Procesar(7));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CrearControlador(autenticado: false).Procesar(7));
        }

        [Fact]
        public async Task Reintentar_ExitoYFallos()
        {
            _service.Setup(s => s.ReintentarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.SuccessResult(DocumentoDto()));
            var ok = Assert.IsType<OkObjectResult>(await CrearControlador(Roles.Operador).Reintentar(7));
            var response = Assert.IsType<GenericResponse<DocumentoExtraidoDto>>(ok.Value);
            Assert.Equal("Documento reprocesado correctamente.", response.Message);

            _service.Setup(s => s.ReintentarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("x", "NOT_FOUND"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Reintentar(7), StatusCodes.Status404NotFound);

            _service.Setup(s => s.ReintentarAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            LeerRespuesta<object>(await CrearControlador().Reintentar(7), StatusCodes.Status500InternalServerError);
        }

        [Fact]
        public async Task Cancelar_ExitoYFallos()
        {
            _service.Setup(s => s.CancelarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.SuccessResult(DocumentoDto("Cancelado")));
            var ok = Assert.IsType<OkObjectResult>(await CrearControlador(Roles.Operador).Cancelar(7));
            var response = Assert.IsType<GenericResponse<DocumentoExtraidoDto>>(ok.Value);
            Assert.Equal("Documento cancelado correctamente.", response.Message);

            _service.Setup(s => s.CancelarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("x", "VALIDATION_ERROR"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Cancelar(7), StatusCodes.Status400BadRequest);

            _service.Setup(s => s.CancelarAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoExtraidoDto>.Failure("x", "NOT_FOUND"));
            LeerRespuesta<DocumentoExtraidoDto>(await CrearControlador().Cancelar(7), StatusCodes.Status404NotFound);

            _service.Setup(s => s.CancelarAsync(7, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            LeerRespuesta<object>(await CrearControlador().Cancelar(7), StatusCodes.Status500InternalServerError);
        }

        // ============================================================
        // Confirmar
        // ============================================================

        [Fact]
        public async Task Confirmar_OperadorEsRechazadoYSinAutenticacionEsRechazado()
        {
            await Assert.ThrowsAsync<AccessViolationException>(
                () => CrearControlador(Roles.Operador).Confirmar(7, new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => CrearControlador(autenticado: false).Confirmar(7, new DocumentoBorradorDto()));
        }

        [Theory]
        [InlineData(Roles.Administrador)]
        [InlineData(Roles.SuperAdmin)]
        public async Task Confirmar_RolesAdminYSuperAdmin_DevuelveOk(Roles rol)
        {
            var payload = new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m, IdLote = 1 };
            _service.Setup(s => s.ConfirmarAsync(7, payload, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoConfirmacionDto>.SuccessResult(new DocumentoConfirmacionDto
                {
                    IdDocumento = 7,
                    TipoDocumento = "AnalisisSuelo",
                    Estado = "Confirmado",
                    IdEntidadResultado = 33
                }));
            var controller = CrearControlador(rol);

            var result = await controller.Confirmar(7, payload);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<DocumentoConfirmacionDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Documento confirmado correctamente.", response.Message);
            Assert.Equal(33, response.Object!.IdEntidadResultado);
        }

        [Fact]
        public async Task Confirmar_BorradorNuloYFallosDeServicio()
        {
            var controller = CrearControlador();
            var nulo = LeerRespuesta<DocumentoConfirmacionDto>(await controller.Confirmar(7, null), StatusCodes.Status400BadRequest);
            Assert.Contains("borrador", nulo.Message);

            var payload = new DocumentoBorradorDto { TipoDocumento = "AnalisisSuelo", PH = 6m };

            _service.Setup(s => s.ConfirmarAsync(7, payload, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoConfirmacionDto>.Failure("No encontrado", "NOT_FOUND"));
            LeerRespuesta<DocumentoConfirmacionDto>(await CrearControlador().Confirmar(7, payload), StatusCodes.Status404NotFound);

            _service.Setup(s => s.ConfirmarAsync(7, payload, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoConfirmacionDto>.Failure("inválido", "VALIDATION_ERROR"));
            LeerRespuesta<DocumentoConfirmacionDto>(await CrearControlador().Confirmar(7, payload), StatusCodes.Status400BadRequest);

            _service.Setup(s => s.ConfirmarAsync(7, payload, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<DocumentoConfirmacionDto>.Failure("db", "DATABASE_ERROR"));
            LeerRespuesta<DocumentoConfirmacionDto>(await CrearControlador().Confirmar(7, payload), StatusCodes.Status500InternalServerError);

            _service.Setup(s => s.ConfirmarAsync(7, payload, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var r500 = LeerRespuesta<object>(await CrearControlador().Confirmar(7, payload), StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo confirmar el documento.", r500.Message);

            _service.Setup(s => s.ConfirmarAsync(7, payload, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            await Assert.ThrowsAsync<AccessViolationException>(() => CrearControlador().Confirmar(7, payload));
        }

        [Fact]
        public void Acciones_DeclaranAtributosDeSeguridad()
        {
            var tipo = typeof(DocumentoExtraidoController);
            Assert.NotNull(tipo.GetCustomAttribute<AuthorizeAttribute>());
            foreach (var nombre in new[]
            {
                nameof(DocumentoExtraidoController.Subir),
                nameof(DocumentoExtraidoController.Procesar),
                nameof(DocumentoExtraidoController.Reintentar),
                nameof(DocumentoExtraidoController.Confirmar),
                nameof(DocumentoExtraidoController.Cancelar)
            })
            {
                var metodo = tipo.GetMethod(nombre);
                Assert.NotNull(metodo);
                Assert.NotNull(metodo!.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
            var subir = tipo.GetMethod(nameof(DocumentoExtraidoController.Subir))!;
            Assert.NotNull(subir.GetCustomAttribute<RequestSizeLimitAttribute>());
        }
    }
}
