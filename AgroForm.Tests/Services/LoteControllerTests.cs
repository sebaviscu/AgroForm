using System.Security.Claims;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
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
    public class LoteControllerTests
    {
        private readonly Mock<ILoteService> _service = new();
        private readonly LoteController _controller;

        public LoteControllerTests()
        {
            _controller = CrearController();
        }

        private LoteController CrearController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var controller = new LoteController(
                Mock.Of<ILogger<LoteController>>(),
                _service.Object);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester"),
                new("Licencia", "1"),
                new("Campania", "1"),
                new("Moneda", ((int)Monedas.Peso).ToString())
            };
            if (rol.HasValue)
                claims.Add(new Claim(ClaimTypes.Role, ((int)rol.Value).ToString()));

            var identity = autenticado
                ? new ClaimsIdentity(claims, "AgroFormAuth")
                : new ClaimsIdentity(claims);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(LoteController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static Lote LoteEntidad(int id = 1, string nombre = "Lote Norte") => new()
        {
            Id = id,
            Nombre = nombre,
            SuperficieHectareas = 10,
            IdCampo = 1,
            IdCampania = 1,
            IdLicencia = 1,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        [Fact]
        public void Index_DevuelveVista()
        {
            Assert.IsType<ViewResult>(_controller.Index());
        }

        [Fact]
        public async Task GetAll_ConDatosYError_MapeaRespuesta()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote> { LoteEntidad() }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LoteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            var lote = Assert.Single(response.ListObject!);
            Assert.Equal("Lote Norte", lote.Nombre);

            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.Failure("Error listado", "DATABASE_ERROR"));

            var errorResult = await _controller.GetAll();

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            var errorResponse = Assert.IsType<GenericResponse<LoteVM>>(bad.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("Error listado", errorResponse.Message);
        }

        [Fact]
        public async Task GetAllDataTable_ConDatosYError_DevuelveJsonOBadRequest()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote> { LoteEntidad() }));

            var result = await _controller.GetAllDataTable();

            var json = Assert.IsType<JsonResult>(result);
            var successProp = json.Value!.GetType().GetProperty("success");
            var dataProp = json.Value.GetType().GetProperty("data");
            Assert.NotNull(successProp);
            Assert.NotNull(dataProp);
            Assert.True((bool)successProp!.GetValue(json.Value)!);
            var data = Assert.IsAssignableFrom<IEnumerable<LoteVM>>(dataProp!.GetValue(json.Value));
            Assert.Single(data);

            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.Failure("Error listado", "DATABASE_ERROR"));

            var errorResult = await _controller.GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            Assert.Equal("Error listado", bad.Value);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ConDatos_MapeaLista()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote> { LoteEntidad() }));

            var result = await _controller.GetAllWithDetailsAsync();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LoteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);
        }

        [Fact]
        public async Task GetById_ConDatosYError_MapeaOkYNotFound()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(LoteEntidad()));

            var okResult = await _controller.GetById(1);

            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LoteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro encontrado", response.Message);
            Assert.Equal("Lote Norte", response.Object!.Nombre);

            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Lote>.Failure("No se encontró el registro", "NOT_FOUND"));

            var notFoundResult = await _controller.GetById(2);

            var notFound = Assert.IsType<NotFoundObjectResult>(notFoundResult);
            var errorResponse = Assert.IsType<GenericResponse<LoteVM>>(notFound.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("No se encontró el registro", errorResponse.Message);
        }

        [Fact]
        public async Task Create_ConDatosValidos_MapeaYSanitizaDto()
        {
            Lote? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .Callback<Lote>(l => capturado = l)
                .ReturnsAsync((Lote l) => OperationResult<Lote>.SuccessResult(new Lote
                {
                    Id = 9,
                    Nombre = l.Nombre,
                    IdCampo = l.IdCampo,
                    IdLicencia = 1,
                    IdCampania = 1
                }));

            var result = await _controller.Create(new LoteVM
            {
                Id = 10,
                IdLicencia = 77,
                Nombre = "Lote nuevo",
                SuperficieHectareas = 20,
                IdCampo = 3,
                IdCampania = 9,
                RegistrationDate = new DateTime(2001, 1, 1),
                RegistrationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LoteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(9, response.Object!.Id);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal("Lote nuevo", capturado.Nombre);
            Assert.Equal(3, capturado.IdCampo);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<Lote>()))
                .ReturnsAsync(OperationResult<Lote>.Failure("El campo no existe o no pertenece a su licencia.", "VALIDATION_ERROR"));

            var result = await _controller.Create(new LoteVM { Nombre = "Lote", IdCampo = 999 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LoteVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("El campo no existe o no pertenece a su licencia.", response.Message);
        }

        [Fact]
        public async Task Update_ConDatosValidos_MapeaDto()
        {
            Lote? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<Lote>()))
                .Callback<Lote>(l => capturado = l)
                .ReturnsAsync((Lote l) => OperationResult<Lote>.SuccessResult(new Lote
                {
                    Id = l.Id,
                    Nombre = l.Nombre,
                    IdCampo = l.IdCampo,
                    IdLicencia = 1,
                    IdCampania = 1
                }));

            var result = await _controller.Update(new LoteVM
            {
                Id = 5,
                IdLicencia = 77,
                Nombre = "Lote editado",
                IdCampo = 2,
                RegistrationDate = new DateTime(2001, 1, 1),
                RegistrationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LoteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
            Assert.NotNull(capturado);
            Assert.Equal(5, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal("Lote editado", capturado.Nombre);
            Assert.Equal(2, capturado.IdCampo);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Lote>()))
                .ReturnsAsync(OperationResult<Lote>.Failure("El registro que intenta actualizar no existe.", "NOT_FOUND"));

            var result = await _controller.Update(new LoteVM { Id = 99, Nombre = "Inexistente" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LoteVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("El registro que intenta actualizar no existe.", response.Message);
        }

        [Fact]
        public async Task Delete_ConExitoYError_MapeaRespuesta()
        {
            _service.Setup(s => s.DeleteAsync(1)).ReturnsAsync(OperationResult.SuccessResult());
            _service.Setup(s => s.DeleteAsync(2))
                .ReturnsAsync(OperationResult.Failure("El registro que intenta eliminar no existe.", "NOT_FOUND"));

            var okResult = await _controller.Delete(1);

            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<LoteVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);

            var errorResult = await _controller.Delete(2);

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            var errorResponse = Assert.IsType<GenericResponse<LoteVM>>(bad.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("El registro que intenta eliminar no existe.", errorResponse.Message);
        }

        [Fact]
        public async Task OperacionesEscritura_ConOperador_SeRechazan()
        {
            var controller = CrearController(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Create(new LoteVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Update(new LoteVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Delete(1));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetByCampos_ConLotes_DevuelveJsonConCampoYSinCampo()
        {
            var loteConCampo = LoteEntidad(1, "Lote 1");
            loteConCampo.SuperficieHectareas = 12.5m;
            loteConCampo.Campo = new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 };
            var loteSinCampo = LoteEntidad(2, "Lote 2");
            loteSinCampo.Campo = null!;
            loteSinCampo.SuperficieHectareas = null;

            _service.Setup(s => s.GetByIdCampoAsync(3))
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote> { loteConCampo, loteSinCampo }));

            var result = await _controller.GetByCampos(3);

            var json = Assert.IsType<JsonResult>(result);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            var data = doc.RootElement.GetProperty("data");
            Assert.Equal(2, data.GetArrayLength());
            var items = data.EnumerateArray().ToList();
            Assert.Equal(1, items[0].GetProperty("id").GetInt32());
            Assert.Equal("Lote 1", items[0].GetProperty("nombre").GetString());
            Assert.Equal("Campo Norte", items[0].GetProperty("campoNombre").GetString());
            Assert.Equal(12.5m, items[0].GetProperty("superficie").GetDecimal());
            Assert.Equal(2, items[1].GetProperty("id").GetInt32());
            Assert.Equal("Sin campo", items[1].GetProperty("campoNombre").GetString());
            Assert.Equal(JsonValueKind.Null, items[1].GetProperty("superficie").ValueKind);
        }

        [Fact]
        public async Task GetByCampos_CuandoServicioFalla_DevuelveJsonError()
        {
            _service.Setup(s => s.GetByIdCampoAsync(1))
                .ReturnsAsync(OperationResult<List<Lote>>.Failure("Error lotes", "DATABASE_ERROR"));

            var result = await _controller.GetByCampos(1);

            var json = Assert.IsType<JsonResult>(result);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
            Assert.False(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal("Error lotes", doc.RootElement.GetProperty("message").GetString());
        }

        [Fact]
        public async Task GetByCampos_CuandoOcurreExcepcion_Devuelve500SinDetalle()
        {
            _service.Setup(s => s.GetByIdCampoAsync(It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.GetByCampos(1);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener lotes por campo", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetByCampos_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetByIdCampoAsync(It.IsAny<int>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetByCampos(1));
        }

        [Fact]
        public async Task GetByCampos_ConRolProductor_PermiteLectura()
        {
            var controller = CrearController(Roles.Productor);
            _service.Setup(s => s.GetByIdCampoAsync(1))
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>()));

            var result = await controller.GetByCampos(1);

            var json = Assert.IsType<JsonResult>(result);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
            Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("data").GetArrayLength());
        }
    }
}
