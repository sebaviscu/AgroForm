using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.Configuracion;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ConfiguracionControllerTests
    {
        private readonly Mock<ICultivoService> _cultivoService = new();
        private readonly Mock<IEstadoFenologicoService> _estadoService = new();
        private readonly Mock<ICatalogoService> _catalogoService = new();
        private readonly ConfiguracionController _controller;

        public ConfiguracionControllerTests()
        {
            _controller = new ConfiguracionController(
                Mock.Of<ILogger<ConfiguracionController>>(),
                _cultivoService.Object,
                _estadoService.Object,
                _catalogoService.Object);

            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Admin"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1")
            }, "AgroFormAuth"));

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ConfiguracionController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task GetCultivosConfig_DebeRetornarGlobalesYPropios()
        {
            _cultivoService.Setup(s => s.GetAllForLicenseConfigAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    new() { Id = 1, Nombre = "Propio", IdLicencia = 1, Activo = true },
                    new() { Id = 2, Nombre = "Global", IdLicencia = null, Activo = true }
                }));
            _cultivoService.Setup(s => s.CheckVisibilityAsync(2, 1)).ReturnsAsync(true);

            var result = await _controller.GetCultivosConfig();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoConfigVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Contains(response.ListObject, c => c.Nombre == "Propio" && !c.IsGlobal);
            Assert.Contains(response.ListObject, c => c.Nombre == "Global" && c.IsGlobal && c.IsVisible);
        }

        [Fact]
        public async Task CreateCultivo_DebeCrearYRetornarConfiguracion()
        {
            _cultivoService.Setup(s => s.CreateWithOrderShiftAsync(It.IsAny<Cultivo>()))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 10,
                    Nombre = "Nuevo",
                    IdLicencia = 1,
                    Activo = true
                }));

            var result = await _controller.CreateCultivo(new CultivoVM
            {
                Nombre = "Nuevo",
                Orden = 1
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CultivoConfigVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Nuevo", response.Object!.Nombre);
            _cultivoService.Verify(s => s.CreateWithOrderShiftAsync(
                It.Is<Cultivo>(c => c.Nombre == "Nuevo" && c.IdLicencia == 1)),
                Times.Once);
        }

        [Fact]
        public async Task GetEstadosFenologicos_DebeRetornarLosEstadosDelCultivo()
        {
            _estadoService.Setup(s => s.GetFenologicosByCultivoAsync(1))
                .ReturnsAsync(OperationResult<List<EstadoFenologico>>.SuccessResult(new List<EstadoFenologico>
                {
                    new() { Id = 1, IdCultivo = 1, Codigo = "E", Nombre = "Emergencia", Activo = true }
                }));

            var result = await _controller.GetEstadosFenologicos(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<EstadoFenologicoConfigVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.ListObject);
            Assert.Single(response.ListObject!);
            Assert.Equal("Emergencia", response.ListObject![0].Nombre);
        }

        [Fact]
        public async Task ToggleCultivoVisibilidad_CultivoPropio_DebeAlternarActivo()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 1,
                    Nombre = "Propio",
                    IdLicencia = 1
                }));
            _cultivoService.Setup(s => s.ToggleActivoAsync(1))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.ToggleCultivoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 1,
                Visible = false
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Visibilidad actualizada correctamente", response.Message);
            _cultivoService.Verify(s => s.ToggleActivoAsync(1), Times.Once);
            _cultivoService.Verify(s => s.SetVisibilityAsync(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public async Task ToggleCultivoVisibilidad_CultivoGlobal_DebeCambiarVisibilidad()
        {
            _cultivoService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Cultivo>.SuccessResult(new Cultivo
                {
                    Id = 2,
                    Nombre = "Global",
                    IdLicencia = null
                }));
            _cultivoService.Setup(s => s.SetVisibilityAsync(2, true))
                .ReturnsAsync(OperationResult.SuccessResult());

            var result = await _controller.ToggleCultivoVisibilidad(new ToggleVisibilidadRequest
            {
                Id = 2,
                Visible = true
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Visibilidad actualizada correctamente", response.Message);
            _cultivoService.Verify(s => s.SetVisibilityAsync(2, true), Times.Once);
            _cultivoService.Verify(s => s.ToggleActivoAsync(It.IsAny<int>()), Times.Never);
        }
    }
}
