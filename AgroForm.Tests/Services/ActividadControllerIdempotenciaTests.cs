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
        public async Task CrearLabor_CuandoGuardarFalla_RevierteClaveYElReintentoFunciona()
        {
            _actividadService.Reset();
            _actividadService.SetupSequence(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("Lote inválido", "VALIDATION_ERROR"))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var falloResult = await _controller.CrearLabor(CrearVm("clave-labor-reintento"));
            var falloObject = Assert.IsAssignableFrom<ObjectResult>(falloResult);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, falloObject.StatusCode);
            var fallo = Assert.IsType<GenericResponse<int>>(falloObject.Value);

            Assert.False(fallo.Success);
            Assert.Equal("Lote inválido", fallo.Message);
            Assert.Equal(0, await DbContext.OperacionesIdempotentes.CountAsync());

            var reintento = LeerRespuesta(await _controller.CrearLabor(CrearVm("clave-labor-reintento")));

            Assert.True(reintento.Success);
            _actividadService.Verify(
                s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Exactly(2));
            Assert.Equal(1, await DbContext.OperacionesIdempotentes.CountAsync());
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
    }
}
