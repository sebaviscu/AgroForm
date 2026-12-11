using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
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
    public class RegistroClimaControllerTests
    {
        private readonly Mock<IRegistroClimaService> _service = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly RegistroClimaController _controller;

        public RegistroClimaControllerTests()
        {
            _controller = new RegistroClimaController(
                Mock.Of<ILogger<RegistroClimaController>>(),
                _service.Object,
                Mock.Of<ILoteService>(),
                _campoService.Object);

            var httpContext = new DefaultHttpContext();
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "Admin"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1")
            }, "AgroFormAuth"));

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = httpContext,
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(RegistroClimaController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task Index_DebeCargarCamposYClimas()
        {
            _campoService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 1, Nombre = "Campo Test", IdLicencia = 1 }
                }));
            _service.Setup(s => s.GetByCampaniaAsync(1))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>
                {
                    new() { Id = 1, IdCampo = 1, IdCampania = 1, IdLicencia = 1, Fecha = TimeHelper.GetArgentinaTime() }
                }));

            var result = await _controller.Index();

            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task Create_CuandoServicioConfirma_DebeRetornarOk()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<RegistroClima>()))
                .ReturnsAsync(OperationResult<RegistroClima>.SuccessResult(new RegistroClima { Id = 1 }));

            var result = await _controller.Create(new RegistroClimaVM
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                Milimetros = 10,
                TipoClima = TipoClima.Lluvia,
                IdCampo = 1
            });

            Assert.IsType<OkObjectResult>(result);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_DebeRetornarBadRequest()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<RegistroClima>()))
                .ReturnsAsync(OperationResult<RegistroClima>.Failure("Campo ajeno", "VALIDATION_ERROR"));

            var result = await _controller.Create(new RegistroClimaVM
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                IdCampo = 2
            });

            Assert.IsType<BadRequestObjectResult>(result);
        }

        [Fact]
        public async Task GetDatosLluvia_DebeRetornarJsonConDatos()
        {
            _service.Setup(s => s.GetRegistroClimasAsync(6, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>
                {
                    new()
                    {
                        Id = 1,
                        IdCampo = 1,
                        IdCampania = 1,
                        IdLicencia = 1,
                        Fecha = TimeHelper.GetArgentinaTime(),
                        TipoClima = TipoClima.Lluvia,
                        Milimetros = 10
                    }
                }));
            _service.Setup(s => s.GetRegistroClimasHistoricoAsync(6, 0))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>()));

            var result = await _controller.GetDatosLluvia(6, 0);

            var json = Assert.IsType<JsonResult>(result);
            var body = System.Text.Json.JsonSerializer.Serialize(json.Value);
            Assert.Contains("\"success\":true", body);
        }
    }
}
