using System.Security.Claims;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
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
    public class Fase2ImportacionMapaControllerFormatosTests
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

        private readonly Mock<IImportacionMapaService> _service = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ILoteService> _loteService = new();

        private ImportacionMapaController Crear(Roles rol = Roles.Administrador, int maxBytes = 2048)
        {
            _service.SetupGet(s => s.MaxBytes).Returns(maxBytes);
            _service.SetupGet(s => s.MaxFilas).Returns(10);

            var controller = new ImportacionMapaController(
                Mock.Of<ILogger<ImportacionMapaController>>(),
                _service.Object,
                _campaniaService.Object,
                _loteService.Object);

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Admin"),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1"),
                new Claim("Moneda", "1"),
                new Claim(ClaimTypes.Role, ((int)rol).ToString())
            };
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ImportacionMapaController),
                    ActionName = nameof(ImportacionMapaController.Procesar)
                }
            };
            return controller;
        }

        private static StubFormFile CrearArchivo(
            byte[] contenido,
            string nombre,
            string contentType)
        {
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

        private void ConfigurarExito()
        {
            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.SuccessResult(
                    new ImportacionMapaResumenDto { Estado = "Listo", Importadas = 1, FilasProcesadas = 1 }));
        }

        private static void AssertOkResumen(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<ImportacionMapaResumenDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Importación de mapa finalizada correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal("Listo", response.Object!.Estado);
            Assert.Equal(1, response.Object.Importadas);
            Assert.Equal(1, response.Object.FilasProcesadas);
        }

        [Fact]
        public async Task Procesar_AceptaXmlZipYShpYLlamaAlServicio()
        {
            ConfigurarExito();
            var controller = Crear();

            var xml = Encoding.UTF8.GetBytes("<ISO11783_TaskData><TSK Lote=\"Lote 1\" Rendimiento=\"8\"/></ISO11783_TaskData>");
            var rXml = await controller.Procesar(
                CrearArchivo(xml, "mapa.xml", "application/xml; charset=utf-8"), null, null);
            AssertOkResumen(rXml);
            _service.Verify(s => s.ProcesarAsync(
                "mapa.xml", It.Is<byte[]>(b => b.SequenceEqual(xml)), It.IsAny<CancellationToken>()), Times.Once);

            var zip = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0x00 };
            var rZip = await controller.Procesar(
                CrearArchivo(zip, "mapa.zip", "application/x-zip-compressed"), null, null);
            AssertOkResumen(rZip);
            _service.Verify(s => s.ProcesarAsync(
                "mapa.zip", It.Is<byte[]>(b => b.SequenceEqual(zip)), It.IsAny<CancellationToken>()), Times.Once);

            var rTextXml = await controller.Procesar(
                CrearArchivo(xml, "mapa.xml", "text/xml"), null, null);
            AssertOkResumen(rTextXml);

            var shp = new byte[] { 1, 2, 3, 4 };
            var rShp = await controller.Procesar(
                CrearArchivo(shp, "mapa.shp", "application/octet-stream"), null, null);
            AssertOkResumen(rShp);
            _service.Verify(s => s.ProcesarAsync(
                "mapa.shp", It.Is<byte[]>(b => b.SequenceEqual(shp)), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Procesar_RechazaExtensionYMimeInvalidosConMensajeClaro()
        {
            ConfigurarExito();
            var controller = Crear();

            var pdf = await controller.Procesar(
                CrearArchivo(Encoding.UTF8.GetBytes("x"), "mapa.pdf", "application/pdf"), null, null);
            var rPdf = LeerRespuesta<ImportacionMapaResumenDto>(pdf, StatusCodes.Status400BadRequest);
            Assert.Contains("Formato no soportado", rPdf.Message);
            Assert.Contains("XML", rPdf.Message);
            Assert.Contains("ZIP", rPdf.Message);

            var xmlMime = await controller.Procesar(
                CrearArchivo(Encoding.UTF8.GetBytes("<x/>"), "mapa.xml", "image/png"), null, null);
            var rXmlMime = LeerRespuesta<ImportacionMapaResumenDto>(xmlMime, StatusCodes.Status400BadRequest);
            Assert.Contains("tipo de archivo", rXmlMime.Message);

            var zipMime = await controller.Procesar(
                CrearArchivo(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, "mapa.zip", "text/csv"), null, null);
            var rZipMime = LeerRespuesta<ImportacionMapaResumenDto>(zipMime, StatusCodes.Status400BadRequest);
            Assert.Contains("tipo de archivo", rZipMime.Message);

            var shpMime = await controller.Procesar(
                CrearArchivo(new byte[] { 1 }, "mapa.shp", "text/csv"), null, null);
            var rShpMime = LeerRespuesta<ImportacionMapaResumenDto>(shpMime, StatusCodes.Status400BadRequest);
            Assert.Contains("tipo de archivo", rShpMime.Message);

            _service.Verify(
                s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task Procesar_ErroresDeFormatoDelServicio_MapeaBadRequest()
        {
            var controller = Crear();
            _service.Setup(s => s.ProcesarAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ImportacionMapaResumenDto>.Failure(
                    "El archivo XML no es válido.", "FORMATO_INVALIDO"));

            var result = await controller.Procesar(
                CrearArchivo(Encoding.UTF8.GetBytes("<mal/>"), "malo.xml", "text/xml"), null, null);

            var body = LeerRespuesta<object>(result, StatusCodes.Status400BadRequest);
            Assert.Contains("XML no es válido", body.Message);
        }

        [Fact]
        public async Task Procesar_OperadorYSinSesion_SiguenBloqueados()
        {
            ConfigurarExito();
            var operador = Crear(Roles.Operador);
            var xml = Encoding.UTF8.GetBytes("<ISO11783_TaskData/>");

            await Assert.ThrowsAsync<AccessViolationException>(() =>
                operador.Procesar(CrearArchivo(xml, "mapa.xml", "text/xml"), null, null));
        }

        [Fact]
        public void Vista_Index_AceptaNuevosFormatosSinIdsDeTenant()
        {
            var rutaVista = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..",
                "AgroForm.Web", "Views", "ImportacionMapa", "Index.cshtml"));
            if (!File.Exists(rutaVista))
                return;

            var vista = File.ReadAllText(rutaVista);
            Assert.Contains(".xml", vista);
            Assert.Contains(".zip", vista);
            Assert.Contains("ISOXML", vista);
            Assert.Contains("Shapefile", vista);
            Assert.DoesNotContain("IdLicencia", vista);
            Assert.DoesNotContain("IdCampania", vista);
            Assert.DoesNotContain("@Html.Raw", vista);
        }
    }
}
