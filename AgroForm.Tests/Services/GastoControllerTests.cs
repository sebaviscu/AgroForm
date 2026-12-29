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
using System.Security.Claims;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class GastoControllerTests
    {
        private readonly Mock<IGastoService> _service = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<IOperacionIdempotenteService> _idempotenciaService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly GastoController _controller;

        public GastoControllerTests()
        {
            _controller = new GastoController(
                Mock.Of<ILogger<GastoController>>(),
                _service.Object,
                _monedaService.Object,
                _actividadService.Object,
                _idempotenciaService.Object,
                _campaniaService.Object);

            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 1,
                    Nombre = "2026/27",
                    IdLicencia = 1,
                    EstadosCampania = EstadosCamapaña.EnCurso
                }));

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
                    ControllerName = nameof(GastoController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task Create_EnDolares_DebeCalcularCostosYAsignarCampania()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.SuccessResult(new Gasto
                {
                    Id = 1,
                    IdLicencia = 1,
                    IdCampania = 1
                }));

            var result = await _controller.Create(new GastoVM
            {
                TipoGasto = TipoGastoEnum.Combustible,
                Observacion = "Nafta",
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Costo = 10m,
                EsDolar = true
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(1, response.Object!.Id);
            Assert.Equal(1, response.Object.IdCampania);
            _service.Verify(s => s.CreateAsync(It.Is<Gasto>(g =>
                g.CostoARS == 10000m &&
                g.CostoUSD == 10m &&
                g.IdMoneda == (int)Monedas.DolarOficial &&
                g.IdCampania == 1)), Times.Once);
        }

        [Fact]
        public async Task Create_EnPesos_AsignaMonedaPeso()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1, Nombre = "Peso", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.SuccessResult(new Gasto { Id = 1 }));

            var result = await _controller.Create(new GastoVM
            {
                TipoGasto = TipoGastoEnum.Otros,
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Costo = 1500m,
                EsDolar = false
            });

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(1, response.Object!.Id);
            _service.Verify(s => s.CreateAsync(It.Is<Gasto>(g =>
                g.IdMoneda == (int)Monedas.Peso &&
                g.CostoARS == 1500m &&
                g.CostoUSD == 1.5m)), Times.Once);
        }

        [Fact]
        public async Task GetGatosIndex_DebeUnirLaboresYGastos()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, null, null))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>
                {
                    new()
                    {
                        Id = 1,
                        TipoActividad = "Siembra",
                        Fecha = TimeHelper.GetArgentinaTime(),
                        Costo = 100m,
                        CostoARS = 100m
                    }
                }));
            _service.Setup(s => s.GetAllByCamapniaAsync())
                .ReturnsAsync(OperationResult<List<Gasto>>.SuccessResult(new List<Gasto>
                {
                    new()
                    {
                        Id = 2,
                        TipoGasto = TipoGastoEnum.Otros,
                        Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                        Costo = 50m,
                        CostoARS = 50m,
                        IdLicencia = 1,
                        IdCampania = 1
                    }
                }));

            var result = await _controller.GetGatosIndex();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoDto>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(2, response.ListObject!.Count);
        }

        private static GastoVM CrearGastoVm(string? clave = null) => new()
        {
            TipoGasto = TipoGastoEnum.Combustible,
            Observacion = "Nafta",
            Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
            Costo = 10m,
            EsDolar = true,
            ClaveIdempotencia = clave
        };

        private void ConfigurarGastoCreado(int id = 5)
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync((Gasto g) =>
                {
                    g.Id = id;
                    g.IdLicencia = 1;
                    g.IdCampania = 1;
                    return OperationResult<Gasto>.SuccessResult(g);
                });
        }

        private void ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<GastoVM>> resultado)
        {
            _idempotenciaService
                .Setup(s => s.EjecutarConIdempotenciaAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<Func<Task<OperationResult<GastoVM>>>>(),
                    It.IsAny<Func<GastoVM, int?>?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(resultado);
        }

        [Fact]
        public async Task Create_SinClave_NoLlamaAlServicioDeIdempotencia()
        {
            ConfigurarGastoCreado();

            var result = await _controller.Create(CrearGastoVm());

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(5, response.Object!.Id);
            _service.Verify(s => s.CreateAsync(It.IsAny<Gasto>()), Times.Once);
            _idempotenciaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Create_ClaveServicioFalla_DevuelveBadRequest()
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<GastoVM>>.Failure(
                "La clave de idempotencia no puede superar los 64 caracteres.", "VALIDATION_ERROR"));

            var result = await _controller.Create(CrearGastoVm(new string('a', 65)));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("64", response.Message);
            _service.Verify(s => s.CreateAsync(It.IsAny<Gasto>()), Times.Never);
        }

        [Fact]
        public async Task Create_ClaveYaSincronizada_DevuelveSuccessSinCrear()
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<GastoVM>>.SuccessResult(
                new IdempotenciaResultado<GastoVM> { YaSincronizada = true }));

            var result = await _controller.Create(CrearGastoVm("clave-1"));

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Operación ya sincronizada.", response.Message);
            Assert.NotNull(response.Object);
            Assert.Equal(0, response.Object!.Id);
            _service.Verify(s => s.CreateAsync(It.IsAny<Gasto>()), Times.Never);
        }

        [Fact]
        public async Task Create_ClaveNuevaExitosa_DevuelveResultadoCreado()
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<GastoVM>>.SuccessResult(
                new IdempotenciaResultado<GastoVM>
                {
                    YaSincronizada = false,
                    Data = new GastoVM { Id = 25 }
                }));

            var result = await _controller.Create(CrearGastoVm("clave-nueva"));

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Registro creado correctamente", response.Message);
            Assert.Equal(25, response.Object!.Id);
            _idempotenciaService.Verify(s => s.EjecutarConIdempotenciaAsync(
                "clave-nueva",
                TiposOperacionIdempotente.Gasto,
                It.IsAny<Func<Task<OperationResult<GastoVM>>>>(),
                It.IsAny<Func<GastoVM, int?>?>(),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Create_CampaniaInexistente_DevuelveBadRequest()
        {
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.Failure("No existe una Campaña en curso", "NOT_FOUND"));

            var result = await _controller.Create(CrearGastoVm());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("No existe una Campaña en curso", response.Message);
            _service.Verify(s => s.CreateAsync(It.IsAny<Gasto>()), Times.Never);
        }

        [Theory]
        [InlineData(EstadosCamapaña.Finalizada)]
        [InlineData(EstadosCamapaña.Cancelada)]
        public async Task Create_CampaniaFinalizadaOCancelada_DevuelveBadRequest(EstadosCamapaña estado)
        {
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(new Campania
                {
                    Id = 1,
                    Nombre = "2026/27",
                    IdLicencia = 1,
                    EstadosCampania = estado
                }));

            var result = await _controller.Create(CrearGastoVm());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("finalizada o cancelada", response.Message);
            _service.Verify(s => s.CreateAsync(It.IsAny<Gasto>()), Times.Never);
        }

        [Theory]
        [InlineData("DATABASE_ERROR")]
        [InlineData("SAVE_FAILED")]
        [InlineData("TIMEOUT")]
        [InlineData("TRANSIENT_ERROR")]
        public async Task Create_ErrorTransitorioDeIdempotencia_Devuelve503(string errorCode)
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<GastoVM>>.Failure(
                "Error transitorio", errorCode));

            var result = await _controller.Create(CrearGastoVm("clave-transitoria"));

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<GastoVM>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error transitorio", response.Message);
            _service.Verify(s => s.CreateAsync(It.IsAny<Gasto>()), Times.Never);
        }

        [Fact]
        public async Task Create_SinClave_CuandoServicioDevuelveDatabaseError_Devuelve503()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.Failure("No se pudo insertar.", "DATABASE_ERROR"));

            var result = await _controller.Create(CrearGastoVm());

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<GastoVM>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo insertar.", response.Message);
        }

        [Fact]
        public async Task Create_SinClave_CuandoServicioDevuelveValidationError_Devuelve400()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ReturnsAsync(OperationResult<Gasto>.Failure("Dato inválido", "VALIDATION_ERROR"));

            var result = await _controller.Create(CrearGastoVm());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<GastoVM>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Dato inválido", response.Message);
        }

        [Fact]
        public async Task Create_CuandoServicioLanzaExcepcionInesperada_Devuelve500()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ThrowsAsync(new InvalidOperationException("detalle interno"));

            var result = await _controller.Create(CrearGastoVm());

            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<object>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo crear el gasto.", response.Message);
            Assert.DoesNotContain("detalle", response.Message);
        }

        [Fact]
        public async Task Create_CuandoServicioLanzaAccessViolation_SePropaga()
        {
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _service.Setup(s => s.CreateAsync(It.IsAny<Gasto>()))
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.Create(CrearGastoVm()));
        }
    }
}
