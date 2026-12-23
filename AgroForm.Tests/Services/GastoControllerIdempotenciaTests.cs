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
    }
}
