using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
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
    public class GastoControllerIdempotenciaTests : ServiceTestBase
    {
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly IGastoService _gastoService;
        private readonly IMonedaService _monedaService;
        private readonly IOperacionIdempotenteService _idempotenciaService;
        private readonly GastoController _controller;

        public GastoControllerIdempotenciaTests()
        {
            _gastoService = GetService<IGastoService>();
            _monedaService = GetService<IMonedaService>();
            _idempotenciaService = new OperacionIdempotenteService(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<OperacionIdempotenteService>>(),
                GetService<IUserContext>());
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 1,
                    Nombre = "2026/27",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso
                }));

            _controller = new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                _gastoService,
                _monedaService,
                _actividadService.Object,
                _idempotenciaService,
                _campaniaService.Object);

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
                    ControllerName = nameof(GastoController),
                    ActionName = nameof(GastoController.Create)
                }
            };
        }

        private async Task SembrarMonedaAsync()
        {
            await AddTestDataAsync(new Moneda
            {
                Id = 1,
                Codigo = "ARS",
                Nombre = "Peso",
                Simbolo = "$",
                TipoCambioReferencia = 1m
            });
        }

        private static GastoVM CrearVm(string? clave = null, string observacion = "Nafta") => new()
        {
            TipoGasto = TipoGastoEnum.Combustible,
            Observacion = observacion,
            Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
            Costo = 100m,
            EsDolar = false,
            ClaveIdempotencia = clave
        };

        private static GenericResponse<GastoVM> LeerRespuesta(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            return Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
        }

        [Fact]
        public async Task Create_ConMismaClaveDosVeces_NoDuplicaGastoYDevuelveSuccessSincronizada()
        {
            await SembrarMonedaAsync();
            var vm = CrearVm("clave-gasto-1");

            var primero = LeerRespuesta(await _controller.Create(vm));
            var idPrimero = primero.Object!.Id;
            var segundo = LeerRespuesta(await _controller.Create(vm));

            Assert.True(primero.Success);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            Assert.True(idPrimero > 0);
            Assert.Equal(1, await DbContext.Gastos.CountAsync());

            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(1, registro.IdLicencia);
            Assert.Equal("clave-gasto-1", registro.ClaveIdempotencia);
            Assert.Equal(TiposOperacionIdempotente.Gasto, registro.Tipo);
            Assert.Equal(idPrimero, registro.IdResultado);
            Assert.Equal("testuser", registro.RegistrationUser);
        }

        [Fact]
        public async Task Create_ConClavesDistintas_CreaDosGastos()
        {
            await SembrarMonedaAsync();

            LeerRespuesta(await _controller.Create(CrearVm("clave-gasto-a", "Nafta A")));
            LeerRespuesta(await _controller.Create(CrearVm("clave-gasto-b", "Nafta B")));

            Assert.Equal(2, await DbContext.Gastos.CountAsync());
            Assert.Equal(2, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Create_SinClave_MantieneComportamientoYNoRegistraIdempotencia()
        {
            await SembrarMonedaAsync();

            LeerRespuesta(await _controller.Create(CrearVm(observacion: "Sin clave 1")));
            LeerRespuesta(await _controller.Create(CrearVm(observacion: "Sin clave 2")));

            Assert.Equal(2, await DbContext.Gastos.CountAsync());
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Create_DescartaIdLicenciaYAuditoriaDelPayloadYConservaTenant()
        {
            await SembrarMonedaAsync();
            var vm = CrearVm("clave-gasto-tenant");
            vm.RegistrationUser = "atacante";
            vm.RegistrationDate = new DateTime(2000, 1, 1);
            vm.IdCampania = 77;

            var respuesta = LeerRespuesta(await _controller.Create(vm));

            Assert.True(respuesta.Success);
            var gasto = await DbContext.Gastos.SingleAsync();
            Assert.Equal(1, gasto.IdLicencia);
            Assert.Equal(1, gasto.IdCampania);
            Assert.Equal("testuser", gasto.RegistrationUser);
            Assert.True(gasto.RegistrationDate > new DateTime(2020, 1, 1));

            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(1, registro.IdLicencia);
            Assert.Equal(TiposOperacionIdempotente.Gasto, registro.Tipo);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task Create_ClaveVaciaOBlancos_DevuelveBadRequestSinCrear(string clave)
        {
            await SembrarMonedaAsync();

            var result = await _controller.Create(CrearVm(clave));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("clave de idempotencia", response.Message);
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Create_CampaniaFinalizada_DevuelveBadRequestYNoRegistraClave()
        {
            await SembrarMonedaAsync();
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 1,
                    Nombre = "2026/27",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.Finalizada
                }));

            var result = await _controller.Create(CrearVm("clave-campania-finalizada"));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("finalizada o cancelada", response.Message);
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Create_CuandoServicioFalla_RevierteClaveYReintentoFunciona()
        {
            await SembrarMonedaAsync();
            var gastoService = new Mock<IGastoService>();
            var llamadas = 0;
            gastoService.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync((Gasto g) =>
                {
                    llamadas++;
                    if (llamadas == 1)
                        return OperationResult<Gasto>.Failure("Error de prueba", "VALIDATION_ERROR");

                    g.Id = 77;
                    return OperationResult<Gasto>.SuccessResult(g);
                });
            var controller = new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                gastoService.Object,
                _monedaService,
                _actividadService.Object,
                _idempotenciaService,
                _campaniaService.Object)
            {
                ControllerContext = _controller.ControllerContext
            };
            var vm = CrearVm("clave-gasto-mock-fallo");

            var fallo = await controller.Create(vm);

            var bad = Assert.IsType<BadRequestObjectResult>(fallo);
            var responseFallo = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(responseFallo.Success);
            Assert.Equal("Error de prueba", responseFallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());

            var reintento = LeerRespuesta(await controller.Create(vm));

            Assert.True(reintento.Success);
            Assert.Equal(77, reintento.Object!.Id);
            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(77, registro.IdResultado);
            Assert.Equal("clave-gasto-mock-fallo", registro.ClaveIdempotencia);
            gastoService.Verify(s => s.CreateAsync(It.IsAny<Gasto>()), Times.Exactly(2));
        }

        [Fact]
        public async Task Create_CuandoServicioDevuelveDatabaseError_Devuelve503YRevierteClave()
        {
            await SembrarMonedaAsync();
            var gastoService = new Mock<IGastoService>();
            gastoService.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.Failure("No se pudo guardar.", "DATABASE_ERROR"));
            var controller = new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                gastoService.Object,
                _monedaService,
                _actividadService.Object,
                _idempotenciaService,
                _campaniaService.Object)
            {
                ControllerContext = _controller.ControllerContext
            };
            var vm = CrearVm("clave-gasto-transitoria");

            var fallo = await controller.Create(vm);

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(fallo);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<GastoVM>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo guardar.", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Create_MismaClaveDeOtraLicencia_NoSeConsideraYaSincronizada()
        {
            await SembrarMonedaAsync();
            await AddTestDataAsync(new OperacionIdempotente
            {
                Id = 99,
                IdLicencia = 2,
                ClaveIdempotencia = "clave-gasto-compartida",
                Tipo = TiposOperacionIdempotente.Gasto,
                Fecha = TimeHelper.GetArgentinaTime(),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            var vm = CrearVm("clave-gasto-compartida");
            var primero = LeerRespuesta(await _controller.Create(vm));
            var segundo = LeerRespuesta(await _controller.Create(vm));

            Assert.True(primero.Success);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            Assert.Equal(1, await DbContext.Gastos.CountAsync());

            using (TenantAccessor.BeginSystemScope("verificar idempotencia entre licencias"))
            {
                var registros = await DbContext.OperacionesIdempotentes
                    .Where(o => o.ClaveIdempotencia == "clave-gasto-compartida")
                    .ToListAsync();
                Assert.Equal(2, registros.Count);
                Assert.Contains(registros, r => r.IdLicencia == 1);
                Assert.Contains(registros, r => r.IdLicencia == 2);
            }
        }

        // ============================================================
        // Update / Delete idempotentes (cola offline v2)
        // ============================================================

        private async Task SembrarGastoAsync(int id = 5, string observacion = "Original")
        {
            await AddTestDataAsync(new Gasto
            {
                Id = id,
                IdLicencia = 1,
                IdCampania = 1,
                IdMoneda = (int)Monedas.Peso,
                TipoGasto = TipoGastoEnum.Combustible,
                Observacion = observacion,
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Costo = 10m,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
        }

        private GastoController CrearControllerConServicios(
            IGastoService service,
            IMonedaService? monedaService = null)
        {
            return new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                service,
                monedaService ?? _monedaService,
                _actividadService.Object,
                _idempotenciaService,
                _campaniaService.Object)
            {
                ControllerContext = _controller.ControllerContext
            };
        }

        private static void ConfigurarClaveQuery(GastoController controller, string? clave)
        {
            controller.ControllerContext.HttpContext.Request.QueryString = clave == null
                ? QueryString.Empty
                : new QueryString("?claveIdempotencia=" + Uri.EscapeDataString(clave));
        }

        private static GastoVM CrearVmGasto(
            int id,
            string? clave = null,
            string observacion = "Editado",
            decimal costo = 20m) => new()
            {
                Id = id,
                TipoGasto = TipoGastoEnum.Combustible,
                Observacion = observacion,
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Costo = costo,
                EsDolar = false,
                ClaveIdempotencia = clave
            };

        [Fact]
        public async Task Update_ConMismaClaveDosVeces_ActualizaUnaVezYDevuelveSincronizada()
        {
            await SembrarMonedaAsync();
            await SembrarGastoAsync(5);
            var vm = CrearVmGasto(5, "clave-update-gasto");

            var primero = LeerRespuesta(await _controller.Update(vm));
            var primerMensaje = primero.Message;
            var primerObjeto = primero.Object;
            var primerEstado = primero.Success;
            vm.Observacion = "Segundo intento";
            var segundo = LeerRespuesta(await _controller.Update(vm));

            Assert.True(primerEstado);
            Assert.Equal("Registro actualizado correctamente", primerMensaje);
            Assert.Equal(5, primerObjeto!.Id);
            Assert.Equal("Editado", primerObjeto.Observacion);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            Assert.Equal(5, segundo.Object!.Id);

            var guardado = await DbContext.Gastos.SingleAsync();
            Assert.Equal("Editado", guardado.Observacion);
            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(TiposOperacionIdempotente.GastoActualizar, registro.Tipo);
            Assert.Equal("clave-update-gasto", registro.ClaveIdempotencia);
            Assert.Equal(5, registro.IdResultado);
            Assert.Equal(1, registro.IdLicencia);
            Assert.Equal("testuser", registro.RegistrationUser);
        }

        [Fact]
        public async Task Update_SinClave_ActualizaYDevuelveOk()
        {
            await SembrarMonedaAsync();
            await SembrarGastoAsync(5);

            var resultado = LeerRespuesta(await _controller.Update(CrearVmGasto(5)));

            Assert.True(resultado.Success);
            Assert.Equal("Registro actualizado correctamente", resultado.Message);
            Assert.Equal("Editado", (await DbContext.Gastos.SingleAsync()).Observacion);
        }

        [Fact]
        public async Task Update_SinClave_GastoInexistente_DevuelveNotFound()
        {
            await SembrarMonedaAsync();

            var result = await _controller.Update(CrearVmGasto(999));

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("El registro que intenta actualizar no existe.", response.Message);
        }

        [Theory]
        [InlineData("NOT_FOUND", StatusCodes.Status404NotFound)]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task Update_ConClave_CuandoServicioFalla_MapeaEstadoYRevierteClave(
            string errorCode,
            int status)
        {
            var monedaMock = new Mock<IMonedaService>();
            monedaMock.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1, TipoCambioReferencia = 1m });
            var gastoMock = new Mock<IGastoService>();
            gastoMock.Setup(s => s.UpdateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.Failure("Error controlado", errorCode));
            var controller = CrearControllerConServicios(gastoMock.Object, monedaMock.Object);

            var result = await controller.Update(CrearVmGasto(5, "clave-update-falla"));

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<GastoVM>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Update_ConClaveVacia_DevuelveBadRequestSinActualizar()
        {
            var result = await _controller.Update(CrearVmGasto(5, ""));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("clave de idempotencia", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
        }

        [Theory]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task Update_SinClave_CuandoServicioFalla_MapeaEstado(string errorCode, int status)
        {
            var monedaMock = new Mock<IMonedaService>();
            monedaMock.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1, TipoCambioReferencia = 1m });
            var gastoMock = new Mock<IGastoService>();
            gastoMock.Setup(s => s.UpdateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.Failure("Error controlado", errorCode));
            var controller = CrearControllerConServicios(gastoMock.Object, monedaMock.Object);

            var result = await controller.Update(CrearVmGasto(5));

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<GastoVM>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
        }

        [Fact]
        public async Task Update_SinClave_ConEsDolarTrue_AsignaMonedaDolar()
        {
            await SembrarMonedaAsync();
            await SembrarGastoAsync(5);
            var vm = CrearVmGasto(5);
            vm.EsDolar = true;
            vm.Costo = 10m;

            var resultado = LeerRespuesta(await _controller.Update(vm));

            Assert.True(resultado.Success);
            var guardado = await DbContext.Gastos.SingleAsync();
            Assert.Equal((int)Monedas.DolarOficial, guardado.IdMoneda);
        }

        [Fact]
        public async Task Update_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            var monedaMock = new Mock<IMonedaService>();
            monedaMock.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1, TipoCambioReferencia = 1m });
            var gastoMock = new Mock<IGastoService>();
            gastoMock.Setup(s => s.UpdateAsync(It.IsAny<Gasto>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            var controller = CrearControllerConServicios(gastoMock.Object, monedaMock.Object);

            await Assert.ThrowsAsync<AccessViolationException>(
                () => controller.Update(CrearVmGasto(5)));
        }

        [Fact]
        public async Task Update_CuandoMonedaFalla_Devuelve500()
        {
            var monedaMock = new Mock<IMonedaService>();
            monedaMock.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ThrowsAsync(new InvalidOperationException("detalle interno"));
            var controller = CrearControllerConServicios(_gastoService, monedaMock.Object);

            var result = await controller.Update(CrearVmGasto(5));

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo actualizar el gasto.", response.Message);
        }

        [Fact]
        public async Task Delete_SinClave_EliminaYDevuelveOk()
        {
            await SembrarGastoAsync(5);

            var result = await _controller.Delete(5);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro eliminado correctamente", response.Message);
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
        }

        [Fact]
        public async Task Delete_SinClave_GastoInexistente_DevuelveNotFound()
        {
            var result = await _controller.Delete(999);

            var notFound = Assert.IsType<NotFoundObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(notFound.Value);
            Assert.False(response.Success);
            Assert.Equal("El registro que intenta eliminar no existe.", response.Message);
        }

        [Theory]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("SAVE_FAILED", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("TIMEOUT", StatusCodes.Status503ServiceUnavailable)]
        [InlineData("TRANSIENT_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task Delete_SinClave_CuandoServicioFalla_MapeaEstado(string errorCode, int status)
        {
            var gastoMock = new Mock<IGastoService>();
            gastoMock.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("Error controlado", errorCode));
            var controller = CrearControllerConServicios(gastoMock.Object, Mock.Of<IMonedaService>());

            var result = await controller.Delete(5);

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<GastoVM>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
        }

        [Fact]
        public async Task Delete_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            var gastoMock = new Mock<IGastoService>();
            gastoMock.Setup(s => s.DeleteAsync(5))
                .ThrowsAsync(new AccessViolationException("sin permiso"));
            var controller = CrearControllerConServicios(gastoMock.Object, Mock.Of<IMonedaService>());

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.Delete(5));
        }

        [Fact]
        public async Task Delete_CuandoServicioLanzaExcepcion_Devuelve500()
        {
            var gastoMock = new Mock<IGastoService>();
            gastoMock.Setup(s => s.DeleteAsync(5))
                .ThrowsAsync(new InvalidOperationException("detalle"));
            var controller = CrearControllerConServicios(gastoMock.Object, Mock.Of<IMonedaService>());

            var result = await controller.Delete(5);

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo eliminar el gasto.", response.Message);
        }

        [Fact]
        public async Task Delete_ConMismaClaveDosVeces_EliminaUnaVezYDevuelveSincronizada()
        {
            await SembrarGastoAsync(5);
            ConfigurarClaveQuery(_controller, "clave-delete-gasto");

            var primero = LeerRespuesta(await _controller.Delete(5));
            var primerEstado = primero.Success;
            var primerMensaje = primero.Message;
            var segundo = LeerRespuesta(await _controller.Delete(5));

            Assert.True(primerEstado);
            Assert.Equal("Registro eliminado correctamente", primerMensaje);
            Assert.True(segundo.Success);
            Assert.Equal("Operación ya sincronizada.", segundo.Message);
            Assert.Equal(0, await DbContext.Gastos.CountAsync());
            var registro = await DbContext.OperacionesIdempotentes.SingleAsync();
            Assert.Equal(TiposOperacionIdempotente.GastoEliminar, registro.Tipo);
            Assert.Equal("clave-delete-gasto", registro.ClaveIdempotencia);
            Assert.Null(registro.IdResultado);
        }

        [Fact]
        public async Task Delete_ConClave_GastoInexistente_Devuelve404YNoRegistraClave()
        {
            ConfigurarClaveQuery(_controller, "clave-delete-notfound");

            var primero = await _controller.Delete(999);
            var segundo = await _controller.Delete(999);

            foreach (var result in new[] { primero, segundo })
            {
                var notFound = Assert.IsType<NotFoundObjectResult>(result);
                var response = Assert.IsType<GenericResponse<GastoVM>>(notFound.Value);
                Assert.False(response.Success);
            }
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Fact]
        public async Task Delete_ConClaveVacia_DevuelveBadRequest()
        {
            ConfigurarClaveQuery(_controller, "");

            var result = await _controller.Delete(5);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("clave de idempotencia", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }

        [Theory]
        [InlineData("VALIDATION_ERROR", StatusCodes.Status400BadRequest)]
        [InlineData("DATABASE_ERROR", StatusCodes.Status503ServiceUnavailable)]
        public async Task Delete_ConClave_CuandoServicioFalla_MapeaEstadoYRevierteClave(
            string errorCode,
            int status)
        {
            var gastoMock = new Mock<IGastoService>();
            gastoMock.Setup(s => s.DeleteAsync(5))
                .ReturnsAsync(OperationResult.Failure("Error controlado", errorCode));
            var controller = CrearControllerConServicios(gastoMock.Object, Mock.Of<IMonedaService>());
            ConfigurarClaveQuery(controller, "clave-delete-falla");

            var result = await controller.Delete(5);

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(status, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<GastoVM>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error controlado", response.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());
        }
    }
}
