using System.Security.Claims;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Models.CicloCultivo;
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
    public class CicloCultivoControllerCoberturaTests
    {
        private readonly Mock<ICicloCultivoService> _service = new();
        private readonly Mock<ICultivoService> _cultivoService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly CicloCultivoController _controller;

        public CicloCultivoControllerCoberturaTests()
        {
            _controller = CrearController();
        }

        private CicloCultivoController CrearController(Roles? rol = Roles.Administrador, bool autenticado = true)
        {
            var controller = new CicloCultivoController(
                _service.Object,
                _cultivoService.Object,
                _loteService.Object,
                Mock.Of<ILogger<CicloCultivoController>>());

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
                    ControllerName = nameof(CicloCultivoController),
                    ActionName = "Test"
                }
            };
            return controller;
        }

        private static CicloCultivo CicloEntidad(int id = 1, int idLote = 1, int idCultivo = 2, int idCampania = 1) => new()
        {
            Id = id,
            IdLote = idLote,
            IdCultivo = idCultivo,
            IdCampania = idCampania,
            IdLicencia = 1,
            Epoca = EpocaSiembra.primera,
            FechaInicio = TimeHelper.GetArgentinaTime(),
            RegistrationDate = TimeHelper.GetArgentinaTime(),
            RegistrationUser = "testuser"
        };

        [Fact]
        public async Task Index_ConDatos_CargaCiclosLotesYCultivos()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.SuccessResult(new List<CicloCultivo> { CicloEntidad() }));
            _loteService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(new List<Lote>
                {
                    new() { Id = 1, Nombre = "Lote Norte", Campo = new Campo { Nombre = "Campo A" } },
                    new() { Id = 2, Nombre = "Lote Sur", Campo = null! }
                }));
            _cultivoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(new List<Cultivo>
                {
                    new() { Id = 2, Nombre = "Maíz", Activo = true }
                }));

            var result = await _controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<CicloCultivoIndexVM>(view.Model);
            Assert.Single(vm.Ciclos);
            Assert.Equal(1, vm.Ciclos[0].Id);
            Assert.Equal(2, vm.Lotes.Count);
            Assert.Equal("1", vm.Lotes[0].Value);
            Assert.Equal("Lote Norte (Campo A)", vm.Lotes[0].Text);
            Assert.Equal("Lote Sur (Sin campo)", vm.Lotes[1].Text);
            var cultivo = Assert.Single(vm.Cultivos);
            Assert.Equal("2", cultivo.Value);
            Assert.Equal("Maíz", cultivo.Text);
        }

        [Fact]
        public async Task Index_ConListasNulas_DevuelveListasVacias()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.SuccessResult(null!));
            _loteService.Setup(s => s.GetAllWithDetailsAsync())
                .ReturnsAsync(OperationResult<List<Lote>>.SuccessResult(null!));
            _cultivoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Cultivo>>.SuccessResult(null!));

            var result = await _controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            var vm = Assert.IsType<CicloCultivoIndexVM>(view.Model);
            Assert.Empty(vm.Ciclos);
            Assert.Empty(vm.Lotes);
            Assert.Empty(vm.Cultivos);
        }

        [Fact]
        public async Task Index_SinAutenticacion_RedirigeALogin()
        {
            var controller = CrearController(autenticado: false);

            var result = await controller.Index();

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Login", redirect.ActionName);
            Assert.Equal("Access", redirect.ControllerName);
            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Index_ConRolOperador_LanzaAccessViolation()
        {
            var controller = CrearController(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Index());
            _service.VerifyNoOtherCalls();
            _loteService.VerifyNoOtherCalls();
            _cultivoService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Index_CuandoServicioFalla_DevuelveVistaError()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.Index();

            var view = Assert.IsType<ViewResult>(result);
            Assert.Equal("Error", view.ViewName);
        }

        [Fact]
        public async Task GetAll_ConDatos_MapeaListaYRespuesta()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.SuccessResult(new List<CicloCultivo> { CicloEntidad(5, 1, 2) }));

            var result = await _controller.GetAll();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Ciclos obtenidos correctamente", response.Message);
            var ciclo = Assert.Single(response.ListObject!);
            Assert.Equal(5, ciclo.Id);
            Assert.Equal(1, ciclo.IdLote);
            Assert.Equal(EpocaSiembra.primera, ciclo.Epoca);
        }

        [Fact]
        public async Task GetAll_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.Failure("Error ciclos", "DATABASE_ERROR"));

            var result = await _controller.GetAll();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error ciclos", response.Message);
        }

        [Fact]
        public async Task GetAll_CuandoServicioLanzaExcepcion_DevuelveBadRequestConMensajeFuncional()
        {
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.GetAll();

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener ciclos", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task GetById_ConIdInvalido_DevuelveBadRequestSinConsultar()
        {
            var result = await _controller.GetById(0);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Id de ciclo invalido", response.Message);
            _service.Verify(s => s.GetByIdWithDetailsAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetById_ConDatos_DevuelveDetalle()
        {
            _service.Setup(s => s.GetByIdWithDetailsAsync(5))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(CicloEntidad(5)));

            var result = await _controller.GetById(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Detalle del ciclo obtenido correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
        }

        [Fact]
        public async Task GetById_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.GetByIdWithDetailsAsync(99))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("No se encontró el ciclo de cultivo.", "NOT_FOUND"));

            var result = await _controller.GetById(99);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el ciclo de cultivo.", response.Message);
        }

        [Fact]
        public async Task GetById_CuandoServicioLanzaExcepcion_DevuelveBadRequestConMensajeFuncional()
        {
            _service.Setup(s => s.GetByIdWithDetailsAsync(It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.GetById(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener detalle del ciclo", response.Message);
        }

        [Fact]
        public async Task GetByLote_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.ObtenerCiclosPorLoteAsync(1))
                .ReturnsAsync(OperationResult<List<CicloCultivo>>.Failure("Error por lote", "DATABASE_ERROR"));

            var result = await _controller.GetByLote(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error por lote", response.Message);
        }

        [Fact]
        public async Task GetByLote_CuandoServicioLanzaExcepcion_DevuelveBadRequestConMensajeFuncional()
        {
            _service.Setup(s => s.ObtenerCiclosPorLoteAsync(It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.GetByLote(1);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al obtener ciclos por lote", response.Message);
        }

        [Fact]
        public async Task Create_ConAdministrador_MapeaYDevuelveOk()
        {
            _service.Setup(s => s.CreateAsync(It.Is<CicloCultivo>(c =>
                    c.Id == 0 && c.IdLicencia == null && c.IdLote == 1 && c.IdCultivo == 2)))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(CicloEntidad(5, 1, 2)));

            var result = await _controller.Create(new CicloCultivoVM
            {
                Id = 99,
                IdLicencia = 77,
                IdLote = 1,
                IdCultivo = 2,
                IdCampania = 3,
                Epoca = EpocaSiembra.primera,
                Cultivo = new CultivoVM { Nombre = "Soja" }
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
            _service.Verify(s => s.CreateAsync(It.Is<CicloCultivo>(c => c.Id == 0 && c.IdLicencia == null)), Times.Once);
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.CreateAsync(It.IsAny<CicloCultivo>()))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("El lote no existe o no pertenece a su licencia.", "VALIDATION_ERROR"));

            var result = await _controller.Create(new CicloCultivoVM
            {
                IdLote = 999,
                IdCultivo = 2,
                Cultivo = new CultivoVM { Nombre = "Soja" }
            });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("El lote no existe o no pertenece a su licencia.", response.Message);
        }

        [Fact]
        public async Task Update_ConAdministrador_MapeaYDevuelveOk()
        {
            _service.Setup(s => s.UpdateAsync(It.Is<CicloCultivo>(c =>
                    c.Id == 5 && c.IdLicencia == null && c.IdLote == 1)))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(CicloEntidad(5)));

            var result = await _controller.Update(new CicloCultivoVM
            {
                Id = 5,
                IdLicencia = 77,
                IdLote = 1,
                IdCultivo = 2,
                Epoca = EpocaSiembra.segunda,
                Cultivo = new CultivoVM { Nombre = "Soja" }
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro actualizado correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
        }

        [Fact]
        public async Task Update_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.UpdateAsync(It.IsAny<CicloCultivo>()))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("El registro que intenta actualizar no existe.", "NOT_FOUND"));

            var result = await _controller.Update(new CicloCultivoVM
            {
                Id = 99,
                IdLote = 1,
                IdCultivo = 2,
                Cultivo = new CultivoVM { Nombre = "Soja" }
            });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("El registro que intenta actualizar no existe.", response.Message);
        }

        [Fact]
        public async Task Delete_ConExitoYError_MapeaRespuesta()
        {
            _service.Setup(s => s.DeleteAsync(5)).ReturnsAsync(OperationResult.SuccessResult());
            _service.Setup(s => s.DeleteAsync(6))
                .ReturnsAsync(OperationResult.Failure("El registro que intenta eliminar no existe.", "NOT_FOUND"));

            var okResult = await _controller.Delete(5);

            var ok = Assert.IsType<OkObjectResult>(okResult);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);

            var errorResult = await _controller.Delete(6);

            var bad = Assert.IsType<BadRequestObjectResult>(errorResult);
            var errorResponse = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(errorResponse.Success);
            Assert.Equal("El registro que intenta eliminar no existe.", errorResponse.Message);
        }

        [Fact]
        public async Task OperacionesEscritura_ConOperador_SeRechazan()
        {
            var controller = CrearController(Roles.Operador);

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Create(new CicloCultivoVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Update(new CicloCultivoVM()));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Delete(1));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Crear(new CrearCicloVM { IdLote = 1, IdCultivo = 2 }));
            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Cerrar(new CerrarCicloVM { IdCicloCultivo = 5 }));

            _service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Crear_ModelStateInvalido_DevuelveBadRequestSinConsultar()
        {
            _controller.ModelState.AddModelError("IdLote", "El campo IdLote es obligatorio");

            var result = await _controller.Crear(new CrearCicloVM { IdLote = 0, IdCultivo = 0 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("Error de validacion", response.Message);
            Assert.Contains("El campo IdLote es obligatorio", response.Message);
            _service.Verify(s => s.CrearCicloAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<EpocaSiembra?>()), Times.Never);
        }

        [Fact]
        public async Task Crear_ConDatosValidos_DevuelveOkConMensajeYMapeo()
        {
            _service.Setup(s => s.CrearCicloAsync(1, 2, EpocaSiembra.primera))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(CicloEntidad(5, 1, 2)));

            var result = await _controller.Crear(new CrearCicloVM
            {
                IdLote = 1,
                IdCultivo = 2,
                Epoca = EpocaSiembra.primera
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Ciclo creado correctamente", response.Message);
            Assert.Equal(5, response.Object!.Id);
        }

        [Fact]
        public async Task Crear_CuandoServicioFalla_DevuelveBadRequestConMensaje()
        {
            _service.Setup(s => s.CrearCicloAsync(1, 2, EpocaSiembra.primera))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("Ya existe un ciclo activo", "VALIDATION_ERROR"));

            var result = await _controller.Crear(new CrearCicloVM
            {
                IdLote = 1,
                IdCultivo = 2,
                Epoca = EpocaSiembra.primera
            });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ya existe un ciclo activo", response.Message);
        }

        [Fact]
        public async Task Crear_CuandoServicioLanzaExcepcion_DevuelveBadRequestConMensajeFuncional()
        {
            _service.Setup(s => s.CrearCicloAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<EpocaSiembra?>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.Crear(new CrearCicloVM
            {
                IdLote = 1,
                IdCultivo = 2,
                Epoca = EpocaSiembra.primera
            });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<CicloCultivoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al crear ciclo", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task Cerrar_ModelStateInvalido_DevuelveBadRequestSinConsultar()
        {
            _controller.ModelState.AddModelError("IdCicloCultivo", "Requerido");

            var result = await _controller.Cerrar(new CerrarCicloVM { IdCicloCultivo = 0 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("Error de validacion", response.Message);
            _service.Verify(s => s.CerrarCicloAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task Cerrar_CuandoServicioFalla_DevuelveBadRequest()
        {
            _service.Setup(s => s.CerrarCicloAsync(5))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("No se encontró el ciclo de cultivo.", "NOT_FOUND"));

            var result = await _controller.Cerrar(new CerrarCicloVM { IdCicloCultivo = 5 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No se encontró el ciclo de cultivo.", response.Message);
        }

        [Fact]
        public async Task Cerrar_CuandoServicioLanzaExcepcion_DevuelveBadRequestConMensajeFuncional()
        {
            _service.Setup(s => s.CerrarCicloAsync(It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.Cerrar(new CerrarCicloVM { IdCicloCultivo = 5 });

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error al cerrar ciclo", response.Message);
            Assert.DoesNotContain("detalle interno", response.Message);
        }

        [Fact]
        public async Task Cerrar_ConDatosValidos_DevuelveOkConMensaje()
        {
            _service.Setup(s => s.CerrarCicloAsync(5))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(CicloEntidad(5)));

            var result = await _controller.Cerrar(new CerrarCicloVM { IdCicloCultivo = 5 });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Ciclo cerrado correctamente", response.Message);
        }
    }
}
