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
    public class Fase2ExportContableControllerTests
    {
        private readonly Mock<IExportContableService> _exportService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<ILoteService> _loteService = new();

        private ExportContableController Crear(
            Roles? rol = Roles.Administrador,
            bool autenticado = true,
            string? rolClaim = null)
        {
            var controller = new ExportContableController(
                Mock.Of<ILogger<ExportContableController>>(),
                _exportService.Object,
                _campaniaService.Object,
                _campoService.Object,
                _loteService.Object);
            Configurar(controller, rol, autenticado, rolClaim);
            return controller;
        }

        private static void Configurar(
            ExportContableController controller,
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
                    ControllerName = nameof(ExportContableController),
                    ActionName = "Test"
                }
            };
        }

        private void ConfigurarCatalogos()
        {
            _campaniaService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Campania>>.SuccessResult(new List<Campania>
                {
                    new() { Id = 1, Nombre = "2025/26" },
                    new() { Id = 2, Nombre = "2026/27" }
                }));
            _campoService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 2, Nombre = "Campo Sur" },
                    new() { Id = 1, Nombre = "Campo Norte" }
                }));
            _loteService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Lote>>.SuccessResult(new List<Lote>
                {
                    new() { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdCampania = 1 },
                    new() { Id = 2, Nombre = "Lote 2", IdCampo = 2, IdCampania = 2 }
                }));
        }

        private static GenericResponse<T> LeerRespuesta<T>(IActionResult result, int statusEsperado)
        {
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(statusEsperado, objectResult.StatusCode);
            return Assert.IsType<GenericResponse<T>>(objectResult.Value);
        }

        [Fact]
        public void Atributos_SeguridadRutaYVerbos()
        {
            var tipo = typeof(ExportContableController);
            var authorize = Assert.Single(tipo.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());
            Assert.Equal("AgroFormAuth", authorize.AuthenticationSchemes);
            var route = Assert.Single(tipo.GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>());
            Assert.Equal("[controller]/[action]", route.Template);

            var index = tipo.GetMethod(nameof(ExportContableController.Index))!;
            Assert.NotNull(index.GetCustomAttribute<HttpGetAttribute>());

            var descargar = tipo.GetMethod(nameof(ExportContableController.Descargar))!;
            Assert.NotNull(descargar.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(descargar.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());

            foreach (var nombre in new[]
                     {
                         nameof(ExportContableController.DescargarXlsx),
                         nameof(ExportContableController.DescargarPdf)
                     })
            {
                var metodo = tipo.GetMethod(nombre)!;
                Assert.NotNull(metodo.GetCustomAttribute<HttpPostAttribute>());
                Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
            }
        }

        [Fact]
        public async Task Index_ConAdministrador_DevuelveCatalogosOrdenados()
        {
            ConfigurarCatalogos();
            var controller = Crear();

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ExportContableIndexDto>(view.Model);
            Assert.Equal(new[] { 2, 1 }, vm.Campanias.Select(c => c.Id).ToArray());
            Assert.Equal(new[] { 1, 2 }, vm.Campos.Select(c => c.Id).ToArray());
            Assert.Equal(2, vm.Lotes.Count);
            Assert.Equal(1, vm.Lotes[0].Id);
            Assert.Equal(1, vm.Lotes[0].IdCampo);
            Assert.Equal(2, vm.Lotes[1].IdCampania);
        }

        [Fact]
        public async Task Index_ServiciosConError_UiExcepcionYRoles()
        {
            _campaniaService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Campania>>.Failure("error", "DB"));
            _campoService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Campo>>.Failure("error", "DB"));
            _loteService.Setup(s => s.GetAllAsync()).ReturnsAsync(
                OperationResult<List<Lote>>.Failure("error", "DB"));
            var controller = Crear();

            var view = Assert.IsType<ViewResult>(await controller.Index());
            var vm = Assert.IsType<ExportContableIndexDto>(view.Model);
            Assert.Empty(vm.Campanias);
            Assert.Empty(vm.Campos);
            Assert.Empty(vm.Lotes);

            var falla = new Mock<ICampaniaService>();
            falla.Setup(s => s.GetAllAsync()).ThrowsAsync(new InvalidOperationException("boom"));
            var controllerFalla = new ExportContableController(
                Mock.Of<ILogger<ExportContableController>>(),
                _exportService.Object,
                falla.Object,
                _campoService.Object,
                _loteService.Object);
            Configurar(controllerFalla, Roles.Administrador);
            var viewFalla = Assert.IsType<ViewResult>(await controllerFalla.Index());
            Assert.IsType<ExportContableIndexDto>(viewFalla.Model);

            var operador = Crear(Roles.Operador);
            await Assert.ThrowsAsync<AccessViolationException>(() => operador.Index());

            var sinAuth = Crear(Roles.Administrador, autenticado: false);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => sinAuth.Index());

            var sinRol = Crear(rol: null, autenticado: true, rolClaim: null);
            await Assert.ThrowsAsync<AccessViolationException>(() => sinRol.Index());
        }

        [Fact]
        public async Task Index_ConContador_PermiteAcceder()
        {
            ConfigurarCatalogos();
            var controller = Crear(Roles.Contador);

            var result = await controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<ExportContableIndexDto>(view.Model);
            Assert.Equal(2, vm.Campanias.Count);
            Assert.Equal(2, vm.Campos.Count);
            Assert.Equal(2, vm.Lotes.Count);
        }

        [Fact]
        public async Task Descargar_ConContador_PermiteCsvXlsxYPdf()
        {
            var archivo = new ExportContableArchivoDto
            {
                Contenido = new byte[] { 1, 2, 3 },
                NombreArchivo = "exportacion",
                ContentType = "application/octet-stream"
            };
            _exportService.Setup(s => s.GenerarCsvAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(archivo));
            _exportService.Setup(s => s.GenerarXlsxAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(archivo));
            _exportService.Setup(s => s.GenerarPdfAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(archivo));
            var controller = Crear(Roles.Contador);

            Assert.IsType<FileContentResult>(await controller.Descargar(1));
            Assert.IsType<FileContentResult>(await controller.DescargarXlsx(1));
            Assert.IsType<FileContentResult>(await controller.DescargarPdf(1));
        }

        [Fact]
        public async Task Descargar_Exito_DevuelveArchivoConNosniff()
        {
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("GASTOS\r\n")).ToArray();
            _exportService.Setup(s => s.GenerarCsvAsync(1, 2, 3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
                {
                    Contenido = bytes,
                    NombreArchivo = "exportacion.csv",
                    ContentType = "text/csv; charset=utf-8"
                }));
            var controller = Crear();

            var result = await controller.Descargar(1, 2, 3);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("text/csv; charset=utf-8", file.ContentType);
            Assert.Equal("exportacion.csv", file.FileDownloadName);
            Assert.Equal(bytes, file.FileContents);
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task Descargar_ContentTypeVacio_UsaDefault()
        {
            _exportService.Setup(s => s.GenerarCsvAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
                {
                    Contenido = new byte[] { 1 },
                    NombreArchivo = "x.csv",
                    ContentType = ""
                }));
            var controller = Crear();

            var result = await controller.Descargar(1);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("text/csv; charset=utf-8", file.ContentType);
        }

        [Fact]
        public async Task Descargar_ErroresDeServicio_MapeaStatus()
        {
            var controller = Crear();

            _exportService.Setup(s => s.GenerarCsvAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.Failure("No existe", "NOT_FOUND"));
            var r404 = await controller.Descargar(1);
            var body404 = LeerRespuesta<object>(r404, StatusCodes.Status404NotFound);
            Assert.Equal("No existe", body404.Message);

            _exportService.Setup(s => s.GenerarCsvAsync(2, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.Failure("Validación", "VALIDATION_ERROR"));
            LeerRespuesta<object>(await controller.Descargar(2), StatusCodes.Status400BadRequest);

            _exportService.Setup(s => s.GenerarCsvAsync(3, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.Failure("Sin licencia", "NO_LICENSE"));
            LeerRespuesta<object>(await controller.Descargar(3), StatusCodes.Status400BadRequest);

            _exportService.Setup(s => s.GenerarCsvAsync(4, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.Failure("", "DATABASE_ERROR"));
            var r500 = await controller.Descargar(4);
            var body500 = LeerRespuesta<object>(r500, StatusCodes.Status500InternalServerError);
            Assert.Contains("No se pudo generar", body500.Message);

            _exportService.Setup(s => s.GenerarCsvAsync(5, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(null!));
            LeerRespuesta<object>(await controller.Descargar(5), StatusCodes.Status500InternalServerError);
        }

        [Fact]
        public async Task Descargar_Excepciones_Maneja500403YRedirect()
        {
            var controller = Crear();

            _exportService.Setup(s => s.GenerarCsvAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var r500 = await controller.Descargar(1);
            var body = LeerRespuesta<object>(r500, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo generar la exportación contable.", body.Message);
            Assert.DoesNotContain("detalle interno", body.Message);

            _exportService.Setup(s => s.GenerarCsvAsync(2, null, null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permisos"));
            LeerRespuesta<object>(await controller.Descargar(2), StatusCodes.Status403Forbidden);

            _exportService.Setup(s => s.GenerarCsvAsync(3, null, null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new UnauthorizedAccessException("no auth"));
            var redirect = await controller.Descargar(3);
            Assert.IsType<RedirectToActionResult>(redirect);
        }

        [Fact]
        public async Task Descargar_ConOperador_EsRechazadoSinLlamarAlServicio()
        {
            var controller = Crear(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Descargar(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.DescargarXlsx(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.DescargarPdf(1));

            _exportService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task DescargarXlsx_Exito_DevuelveArchivoConNosniffYNoStore()
        {
            var bytes = new byte[] { 0x50, 0x4B, 0x03, 0x04 };
            _exportService.Setup(s => s.GenerarXlsxAsync(1, 2, 3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
                {
                    Contenido = bytes,
                    NombreArchivo = "exportacion.xlsx",
                    ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                }));
            var controller = Crear();

            var result = await controller.DescargarXlsx(1, 2, 3);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);
            Assert.Equal("exportacion.xlsx", file.FileDownloadName);
            Assert.Equal(bytes, file.FileContents);
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task DescargarPdf_Exito_DevuelveArchivoConNosniffYNoStore()
        {
            var bytes = Encoding.ASCII.GetBytes("%PDF-1.7");
            _exportService.Setup(s => s.GenerarPdfAsync(1, 2, 3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
                {
                    Contenido = bytes,
                    NombreArchivo = "exportacion.pdf",
                    ContentType = "application/pdf"
                }));
            var controller = Crear();

            var result = await controller.DescargarPdf(1, 2, 3);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("application/pdf", file.ContentType);
            Assert.Equal("exportacion.pdf", file.FileDownloadName);
            Assert.Equal(bytes, file.FileContents);
            Assert.Equal("nosniff", controller.Response.Headers["X-Content-Type-Options"].ToString());
            Assert.Equal("no-store", controller.Response.Headers["Cache-Control"].ToString());
        }

        [Fact]
        public async Task DescargarXlsxYPdf_ContentTypeVacio_UsaDefaults()
        {
            _exportService.Setup(s => s.GenerarXlsxAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
                {
                    Contenido = new byte[] { 1 },
                    NombreArchivo = "x.xlsx",
                    ContentType = ""
                }));
            _exportService.Setup(s => s.GenerarPdfAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(new ExportContableArchivoDto
                {
                    Contenido = new byte[] { 2 },
                    NombreArchivo = "x.pdf",
                    ContentType = "   "
                }));
            var controller = Crear();

            var xlsx = Assert.IsType<FileContentResult>(await controller.DescargarXlsx(1));
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.ContentType);
            var pdf = Assert.IsType<FileContentResult>(await controller.DescargarPdf(1));
            Assert.Equal("application/pdf", pdf.ContentType);
        }

        [Fact]
        public async Task DescargarXlsxYPdf_ErroresDeServicioYMapeoDeExcepciones()
        {
            var controller = Crear();
            _exportService.Setup(s => s.GenerarXlsxAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.Failure("No existe", "NOT_FOUND"));
            _exportService.Setup(s => s.GenerarPdfAsync(1, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.Failure("Validación", "VALIDATION_ERROR"));

            LeerRespuesta<object>(await controller.DescargarXlsx(1), StatusCodes.Status404NotFound);
            LeerRespuesta<object>(await controller.DescargarPdf(1), StatusCodes.Status400BadRequest);

            _exportService.Setup(s => s.GenerarXlsxAsync(2, null, null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            _exportService.Setup(s => s.GenerarPdfAsync(2, null, null, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new AccessViolationException("sin permisos"));
            _exportService.Setup(s => s.GenerarXlsxAsync(3, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ExportContableArchivoDto>.SuccessResult(null!));

            var r500 = await controller.DescargarXlsx(2);
            var body = LeerRespuesta<object>(r500, StatusCodes.Status500InternalServerError);
            Assert.Equal("No se pudo generar la exportación contable.", body.Message);
            Assert.DoesNotContain("detalle interno", body.Message);
            LeerRespuesta<object>(await controller.DescargarPdf(2), StatusCodes.Status403Forbidden);
            LeerRespuesta<object>(await controller.DescargarXlsx(3), StatusCodes.Status500InternalServerError);
        }
    }
}
