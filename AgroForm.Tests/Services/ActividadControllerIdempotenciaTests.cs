using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Unidades;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models.IndexVM;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ActividadControllerIdempotenciaTests : ServiceTestBase
    {
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ICicloCultivoService> _cicloCultivoService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<IUnidadMedidaService> _unidadMedidaService = new();
        private readonly IOperacionIdempotenteService _idempotenciaService;
        private readonly ActividadController _controller;

        public ActividadControllerIdempotenciaTests()
        {
            _idempotenciaService = new OperacionIdempotenteService(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<OperacionIdempotenteService>>(),
                GetService<IUserContext>());

            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 1,
                    Nombre = "2026/27",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso
                }));
            _loteService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote
                {
                    Id = 1,
                    Nombre = "Lote 1",
                    IdLicencia = 1,
                    IdCampania = 1
                }));
            _cicloCultivoService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10,
                    IdLote = 1,
                    IdCultivo = 1,
                    IdLicencia = 1,
                    IdCampania = 1
                }));
            _unidadMedidaService.Setup(s => s.GetConfigUnidadesAsync(It.IsAny<int>()))
                .ReturnsAsync(new List<CampoUnidadConfigDto>());
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            _controller = new ActividadController(
                Mock.Of<ILogger<ActividadController>>(),
                _actividadService.Object,
                Mock.Of<ICampoService>(),
                _monedaService.Object,
                _campaniaService.Object,
                _cicloCultivoService.Object,
                _unidadMedidaService.Object,
                _idempotenciaService,
                _loteService.Object);

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "testuser"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1"),
                new Claim("Moneda", ((int)Monedas.Peso).ToString())
            };
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"))
                },
                ActionDescriptor = new ControllerActionDescriptor
                {
                    ControllerName = nameof(ActividadController),
                    ActionName = nameof(ActividadController.CrearLabor)
                }
            };
        }

        private static ActividadRapidaVM CrearVm(string? clave = null) => new()
        {
            Fecha = TimeHelper.GetArgentinaTime(),
            LotesIds = new List<int> { 1 },
            TipoIdActividad = (int)TipoActividadEnum.Siembra,
            ClaveIdempotencia = clave,
            DatosEspecificos = new DatosEspecificosVM
            {
                IdCultivo = 1,
                Costo = 100m
            }
        };

        private static GenericResponse<int> LeerRespuesta(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            return Assert.IsType<GenericResponse<int>>(ok.Value);
        }

        private static GenericResponse<int> LeerBadRequest(IActionResult result)
        {
            var bad = Assert.IsType<BadRequestObjectResult>(result);
            return Assert.IsType<GenericResponse<int>>(bad.Value);
        }

        [Fact]
        public async Task CrearLabor_MismaClaveDosVeces_NoDuplicaYDevuelveSuccessSincronizada()
        {
            var vm = CrearVm("clave-labor-1");

            var primero = LeerRespuesta(await _controller.CrearLabor(vm));
            var segundo = LeerRespuesta(await _controller.CrearLabor(vm));

            Assert.True(primero.Success);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);

            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(1, registro.IdLicencia);
            Assert.Equal("clave-labor-1", registro.ClaveIdempotencia);
            Assert.Equal(TiposOperacionIdempotente.Labor, registro.Tipo);
            Assert.Null(registro.IdResultado);
            Assert.Equal("testuser", registro.RegistrationUser);
        }

        [Fact]
        public async Task CrearLabor_ConClavesDistintas_CreaDosRegistros()
        {
            var primero = LeerRespuesta(await _controller.CrearLabor(CrearVm("clave-labor-a")));
            var segundo = LeerRespuesta(await _controller.CrearLabor(CrearVm("clave-labor-b")));

            Assert.True(primero.Success);
            Assert.True(segundo.Success);
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Exactly(2));
            Assert.Equal(2, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task CrearLabor_ConIdCreado_GuardaIdResultadoYLoDevuelve()
        {
            _actividadService.Reset();
            _actividadService
                .Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .Callback<List<ILabor>>(l => l[0].Id = 42)
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
            var vm = CrearVm("clave-labor-id");

            var primero = LeerRespuesta(await _controller.CrearLabor(vm));
            var segundo = LeerRespuesta(await _controller.CrearLabor(vm));

            Assert.True(primero.Success);
            Assert.Equal(42, primero.Object);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            Assert.Equal(42, segundo.Object);
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);
            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(42, registro.IdResultado);
        }

        [Fact]
        public async Task CrearLabor_CuandoGuardarFalla_RevierteClaveYElReintentoFunciona()
        {
            _actividadService.Reset();
            _actividadService.SetupSequence(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("No se pudo guardar", "SAVE_FAILED"))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var falloResult = await _controller.CrearLabor(CrearVm("clave-labor-reintento"));
            var falloObject = Assert.IsAssignableFrom<ObjectResult>(falloResult);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, falloObject.StatusCode);
            var fallo = Assert.IsType<GenericResponse<int>>(falloObject.Value);

            Assert.False(fallo.Success);
            Assert.Equal("No se pudo guardar", fallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());

            var reintento = LeerRespuesta(await _controller.CrearLabor(CrearVm("clave-labor-reintento")));

            Assert.True(reintento.Success);
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Exactly(2));
            Assert.Equal(1, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Theory]
        [InlineData("VALIDATION_ERROR")]
        [InlineData("NOT_FOUND")]
        public async Task CrearLabor_ConClave_CuandoServicioFallaValidacion_DevuelveBadRequestYRevierteClave(string errorCode)
        {
            _actividadService.Reset();
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("Dato inválido", errorCode));

            var fallo = LeerBadRequest(await _controller.CrearLabor(CrearVm("clave-validacion-" + errorCode)));

            Assert.False(fallo.Success);
            Assert.Equal("Dato inválido", fallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task CrearLabor_SinClave_MantieneComportamientoNormal()
        {
            LeerRespuesta(await _controller.CrearLabor(CrearVm()));
            LeerRespuesta(await _controller.CrearLabor(CrearVm()));

            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Exactly(2));
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task CrearLabor_ClaveVaciaOBlancos_DevuelveBadRequestSinGuardar(string clave)
        {
            var fallo = LeerBadRequest(await _controller.CrearLabor(CrearVm(clave)));

            Assert.False(fallo.Success);
            Assert.Contains("clave de idempotencia", fallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_MismaClaveDeOtraLicencia_NoSeConsideraYaSincronizada()
        {
            await AddTestDataAsync(new OperacionIdempotente
            {
                Id = 99,
                IdLicencia = 2,
                ClaveIdempotencia = "clave-compartida",
                Tipo = TiposOperacionIdempotente.Labor,
                Fecha = TimeHelper.GetArgentinaTime(),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var vm = CrearVm("clave-compartida");
            var primero = LeerRespuesta(await _controller.CrearLabor(vm));
            var segundo = LeerRespuesta(await _controller.CrearLabor(vm));

            Assert.True(primero.Success);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);

            using (TenantAccessor.BeginSystemScope("verificar idempotencia entre licencias"))
            {
                var registros = await DbContext.OperacionesIdempotentes
                    .Where(o => o.ClaveIdempotencia == "clave-compartida")
                    .ToListAsync();
                Assert.Equal(2, registros.Count);
                Assert.Contains(registros, r => r.IdLicencia == 1);
                Assert.Contains(registros, r => r.IdLicencia == 2);
            }
        }

        [Fact]
        public async Task CrearLabor_UnidadInexistente_DevuelveBadRequestYNoRegistraClave()
        {
            _unidadMedidaService.Setup(s => s.GetByIdAsync(99)).ReturnsAsync((UnidadMedida?)null);
            var vm = CrearVm("clave-unidad-invalida");
            vm.DatosEspecificos!.IdUnidadSuperficie = 99;

            var fallo = LeerBadRequest(await _controller.CrearLabor(vm));

            Assert.False(fallo.Success);
            Assert.Contains("unidad de medida", fallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_CampaniaFinalizada_DevuelveBadRequestYNoRegistraClave()
        {
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 1,
                    Nombre = "2026/27",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Finalizada
                }));

            var fallo = LeerBadRequest(await _controller.CrearLabor(CrearVm("clave-campania-finalizada")));

            Assert.False(fallo.Success);
            Assert.Contains("finalizada o cancelada", fallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task CrearLabor_LoteDeOtraCampania_DevuelveBadRequestYNoRegistraClave()
        {
            _loteService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote
                {
                    Id = 1,
                    Nombre = "Lote ajeno",
                    IdLicencia = 1,
                    IdCampania = 2
                }));

            var fallo = LeerBadRequest(await _controller.CrearLabor(CrearVm("clave-lote-ajeno")));

            Assert.False(fallo.Success);
            Assert.Contains("lote no existe o no pertenece", fallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        // ============================================================
        // Edición / eliminación idempotente (cola offline v2)
        // ============================================================

        private static ActividadRapidaVM CrearVmEdicion(string? clave = null) => new()
        {
            IdLabor = 5,
            IdLote = 1,
            Fecha = TimeHelper.GetArgentinaTime(),
            LotesIds = new List<int> { 1 },
            TipoIdActividad = (int)TipoActividadEnum.Siembra,
            ClaveIdempotencia = clave,
            Observacion = "Editada",
            DatosEspecificos = new DatosEspecificosVM
            {
                IdCultivo = 1,
                Costo = 50m
            }
        };

        private void ConfigurarClaveQuery(string clave)
        {
            _controller.ControllerContext.HttpContext.Request.QueryString =
                new QueryString("?claveIdempotencia=" + Uri.EscapeDataString(clave));
        }

        private void ConfigurarUpdateExitoso()
        {
            _actividadService
                .Setup(s => s.UpdateActividadAsync(It.IsAny<ILabor>()))
                .ReturnsAsync((ILabor labor) => OperationResult<ILabor>.SuccessResult(labor));
        }

        [Fact]
        public async Task EditarLabor_ConMismaClaveDosVeces_ActualizaUnaVezYDevuelveSincronizada()
        {
            ConfigurarUpdateExitoso();
            var vm = CrearVmEdicion("clave-edit-1");

            var primero = LeerRespuesta(await _controller.EditarLabor(vm));
            var segundo = LeerRespuesta(await _controller.EditarLabor(vm));

            Assert.True(primero.Success);
            Assert.Equal("Labor actualizada correctamente.", primero.Message);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            _actividadService.Verify(
                s => s.UpdateActividadAsync(It.IsAny<ILabor>()), Times.Once);

            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(TiposOperacionIdempotente.LaborActualizar, registro.Tipo);
            Assert.Equal("clave-edit-1", registro.ClaveIdempotencia);
            Assert.Null(registro.IdResultado);
            Assert.Equal(1, registro.IdLicencia);
        }

        [Fact]
        public async Task EditarLabor_SinClave_ActualizaYDevuelveOk()
        {
            ConfigurarUpdateExitoso();

            var resultado = LeerRespuesta(await _controller.EditarLabor(CrearVmEdicion()));

            Assert.True(resultado.Success);
            Assert.Equal("Labor actualizada correctamente.", resultado.Message);
            _actividadService.Verify(
                s => s.UpdateActividadAsync(It.IsAny<ILabor>()), Times.Once);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task EditarLabor_SinClave_NotFound_Devuelve404()
        {
            _actividadService.Setup(s => s.UpdateActividadAsync(It.IsAny<ILabor>()))
                .ReturnsAsync(OperationResult<ILabor>.Failure("La labor no existe", "NOT_FOUND"));

            var result = await _controller.EditarLabor(CrearVmEdicion());

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("La labor no existe", response.Message);
        }

        [Fact]
        public async Task EditarLabor_SinClave_Validation_DevuelveBadRequest()
        {
            _actividadService.Setup(s => s.UpdateActividadAsync(It.IsAny<ILabor>()))
                .ReturnsAsync(OperationResult<ILabor>.Failure("Datos inválidos", "VALIDATION_ERROR"));

            var result = await _controller.EditarLabor(CrearVmEdicion());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Datos inválidos", response.Message);
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("SAVE_FAILED", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("TIMEOUT", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("TRANSIENT_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task EditarLabor_ConClave_CuandoServicioFalla_MapeaEstadoYRevierteClave(
            string errorCode,
            int status)
        {
            _actividadService.Setup(s => s.UpdateActividadAsync(It.IsAny<ILabor>()))
                .ReturnsAsync(OperationResult<ILabor>.Failure("Error controlado", errorCode));

            var result = await _controller.EditarLabor(CrearVmEdicion("clave-edit-falla"));

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<int>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task EditarLabor_ConClaveVacia_DevuelveBadRequest()
        {
            var result = await _controller.EditarLabor(CrearVmEdicion(""));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("clave de idempotencia", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task EditarLabor_ModelStateInvalido_DevuelveBadRequest()
        {
            _controller.ModelState.AddModelError("Fecha", "Fecha inválida");

            var result = await _controller.EditarLabor(CrearVmEdicion("clave-modelo"));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("error", response.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task EditarLabor_ServicioLanzaExcepcion_DevuelveBadRequest()
        {
            _actividadService.Setup(s => s.UpdateActividadAsync(It.IsAny<ILabor>()))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await _controller.EditarLabor(CrearVmEdicion());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ah ocurrido un error", response.Message);
        }

        [Fact]
        public async Task Delete_ConMismaClaveDosVeces_EliminaUnaVezYDevuelveSincronizada()
        {
            _actividadService.Setup(s => s.EliminarActividadAsync(5, TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.SuccessResult());

            var primero = LeerRespuesta(
                await _controller.Delete(5, (int)TipoActividadEnum.Siembra, "clave-delete-labor"));
            var segundo = LeerRespuesta(
                await _controller.Delete(5, (int)TipoActividadEnum.Siembra, "clave-delete-labor"));

            Assert.True(primero.Success);
            Assert.Equal("Labor eliminada correctamente", primero.Message);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            _actividadService.Verify(
                s => s.EliminarActividadAsync(5, TipoActividadEnum.Siembra), Times.Once);

            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(TiposOperacionIdempotente.LaborEliminar, registro.Tipo);
            Assert.Equal("clave-delete-labor", registro.ClaveIdempotencia);
            Assert.Null(registro.IdResultado);
        }

        [Fact]
        public async Task Delete_SinClave_Exitoso_DevuelveOk()
        {
            _actividadService.Setup(s => s.EliminarActividadAsync(5, TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.SuccessResult());

            var resultado = LeerRespuesta(await _controller.Delete(5, (int)TipoActividadEnum.Siembra));

            Assert.True(resultado.Success);
            Assert.Equal("Labor eliminada correctamente", resultado.Message);
            _actividadService.Verify(
                s => s.EliminarActividadAsync(5, TipoActividadEnum.Siembra), Times.Once);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task Delete_SinClave_CuandoServicioFalla_MapeaEstado(string errorCode, int status)
        {
            _actividadService.Setup(s => s.EliminarActividadAsync(5, TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.Failure("Error controlado", errorCode));

            var result = await _controller.Delete(5, (int)TipoActividadEnum.Siembra);

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<int>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task Delete_ConClave_CuandoServicioFalla_MapeaEstadoYRevierteClave(
            string errorCode,
            int status)
        {
            _actividadService.Setup(s => s.EliminarActividadAsync(5, TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.Failure("Error controlado", errorCode));

            var result = await _controller.Delete(
                5, (int)TipoActividadEnum.Siembra, "clave-delete-falla");

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<int>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Delete_ConClaveVacia_DevuelveBadRequest()
        {
            var result = await _controller.Delete(5, (int)TipoActividadEnum.Siembra, "");

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("clave de idempotencia", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Delete_ServicioLanzaExcepcion_DevuelveBadRequest()
        {
            _actividadService.Setup(s => s.EliminarActividadAsync(5, TipoActividadEnum.Siembra))
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await _controller.Delete(5, (int)TipoActividadEnum.Siembra);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Ah ocurrido un error", response.Message);
        }
    }
}
