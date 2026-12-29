using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.IndexVM;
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

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<RegistroClimaIndexVM>(view.Model);
            Assert.Equal(2, vm.Campos.Count);
            Assert.Equal("TODOS", vm.Campos[0].Text);
            Assert.Contains(vm.Campos, c => c.Text == "Campo Test");
            Assert.Single(vm.Climas);
            Assert.Equal(1, vm.Climas[0].IdCampo);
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

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
        }

        [Fact]
        public async Task Create_MapeaElPayloadYEnviaAlServicio()
        {
            RegistroClima? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<RegistroClima>()))
                .Callback<RegistroClima>(e => capturado = e)
                .ReturnsAsync((RegistroClima e) => OperationResult<RegistroClima>.SuccessResult(e));
            var fecha = new DateTime(2026, 12, 10);

            var result = await _controller.Create(new RegistroClimaVM
            {
                Fecha = fecha,
                Milimetros = 12.5m,
                TipoClima = TipoClima.Lluvia,
                Observaciones = "Prueba",
                IdCampo = 3
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<RegistroClimaVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(capturado);
            Assert.Equal(fecha, capturado!.Fecha);
            Assert.Equal(12.5m, capturado.Milimetros);
            Assert.Equal(TipoClima.Lluvia, capturado.TipoClima);
            Assert.Equal("Prueba", capturado.Observaciones);
            Assert.Equal(3, capturado.IdCampo);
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
        public async Task Index_DebeMapearOrigenFuenteYConfirmadoEnVM()
        {
            _campoService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>
                {
                    new() { Id = 1, Nombre = "Campo Test", IdLicencia = 1 }
                }));
            _service.Setup(s => s.GetByCampaniaAsync(1))
                .ReturnsAsync(OperationResult<List<RegistroClima>>.SuccessResult(new List<RegistroClima>
                {
                    new()
                    {
                        Id = 1,
                        IdCampo = 1,
                        IdLicencia = 1,
                        IdCampania = 1,
                        Fecha = TimeHelper.GetArgentinaTime(),
                        TipoClima = TipoClima.Lluvia,
                        Milimetros = 12.4m,
                        Origen = OrigenRegistroClima.Automatico,
                        Fuente = "Open-Meteo",
                        Confirmado = true
                    },
                    new()
                    {
                        Id = 2,
                        IdCampo = 1,
                        IdLicencia = 1,
                        IdCampania = null,
                        Fecha = TimeHelper.GetArgentinaTime(),
                        TipoClima = TipoClima.Lluvia,
                        Milimetros = 5m,
                        Origen = OrigenRegistroClima.Manual,
                        Fuente = null,
                        Confirmado = true
                    },
                    new()
                    {
                        Id = 3,
                        IdCampo = 1,
                        IdLicencia = 1,
                        IdCampania = null,
                        Fecha = TimeHelper.GetArgentinaTime(),
                        TipoClima = TipoClima.Granizo,
                        Milimetros = 0m,
                        Origen = OrigenRegistroClima.Manual,
                        Fuente = null,
                        Confirmado = true
                    }
                }));

            var result = await _controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<RegistroClimaIndexVM>(view.Model);
            Assert.Equal(3, vm.Climas.Count);

            var automatico = Assert.Single(vm.Climas, c => c.Id == 1);
            Assert.True(automatico.EsAutomatico);
            Assert.Equal("Automático", automatico.OrigenString);
            Assert.Equal("Open-Meteo", automatico.Fuente);
            Assert.True(automatico.Confirmado);
            Assert.True(automatico.EsLluvia);
            Assert.Equal("Lluvia", automatico.TipoClimaString);

            var manual = Assert.Single(vm.Climas, c => c.Id == 2);
            Assert.False(manual.EsAutomatico);
            Assert.Equal("Manual", manual.OrigenString);
            Assert.Null(manual.Fuente);
            Assert.True(manual.Confirmado);
            Assert.True(manual.EsLluvia);
            Assert.Equal("Lluvia", manual.TipoClimaString);

            var granizo = Assert.Single(vm.Climas, c => c.Id == 3);
            Assert.False(granizo.EsLluvia);
            Assert.Equal("Granizo", granizo.TipoClimaString);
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
