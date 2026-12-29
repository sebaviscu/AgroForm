using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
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
    public class Fase2MarcaClienteAsesorControllerTests
    {
        private sealed class StubFormFile : IFormFile
        {
            public string ContentType { get; set; } = "image/png";
            public string ContentDisposition { get; set; } = string.Empty;
            public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
            public long Length { get; set; }
            public string Name { get; set; } = "logo";
            public string FileName { get; set; } = "logo.png";
            public Stream Stream { get; set; } = new MemoryStream();
            public void CopyTo(Stream target) => Stream.CopyTo(target);
            public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
                => Stream.CopyToAsync(target, cancellationToken);
            public Stream OpenReadStream() => Stream;
        }

        private readonly Mock<IMarcaAsesorService> _service = new();
        private readonly Mock<ILogger<MarcaAsesorController>> _logger = new();
        private readonly MarcaAsesorController _controller;

        public Fase2MarcaClienteAsesorControllerTests()
        {
            _controller = new MarcaAsesorController(_logger.Object, _service.Object);
            ConfigurarUsuario(Roles.Administrador);
        }

        private void ConfigurarUsuario(Roles? rol)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Admin"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
            };
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(MarcaAsesorController),
                    ActionName = "Test"
                }
            };
        }

        private static MarcaAsesorDto CrearDto(int? idClienteAsesor = 10) => new()
        {
            IdClienteAsesor = idClienteAsesor,
            NombreComercial = "Marca Cliente",
            EmailContacto = "cliente@test.local",
            TelefonoContacto = "+54 11 5555-1234",
            ColorPrimario = "#0D6EFD",
            ColorSecundario = "#336699",
            TextoPie = "Pie cliente",
            TieneLogo = true,
            LogoVersion = "v1"
        };

        private static MarcaAsesorVM CrearVm() => new()
        {
            NombreComercial = "Marca Cliente",
            EmailContacto = "cliente@test.local",
            TelefonoContacto = "+54 11 5555-1234",
            ColorPrimario = "#0D6EFD",
            ColorSecundario = "#336699",
            TextoPie = "Pie cliente"
        };

        private static StubFormFile CrearArchivo()
        {
            var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
            return new StubFormFile
            {
                Length = bytes.Length,
                Stream = new MemoryStream(bytes)
            };
        }

        [Fact]
        public async Task Get_ConIdCliente_PropagaParametroYDevuelveIdEnVm()
        {
            _service.Setup(s => s.ObtenerMarcaAsync(10))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto(10)));

            var result = await _controller.Get(10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(10, response.Object!.IdClienteAsesor);
            Assert.Equal("Marca Cliente", response.Object.NombreComercial);
            _service.Verify(s => s.ObtenerMarcaAsync(10), Times.Once);
        }

        [Fact]
        public async Task Guardar_ConIdCliente_PropagaParametroYDevuelveIdEnVm()
        {
            MarcaAsesorDto? capturado = null;
            int? idCapturado = null;
            _service.Setup(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>(), 10))
                .Callback<MarcaAsesorDto?, int?>((dto, id) =>
                {
                    capturado = dto;
                    idCapturado = id;
                })
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto(10)));

            var result = await _controller.Guardar(CrearVm(), 10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(10, response.Object!.IdClienteAsesor);
            Assert.NotNull(capturado);
            Assert.Equal("Marca Cliente", capturado!.NombreComercial);
            Assert.Equal(10, idCapturado);
        }

        [Fact]
        public async Task SubirLogo_ConIdCliente_PropagaParametro()
        {
            int? idCapturado = null;
            _service.Setup(s => s.GuardarLogoAsync(
                    It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>()))
                .Callback<byte[]?, string?, string?, int?>((_, _, _, id) => idCapturado = id)
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto(10)));

            var result = await _controller.SubirLogo(CrearArchivo(), 10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Logo actualizado correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(10, response.Object!.IdClienteAsesor);
            Assert.Equal("Marca Cliente", response.Object.NombreComercial);
            Assert.True(response.Object.TieneLogo);
            Assert.Equal("v1", response.Object.LogoVersion);
            Assert.Equal(10, idCapturado);
            _service.Verify(s => s.GuardarLogoAsync(
                It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<string?>(), 10), Times.Once);
        }

        [Fact]
        public async Task EliminarLogo_ConIdCliente_PropagaParametro()
        {
            _service.Setup(s => s.EliminarLogoAsync(10))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.SuccessResult(CrearDto(10)));

            var result = await _controller.EliminarLogo(10);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Logo eliminado correctamente.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(10, response.Object!.IdClienteAsesor);
            Assert.Equal("Marca Cliente", response.Object.NombreComercial);
            _service.Verify(s => s.EliminarLogoAsync(10), Times.Once);
        }

        [Fact]
        public async Task Logo_ConIdCliente_PropagaParametroYDevuelveArchivo()
        {
            _service.Setup(s => s.ObtenerLogoAsync(10))
                .ReturnsAsync(OperationResult<MarcaAsesorLogoDto>.SuccessResult(new MarcaAsesorLogoDto
                {
                    Contenido = new byte[] { 0x89, 0x50, 0x4E, 0x47 },
                    ContentType = "image/png"
                }));

            var result = await _controller.Logo(10);

            var file = Assert.IsType<FileContentResult>(result);
            Assert.Equal("image/png", file.ContentType);
            _service.Verify(s => s.ObtenerLogoAsync(10), Times.Once);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task IdClienteInvalido_TodosLosEndpointsDevuelvenBadRequestSinLlamarAlServicio(int idCliente)
        {
            Assert.IsType<BadRequestObjectResult>(await _controller.Get(idCliente));
            Assert.IsType<BadRequestObjectResult>(await _controller.Guardar(CrearVm(), idCliente));
            Assert.IsType<BadRequestObjectResult>(await _controller.SubirLogo(CrearArchivo(), idCliente));
            Assert.IsType<BadRequestObjectResult>(await _controller.EliminarLogo(idCliente));
            Assert.IsType<BadRequestObjectResult>(await _controller.Logo(idCliente));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Get_ClienteDeOtraLicencia_DevuelveNotFoundSinExponerDatos()
        {
            _service.Setup(s => s.ObtenerMarcaAsync(999))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure(
                    "El cliente no existe o no pertenece a su licencia.", "NOT_FOUND"));

            var result = await _controller.Get(999);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("El cliente no existe o no pertenece a su licencia.", response.Message);
            Assert.Null(response.Object);
        }

        [Fact]
        public async Task Guardar_PlanLimit_Devuelve403()
        {
            _service.Setup(s => s.GuardarAsync(It.IsAny<MarcaAsesorDto?>(), 10))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure(
                    MarcaAsesorService.MensajePlanGratuito,
                    PlanLicenciaService.CodigoLimitePlan));

            var result = await _controller.Guardar(CrearVm(), 10);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, status.StatusCode);
            var response = Assert.IsType<GenericResponse<MarcaAsesorVM>>(status.Value);
            Assert.False(response.Success);
        }

        [Fact]
        public async Task SubirLogo_ClienteDeOtraLicencia_DevuelveNotFound()
        {
            _service.Setup(s => s.GuardarLogoAsync(
                    It.IsAny<byte[]>(), It.IsAny<string?>(), It.IsAny<string?>(), 999))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure(
                    "El cliente no existe o no pertenece a su licencia.", "NOT_FOUND"));

            var result = await _controller.SubirLogo(CrearArchivo(), 999);

            Assert.IsType<NotFoundObjectResult>(result);
        }

        [Fact]
        public async Task EliminarLogo_PlanLimit_Devuelve403()
        {
            _service.Setup(s => s.EliminarLogoAsync(10))
                .ReturnsAsync(OperationResult<MarcaAsesorDto>.Failure(
                    MarcaAsesorService.MensajePlanGratuito,
                    PlanLicenciaService.CodigoLimitePlan));

            var result = await _controller.EliminarLogo(10);

            var status = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, status.StatusCode);
        }

        [Fact]
        public async Task Logo_SinLogo_DevuelveNotFound()
        {
            _service.Setup(s => s.ObtenerLogoAsync(10))
                .ReturnsAsync(OperationResult<MarcaAsesorLogoDto>.Failure("No hay un logo configurado.", "NOT_FOUND"));

            var result = await _controller.Logo(10);

            Assert.IsType<NotFoundResult>(result);
        }

        [Fact]
        public void MarcaAsesorVM_ExponeIdClienteAsesorNullable()
        {
            var propiedad = typeof(MarcaAsesorVM).GetProperty(nameof(MarcaAsesorVM.IdClienteAsesor));

            Assert.NotNull(propiedad);
            Assert.True(Nullable.GetUnderlyingType(propiedad!.PropertyType) == typeof(int));
        }
    }
}
