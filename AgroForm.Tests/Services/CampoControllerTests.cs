using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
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
    public class CampoControllerTests
    {
        private readonly Mock<ICampoService> _service = new();
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<IUserContext> _userContext = new();
        private readonly CampoController _controller;

        public CampoControllerTests()
        {
            _controller = CrearController();
        }

        private CampoController CrearController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var controller = new CampoController(
                Mock.Of<ILogger<CampoController>>(),
                _service.Object,
                _actividadService.Object,
                _userContext.Object);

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
                    ControllerName = nameof(CampoController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static Campo CampoEntidad(int id = 1, string nombre = "Campo Norte") => new()
        {
            Id = id,
            Nombre = nombre,
            Ubicacion = "Ruta 1",
            SuperficieHectareas = 100,
            IdLicencia = 1,
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        [Fact]
        public void Index_DevuelveVista()
        {
            var result = _controller.Index();

            Assert.IsType<ViewResult>(result);
        }

        [Fact]
        public async Task GetAll_ConDatosYMapeoErrores_DebeRetornarGenericResponse()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { CampoEntidad() }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            var campo = Assert.Single(response.ListObject!);
            Assert.Equal(1, campo.Id);
            Assert.Equal("Campo Norte", campo.Nombre);

            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error de base", "DATABASE_ERROR"));

            var errorResult = await _controller.GetAll();

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            var errorResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("Error de base", errorResponse.Message);
        }

        [Fact]
        public async Task GetAll_ConRolProductor_PermiteLectura()
        {
            var controller = CrearController(Roles.Productor);
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo>()));

            var result = await controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            Assert.NotNull(response.ListObject);
            Assert.Empty(response.ListObject!);
            _service.Verify(s => s.GetAllAsync(), Times.Once);
        }

        [Fact]
        public async Task GetAllDataTable_ConDatosYError_DevuelveJsonOBadRequest()
        {
            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { CampoEntidad() }));

            var result = await _controller.GetAllDataTable();

            var json = Assert.IsType<JsonResult>(result);
            var successProp = json.Value!.GetType().GetProperty("success");
            var dataProp = json.Value.GetType().GetProperty("data");
            Assert.NotNull(successProp);
            Assert.NotNull(dataProp);
            Assert.True((bool)successProp!.GetValue(json.Value)!);
            var data = Assert.IsAssignableFrom<IEnumerable<CampoVM>>(dataProp!.GetValue(json.Value));
            Assert.Single(data);

            _service.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error listado", "DATABASE_ERROR"));

            var errorResult = await _controller.GetAllDataTable();

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            Assert.Equal("Error listado", bad.Value);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_ConDatosYError_MapeaRespuesta()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { CampoEntidad() }));

            var okResult = await _controller.GetAllWithDetailsAsync();

            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Single(response.ListObject!);

            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error detalle", "DATABASE_ERROR"));

            var errorResult = await _controller.GetAllWithDetailsAsync();

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            var errorResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("Error detalle", errorResponse.Message);
        }

        [Fact]
        public async Task GetById_ConDatosYError_MapeaOkYNotFound()
        {
            _service.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Campo>.SuccessResult(CampoEntidad()));

            var okResult = await _controller.GetById(1);

            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro encontrado", response.Message);
            Assert.Equal("Campo Norte", response.Object!.Nombre);

            _service.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Campo>.Failure("No se encontró el registro", "NOT_FOUND"));

            var notFoundResult = await _controller.GetById(2);

            var notFound = Assert.IsType<NotFoundObjectResult>(notFoundResult);
            var errorResponse = Assert.IsType<GenericResponse<CampoVM>>(notFound.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("No se encontró el registro", errorResponse.Message);
        }

        [Fact]
        public async Task Create_ConDatosValidos_MapeaYSanitizaEntidad()
        {
            Campo? capturado = null;
            _service.Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .Callback<Campo>(c => capturado = c)
                .ReturnsAsync((Campo c) => OperationResult<Campo>.SuccessResult(new Campo
                {
                    Id = 7,
                    Nombre = c.Nombre,
                    IdLicencia = 1
                }));

            var result = await _controller.Create(new CampoVM
            {
                Id = 99,
                IdLicencia = 77,
                Nombre = "Campo nuevo",
                SuperficieHectareas = 50,
                RegistrationDate = new DateTime(2001, 1, 1),
                RegistrationUser = "atacante",
                Lotes = new List<LoteVM>
                {
                    new() { Id = 5, IdLicencia = 88, Nombre = "Lote 1", IdCampania = 9 }
                }
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(7, response.Object!.Id);
            Assert.NotNull(capturado);
            Assert.Equal(0, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationDate);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal("Campo nuevo", capturado.Nombre);
            var lote = Assert.Single(capturado.Lotes);
            Assert.Equal(0, lote.Id);
            Assert.Null(lote.IdLicencia);
            Assert.Equal(0, lote.IdCampania);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<Campo>()))
                .ReturnsAsync(OperationResult<Campo>.Failure("La superficie del campo debe ser mayor a cero.", "VALIDATION_ERROR"));

            var result = await _controller.Create(new CampoVM { Nombre = "Campo", SuperficieHectareas = 0 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("La superficie del campo debe ser mayor a cero.", response.Message);
        }

        [Fact]
        public async Task Update_ConDatosValidos_MapeaYSanitizaEntidad()
        {
            Campo? capturado = null;
            _service.Setup(s => s.UpdateAsync(It.IsAny<Campo>()))
                .Callback<Campo>(c => capturado = c)
                .ReturnsAsync((Campo c) => OperationResult<Campo>.SuccessResult(new Campo
                {
                    Id = c.Id,
                    Nombre = c.Nombre,
                    IdLicencia = 1
                }));

            var result = await _controller.Update(new CampoVM
            {
                Id = 3,
                IdLicencia = 77,
                Nombre = "Campo editado",
                RegistrationDate = new DateTime(2001, 1, 1),
                RegistrationUser = "atacante"
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.Equal(3, response.Object!.Id);
            Assert.NotNull(capturado);
            Assert.Equal(3, capturado!.Id);
            Assert.Null(capturado.IdLicencia);
            Assert.Null(capturado.RegistrationUser);
            Assert.Equal("Campo editado", capturado.Nombre);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<Campo>()))
                .ReturnsAsync(OperationResult<Campo>.Failure("El registro que intenta actualizar no existe.", "NOT_FOUND"));

            var result = await _controller.Update(new CampoVM { Id = 99, Nombre = "Inexistente" });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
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
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);

            var errorResult = await _controller.Delete(2);

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            var errorResponse = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("El registro que intenta eliminar no existe.", errorResponse.Message);
        }

        [Fact]
        public async Task OperacionesEscritura_ConOperador_SeRechazan()
        {
            var controller = CrearController(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Create(new CampoVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Update(new CampoVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Delete(1));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetCamposConLotesYActividades_ConLotesYLabores_AsignaActividades()
        {
            var campo = CampoEntidad();
            campo.Lotes = new List<Lote>
            {
                new() { Id = 10, Nombre = "Lote A", IdCampo = 1, IdLicencia = 1, IdCampania = 1 }
            };
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { campo }));
            _actividadService.Setup(s => s.GetLaboresByAsync(1, 10, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>
                {
                    new() { Id = 5, TipoActividad = "Siembra", Lote = "Lote A" }
                }));

            var result = await _controller.GetCamposConLotesYActividades();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Datos obtenidos correctamente", response.Message);
            var campoVm = Assert.Single(response.ListObject!);
            var loteVm = Assert.Single(campoVm.Lotes);
            var labor = Assert.Single(loteVm.Actividades);
            Assert.Equal(5, labor.Id);
            _actividadService.Verify(s => s.GetLaboresByAsync(1, 10, null), Times.Once);
        }

        [Fact]
        public async Task GetCamposConLotesYActividades_CuandoFallaElServicio_DevuelveBadRequest()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error campos", "DATABASE_ERROR"));

            var result = await _controller.GetCamposConLotesYActividades();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error campos", response.Message);
            _actividadService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetCamposConLotesYActividades_CuandoFallaActividad_DevuelveBadRequest()
        {
            var campo = CampoEntidad();
            campo.Lotes = new List<Lote>
            {
                new() { Id = 10, Nombre = "Lote A", IdCampo = 1, IdLicencia = 1, IdCampania = 1 }
            };
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { campo }));
            _actividadService.Setup(s => s.GetLaboresByAsync(1, 10, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.Failure("Error labores", "DATABASE_ERROR"));

            var result = await _controller.GetCamposConLotesYActividades();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error labores", response.Message);
        }

        [Fact]
        public async Task GetCamposConLotesYActividades_CuandoOcurreExcepcion_Devuelve500SinDetalle()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.GetCamposConLotesYActividades();

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al cargar campos y lotes con actividades", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetCamposConLotesYActividades_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.GetCamposConLotesYActividades());
        }

        [Fact]
        public async Task GetCamposConLotesYActividades_SinAutenticacion_RedirigeALogin()
        {
            var controller = CrearController(autenticado: false);

            var result = await controller.GetCamposConLotesYActividades();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetHistorialById_ConLotes_DevuelveLaboresAgregadas()
        {
            var campo = CampoEntidad();
            campo.Lotes = new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdLicencia = 1, IdCampania = 1 },
                new() { Id = 2, Nombre = "Lote 2", IdCampo = 1, IdLicencia = 1, IdCampania = 1 }
            };
            _service.Setup(s => s.GetHistorialByIdAsync(1))
                .ReturnsAsync(OperationResult<Campo?>.SuccessResult(campo));
            _actividadService.Setup(s => s.GetLaboresByAsync((int?)null, 1, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>
                {
                    new() { Id = 11, TipoActividad = "Siembra" }
                }));
            _actividadService.Setup(s => s.GetLaboresByAsync((int?)null, 2, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>
                {
                    new() { Id = 12, TipoActividad = "Cosecha" }
                }));

            var result = await _controller.GetHistorialById(1);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LaborDTO>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Historial obtenido correctamente", response.Message);
            Assert.Equal(2, response.ListObject!.Count);
            Assert.Contains(response.ListObject, l => l.Id == 11);
            Assert.Contains(response.ListObject, l => l.Id == 12);
        }

        [Fact]
        public async Task GetHistorialById_CuandoServicioFalla_DevuelveNotFound()
        {
            _service.Setup(s => s.GetHistorialByIdAsync(99))
                .ReturnsAsync(OperationResult<Campo?>.Failure("No se encontró el registro", "NOT_FOUND"));

            var result = await _controller.GetHistorialById(99);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el registro", response.Message);
            _actividadService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetHistorialById_CuandoFallaActividad_DevuelveBadRequest()
        {
            var campo = CampoEntidad();
            campo.Lotes = new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdLicencia = 1, IdCampania = 1 }
            };
            _service.Setup(s => s.GetHistorialByIdAsync(1))
                .ReturnsAsync(OperationResult<Campo?>.SuccessResult(campo));
            _actividadService.Setup(s => s.GetLaboresByAsync((int?)null, 1, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.Failure("Error labores", "DATABASE_ERROR"));

            var result = await _controller.GetHistorialById(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CampoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error labores", response.Message);
        }

        [Fact]
        public async Task GetByCampania_ConDatosYError_MapeaRespuesta()
        {
            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { CampoEntidad() }));

            var okResult = await _controller.GetByCampania();

            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CampoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Historial obtenido correctamente", response.Message);
            Assert.Single(response.ListObject!);

            _service.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.Failure("Error campos", "DATABASE_ERROR"));

            var errorResult = await _controller.GetByCampania();

            var notFound = Assert.IsType<NotFoundObjectResult>(errorResult);
            var errorResponse = Assert.IsType<GenericResponse<CampoVM>>(notFound.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("Error campos", errorResponse.Message);
        }
    }
}
