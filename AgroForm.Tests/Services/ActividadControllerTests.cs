using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using AgroForm.Web.Controllers;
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
    public class ActividadControllerTests
    {
        private readonly Mock<IActividadService> _actividadService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<IMonedaService> _monedaService = new();
        private readonly Mock<ICampaniaService> _campaniaService = new();
        private readonly Mock<ICicloCultivoService> _cicloService = new();
        private readonly Mock<IUnidadMedidaService> _unidadMedidaService = new();
        private readonly Mock<IOperacionIdempotenteService> _idempotenciaService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly ActividadController _controller;

        public ActividadControllerTests()
        {
            _unidadMedidaService
                .Setup(s => s.GetConfigUnidadesAsync(It.IsAny<int>()))
                .ReturnsAsync(new List<CampoUnidadConfigDto>());

            _controller = new ActividadController(
                Mock.Of<ILogger<ActividadController>>(),
                _actividadService.Object,
                _campoService.Object,
                _monedaService.Object,
                _campaniaService.Object,
                _cicloService.Object,
                _unidadMedidaService.Object,
                _idempotenciaService.Object,
                _loteService.Object);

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
                    ControllerName = nameof(ActividadController),
                    ActionName = "Test"
                }
            };
        }

        [Fact]
        public async Task Index_DebeCargarCamposYLabores()
        {
            var campo = new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                Lotes = new List<Lote>
                {
                    new() { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdLicencia = 1, IdCampania = 1 }
                }
            };
            _campoService.Setup(s => s.GetAllAsync())
                .ReturnsAsync(OperationResult<List<Campo>>.SuccessResult(new List<Campo> { campo }));
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>()));

            var result = await _controller.Index();

            Assert.IsType<ViewResult>(result);
            _actividadService.Verify(s => s.GetLaboresByAsync(1, null, It.IsAny<List<int>>()), Times.Once);
        }

        [Fact]
        public async Task GetRecent_DebeRetornarLasLaboresDeLaCampania()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<List<int>>()))
                .ReturnsAsync(OperationResult<List<LaborDTO>>.SuccessResult(new List<LaborDTO>
                {
                    new() { Id = 1, TipoActividad = "Siembra" }
                }));

            var result = await _controller.GetRecent();

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<LaborDTO>>(ok.Value);
            Assert.True(response.Success);
            var labor = Assert.Single(response.ListObject!);
            Assert.Equal(1, labor.Id);
            Assert.Equal("Siembra", labor.TipoActividad);
        }

        [Fact]
        public async Task GetBy_DebeRetornarLaLaborSolicitada()
        {
            _actividadService.Setup(s => s.GetLaboresByAsync(1, TipoActividadEnum.Siembra))
                .ReturnsAsync(new { Id = 1, TipoActividad = "Siembra" });

            var result = await _controller.GetBy(1, (int)TipoActividadEnum.Siembra);

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<object>>(ok.Value);
            Assert.True(response.Success);
            Assert.NotNull(response.Object);
            _actividadService.Verify(
                s => s.GetLaboresByAsync(1, TipoActividadEnum.Siembra), Times.Once);
        }

        private static ActividadRapidaVM CrearVmConClave(string? clave = null) => new()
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

        private static Campania CrearCampania(EstadosCamapaña estado = EstadosCamapaña.EnCurso) => new()
        {
            Id = 1,
            Nombre = "2026/27",
            IdLicencia = 1,
            EstadosCampania = estado
        };

        private void ConfigurarCampania(EstadosCamapaña estado = EstadosCamapaña.EnCurso)
        {
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.SuccessResult(CrearCampania(estado)));
            _campaniaService.Setup(s => s.UpdateAsync(It.IsAny<Campania>()))
                .ReturnsAsync((Campania c) => OperationResult<Campania>.SuccessResult(c));
        }

        private void ConfigurarLote(Lote? lote)
        {
            _loteService.Setup(s => s.GetByIdAsync(1))
                .ReturnsAsync(lote == null
                    ? OperationResult<Lote>.Failure("No se encontró", "NOT_FOUND")
                    : OperationResult<Lote>.SuccessResult(lote));
        }

        private void ConfigurarCreacionExitosa()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10,
                    IdLote = 1,
                    IdCultivo = 1,
                    IdLicencia = 1,
                    IdCampania = 1
                }));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
        }

        [Fact]
        public async Task CrearLabor_CuandoSiembraEsValida_DebeGuardarLaActividad()
        {
            ConfigurarCreacionExitosa();

            var result = await _controller.CrearLabor(CrearVmConClave());

            AssertCrearLaborOk(result);
            _actividadService.Verify(s => s.SaveActividadAsync(
                It.Is<List<ILabor>>(l => l.Count == 1 && l[0] is Siembra)),
                Times.Once);
            _idempotenciaService.VerifyNoOtherCalls();
        }

        private void ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<bool>> resultado)
        {
            _idempotenciaService
                .Setup(s => s.EjecutarConIdempotenciaAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<Func<Task<OperationResult<bool>>>>(),
                    It.IsAny<Func<bool, int?>?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(resultado);
        }

        [Fact]
        public async Task CrearLabor_ClaveYaSincronizada_DevuelveSuccessSinGuardar()
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<bool>>.SuccessResult(
                new IdempotenciaResultado<bool> { YaSincronizada = true }));

            var result = await _controller.CrearLabor(CrearVmConClave("clave-1"));

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal("Operación ya sincronizada.", response.Message);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
            _idempotenciaService.Verify(s => s.EjecutarConIdempotenciaAsync(
                "clave-1", TiposOperacionIdempotente.Labor,
                It.IsAny<Func<Task<OperationResult<bool>>>>(),
                It.IsAny<Func<bool, int?>?>(),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CrearLabor_ClaveNuevaExitosa_DevuelveOk()
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<bool>>.SuccessResult(
                new IdempotenciaResultado<bool> { YaSincronizada = false, Data = true }));

            var result = await _controller.CrearLabor(CrearVmConClave("clave-nueva"));

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(string.Empty, response.Message);
        }

        [Fact]
        public async Task CrearLabor_ServicioIdempotenciaFallaValidacion_DevuelveBadRequest()
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<bool>>.Failure(
                "Error de validación", "VALIDATION_ERROR"));

            var result = await _controller.CrearLabor(CrearVmConClave("clave-error"));

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Error de validación", response.Message);
        }

        [Theory]
        [InlineData("DATABASE_ERROR")]
        [InlineData("SAVE_FAILED")]
        [InlineData("TIMEOUT")]
        [InlineData("TRANSIENT_ERROR")]
        public async Task CrearLabor_ErrorTransitorioDeIdempotencia_Devuelve503(string errorCode)
        {
            ConfigurarEjecucionIdempotencia(OperationResult<IdempotenciaResultado<bool>>.Failure(
                "Error transitorio", errorCode));

            var result = await _controller.CrearLabor(CrearVmConClave("clave-error"));

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status503ServiceUnavailable, objectResult.StatusCode);
            var response = Assert.IsType<GenericResponse<int>>(objectResult.Value);
            Assert.False(response.Success);
            Assert.Equal("Error transitorio", response.Message);
        }

        [Fact]
        public async Task CrearLabor_SinClave_CuandoGuardarFalla_DevuelveOkSuccessFalse()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("No se pudo guardar", "SAVE_FAILED"));

            var result = await _controller.CrearLabor(CrearVmConClave());

            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.False(response.Success);
            Assert.Equal("No se pudo guardar", response.Message);
            _idempotenciaService.VerifyNoOtherCalls();
        }

        [Theory]
        [InlineData("VALIDATION_ERROR")]
        [InlineData("NOT_FOUND")]
        public async Task CrearLabor_SinClave_CuandoServicioFallaValidacion_DevuelveBadRequest(string errorCode)
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.Failure("Dato inválido", errorCode));

            var result = await _controller.CrearLabor(CrearVmConClave());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Equal("Dato inválido", response.Message);
            _idempotenciaService.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task CrearLabor_SinClave_CamposRequeridosFaltantes_DevuelveBadRequest()
        {
            var escenarios = new[]
            {
                new ActividadRapidaVM(),
                new ActividadRapidaVM
                {
                    Fecha = TimeHelper.GetArgentinaTime(),
                    TipoIdActividad = (int)TipoActividadEnum.Siembra
                },
                new ActividadRapidaVM
                {
                    Fecha = TimeHelper.GetArgentinaTime(),
                    LotesIds = new List<int>(),
                    TipoIdActividad = (int)TipoActividadEnum.Siembra
                },
                new ActividadRapidaVM
                {
                    Fecha = TimeHelper.GetArgentinaTime(),
                    LotesIds = new List<int> { 1 },
                    TipoIdActividad = 0
                }
            };

            foreach (var vm in escenarios)
            {
                var result = await _controller.CrearLabor(vm);

                var bad = Assert.IsType<BadRequestObjectResult>(result);
                var response = Assert.IsType<GenericResponse<int>>(bad.Value);
                Assert.False(response.Success);
                Assert.Contains("Complete todos los campos", response.Message);
            }
        }

        [Fact]
        public async Task CrearLabor_ModelStateInvalido_DevuelveBadRequest()
        {
            _controller.ModelState.AddModelError("ClaveIdempotencia", "Error de modelo");

            var result = await _controller.CrearLabor(CrearVmConClave());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.False(((GenericResponse<int>)bad.Value!).Success);
        }

        [Theory]
        [InlineData(EstadosCamapaña.Finalizada)]
        [InlineData(EstadosCamapaña.Cancelada)]
        public async Task CrearLabor_CampaniaFinalizadaOCancelada_DevuelveBadRequest(EstadosCamapaña estado)
        {
            ConfigurarCampania(estado);
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });

            var result = await _controller.CrearLabor(CrearVmConClave());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("finalizada o cancelada", response.Message);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_CampaniaInexistente_DevuelveBadRequest()
        {
            _campaniaService.Setup(s => s.GetCurrent())
                .ReturnsAsync(OperationResult<Campania>.Failure("No existe una Campaña en curso", "NOT_FOUND"));

            var result = await _controller.CrearLabor(CrearVmConClave());

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("No existe una Campaña en curso", ((GenericResponse<int>)bad.Value!).Message);
        }

        [Fact]
        public async Task CrearLabor_LoteInvalido_DevuelveBadRequest()
        {
            ConfigurarCampania();
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });

            var escenarios = new[]
            {
                OperationResult<Lote>.Failure("No se encontró", "NOT_FOUND"),
                OperationResult<Lote>.SuccessResult(null!),
                OperationResult<Lote>.SuccessResult(new Lote { Id = 1, IdLicencia = 2, IdCampania = 1 }),
                OperationResult<Lote>.SuccessResult(new Lote { Id = 1, IdLicencia = 1, IdCampania = 2 })
            };

            foreach (var escenario in escenarios)
            {
                _loteService.Setup(s => s.GetByIdAsync(1)).ReturnsAsync(escenario);
                var result = await _controller.CrearLabor(CrearVmConClave());

                var bad = Assert.IsType<BadRequestObjectResult>(result);
                var response = Assert.IsType<GenericResponse<int>>(bad.Value);
                Assert.False(response.Success);
                Assert.Contains("lote no existe o no pertenece", response.Message);
            }

            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_CicloCultivoInvalido_DevuelveBadRequest()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });

            var escenarios = new[]
            {
                OperationResult<CicloCultivo>.Failure("No se encontró", "NOT_FOUND"),
                OperationResult<CicloCultivo>.SuccessResult(null!),
                OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo { Id = 10, IdLicencia = 2, IdCampania = 1, IdLote = 1 }),
                OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo { Id = 10, IdLicencia = 1, IdCampania = 2, IdLote = 1 }),
                OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo { Id = 10, IdLicencia = 1, IdCampania = 1, IdLote = 2 })
            };

            foreach (var escenario in escenarios)
            {
                _cicloService.Setup(s => s.GetByIdAsync(10)).ReturnsAsync(escenario);
                var vm = CrearVmConClave();
                vm.IdCicloCultivo = 10;

                var result = await _controller.CrearLabor(vm);

                var bad = Assert.IsType<BadRequestObjectResult>(result);
                var response = Assert.IsType<GenericResponse<int>>(bad.Value);
                Assert.False(response.Success);
                Assert.Contains("ciclo de cultivo no existe o no pertenece", response.Message);
            }
        }

        [Fact]
        public async Task CrearLabor_ConIdCicloCultivoValido_NoBuscaCicloActivo()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.GetByIdAsync(10))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var vm = CrearVmConClave();
            vm.IdCicloCultivo = 10;

            var result = await _controller.CrearLabor(vm);

            AssertCrearLaborOk(result);
            _cicloService.Verify(s => s.ObtenerCicloActivoAsync(It.IsAny<int>(), It.IsAny<EpocaSiembra?>()), Times.Never);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);
        }

        [Fact]
        public async Task CrearLabor_SinCicloActivoEnSiembra_CreaCicloYGuarda()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.Failure("Sin ciclo", "NOT_FOUND"));
            _cicloService.Setup(s => s.CrearCicloAsync(1, 1, null))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo
                {
                    Id = 11, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _cicloService.Setup(s => s.GetByIdAsync(11))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(new CicloCultivo
                {
                    Id = 11, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var result = await _controller.CrearLabor(CrearVmConClave());

            AssertCrearLaborOk(result);
            _cicloService.Verify(s => s.CrearCicloAsync(1, 1, null), Times.Once);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);
        }

        [Fact]
        public async Task CrearLabor_SinCicloActivoEnSiembraYErrorAlCrear_CreaLaborSinCiclo()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.Failure("Sin ciclo", "NOT_FOUND"));
            _cicloService.Setup(s => s.CrearCicloAsync(1, 1, null))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("Error ciclo", "DATABASE_ERROR"));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var result = await _controller.CrearLabor(CrearVmConClave());

            AssertCrearLaborOk(result);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);
        }

        [Fact]
        public async Task CrearLabor_SinCicloActivoEnSiembraSinDatosEspecificos_Devuelve500YNoGuarda()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(null));
            _cicloService.Setup(s => s.CrearCicloAsync(1, 0, null))
                .ReturnsAsync(OperationResult<CicloCultivo>.Failure("Error ciclo", "DATABASE_ERROR"));
            var vm = CrearVmConClave();
            vm.DatosEspecificos = null;

            var result = await _controller.CrearLabor(vm);

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            _cicloService.Verify(s => s.CrearCicloAsync(1, 0, null), Times.Once);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_SinCicloActivoEnOtraLabor_NoCreaCiclo()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(null));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var vm = CrearVmConClave();
            vm.TipoIdActividad = (int)TipoActividadEnum.OtrasLabores;
            vm.DatosEspecificos = null;

            var result = await _controller.CrearLabor(vm);

            AssertCrearLaborOk(result);
            _cicloService.Verify(s => s.CrearCicloAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<EpocaSiembra?>()), Times.Never);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);
        }

        [Fact]
        public async Task CrearLabor_CampaniaPlanificada_LaPasaAEnCurso()
        {
            ConfigurarCampania(EstadosCamapaña.Planificada);
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var result = await _controller.CrearLabor(CrearVmConClave());

            AssertCrearLaborOk(result);
            _campaniaService.Verify(s => s.UpdateAsync(It.Is<Campania>(c => c.EstadosCampania == EstadosCamapaña.EnCurso)), Times.Once);
        }

        [Fact]
        public async Task CrearLabor_UnidadesInvalidas_DevuelveBadRequest()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));

            var unidadInactiva = new UnidadMedida { Id = 99, Nombre = "Inactiva", Activo = false };
            var vmCero = CrearVmConClave();
            vmCero.DatosEspecificos!.IdUnidadSuperficie = 0;
            var resultCero = await _controller.CrearLabor(vmCero);
            Assert.IsType<BadRequestObjectResult>(resultCero);

            _unidadMedidaService.Setup(s => s.GetByIdAsync(99)).ReturnsAsync((UnidadMedida?)null);
            var vmInexistente = CrearVmConClave();
            vmInexistente.DatosEspecificos!.IdUnidadSuperficie = 99;
            var resultInexistente = await _controller.CrearLabor(vmInexistente);
            Assert.IsType<BadRequestObjectResult>(resultInexistente);

            _unidadMedidaService.Setup(s => s.GetByIdAsync(99)).ReturnsAsync(unidadInactiva);
            var vmInactiva = CrearVmConClave();
            vmInactiva.DatosEspecificos!.IdUnidadSuperficie = 99;
            var resultInactiva = await _controller.CrearLabor(vmInactiva);
            Assert.IsType<BadRequestObjectResult>(resultInactiva);

            _unidadMedidaService.Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Siembra))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Superficie",
                        NombrePropiedad = "Superficie",
                        IdUnidadPredeterminada = 6,
                        Unidades = new List<UnidadPermitidaDto>
                        {
                            new() { Id = 6, Nombre = "Hectárea", Sigla = "Ha" }
                        }
                    }
                });
            _unidadMedidaService.Setup(s => s.GetByIdAsync(4))
                .ReturnsAsync(new UnidadMedida { Id = 4, Nombre = "Litro", Activo = true });
            var vmNoPermitida = CrearVmConClave();
            vmNoPermitida.DatosEspecificos!.IdUnidadSuperficie = 4;
            var resultNoPermitida = await _controller.CrearLabor(vmNoPermitida);
            var badNoPermitida = Assert.IsType<BadRequestObjectResult>(resultNoPermitida);
            Assert.Contains("unidad de medida", ((GenericResponse<int>)badNoPermitida.Value!).Message);

            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_UnidadValida_Guarda()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _unidadMedidaService.Setup(s => s.GetByIdAsync(6))
                .ReturnsAsync(new UnidadMedida { Id = 6, Nombre = "Hectárea", Activo = true });
            _unidadMedidaService.Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Siembra))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Superficie",
                        NombrePropiedad = "Superficie",
                        IdUnidadPredeterminada = 6,
                        Unidades = new List<UnidadPermitidaDto>
                        {
                            new() { Id = 6, Nombre = "Hectárea", Sigla = "Ha" }
                        }
                    }
                });
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var vm = CrearVmConClave();
            vm.DatosEspecificos!.IdUnidadSuperficie = 6;

            var result = await _controller.CrearLabor(vm);

            AssertCrearLaborOk(result);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Once);
        }

        [Fact]
        public async Task CrearLabor_UnidadActivaSinConfiguracionPermitida_DevuelveBadRequest()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _unidadMedidaService.Setup(s => s.GetConfigUnidadesAsync(It.IsAny<int>()))
                .ReturnsAsync((List<CampoUnidadConfigDto>)null!);
            _unidadMedidaService.Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(new UnidadMedida { Id = 5, Nombre = "Metro cúbico", Activo = true });

            var vm = CrearVmConClave();
            vm.DatosEspecificos!.IdUnidadSuperficie = 5;

            var result = await _controller.CrearLabor(vm);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("unidad de medida", ((GenericResponse<int>)bad.Value!).Message);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_UnidadDeOtraLabor_DevuelveBadRequest()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            _unidadMedidaService.Setup(s => s.GetByIdAsync(6))
                .ReturnsAsync(new UnidadMedida { Id = 6, Nombre = "Hectárea", Activo = true });
            _unidadMedidaService.Setup(s => s.GetConfigUnidadesAsync((int)TipoActividadEnum.Pulverizacion))
                .ReturnsAsync(new List<CampoUnidadConfigDto>
                {
                    new()
                    {
                        NombreCampo = "Volumen",
                        NombrePropiedad = "Volumen",
                        IdUnidadPredeterminada = 3,
                        Unidades = new List<UnidadPermitidaDto>
                        {
                            new() { Id = 3, Nombre = "Litro por Hectárea", Sigla = "Lt/Ha" }
                        }
                    }
                });

            var vm = CrearVmConClave();
            vm.TipoIdActividad = (int)TipoActividadEnum.Pulverizacion;
            vm.DatosEspecificos = new DatosEspecificosVM { IdUnidadVolumen = 6 };

            var result = await _controller.CrearLabor(vm);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("unidad de medida", ((GenericResponse<int>)bad.Value!).Message);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_MultiLoteConIdCicloCultivo_DevuelveBadRequest()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _loteService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(
                    new Lote { Id = 2, Nombre = "Lote 2", IdLicencia = 1, IdCampania = 1 }));
            var vm = CrearVmConClave();
            vm.LotesIds = new List<int> { 1, 2 };
            vm.IdCicloCultivo = 10;

            var result = await _controller.CrearLabor(vm);

            var bad = Assert.IsType<BadRequestObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(bad.Value);
            Assert.False(response.Success);
            Assert.Contains("ciclo de cultivo", response.Message, StringComparison.OrdinalIgnoreCase);
            _cicloService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
            _actividadService.Verify(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()), Times.Never);
        }

        [Fact]
        public async Task CrearLabor_MultiLoteSinCiclo_ResuelveCicloActivoPorLote()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _loteService.Setup(s => s.GetByIdAsync(2))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(
                    new Lote { Id = 2, Nombre = "Lote 2", IdLicencia = 1, IdCampania = 1 }));
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            var ciclo1 = new CicloCultivo
            {
                Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
            };
            var ciclo2 = new CicloCultivo
            {
                Id = 20, IdLote = 2, IdCultivo = 2, IdLicencia = 1, IdCampania = 1
            };
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(ciclo1));
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(2, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(ciclo2));
            _cicloService.Setup(s => s.GetByIdAsync(10))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(ciclo1));
            _cicloService.Setup(s => s.GetByIdAsync(20))
                .ReturnsAsync(OperationResult<CicloCultivo>.SuccessResult(ciclo2));
            List<ILabor>? actividades = null;
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .Callback<List<ILabor>>(l => actividades = l)
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var vm = CrearVmConClave();
            vm.LotesIds = new List<int> { 1, 2 };

            var result = await _controller.CrearLabor(vm);

            AssertCrearLaborOk(result);
            Assert.NotNull(actividades);
            Assert.Equal(2, actividades!.Count);
            var siembra1 = Assert.IsType<Siembra>(actividades[0]);
            var siembra2 = Assert.IsType<Siembra>(actividades[1]);
            Assert.Equal(1, siembra1.IdLote);
            Assert.Equal(10, siembra1.IdCicloCultivo);
            Assert.Equal(2, siembra2.IdLote);
            Assert.Equal(20, siembra2.IdCicloCultivo);
        }

        [Fact]
        public async Task CrearLabor_PulverizacionYFertilizacion_MapeaCamposDeConsumoDeStock()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 2, Nombre = "Dólar", TipoCambioReferencia = 1000m });
            _cicloService.Setup(s => s.ObtenerCicloActivoAsync(1, It.IsAny<EpocaSiembra?>()))
                .ReturnsAsync(OperationResult<CicloCultivo?>.SuccessResult(new CicloCultivo
                {
                    Id = 10, IdLote = 1, IdCultivo = 1, IdLicencia = 1, IdCampania = 1
                }));
            List<ILabor>? guardadas = null;
            _actividadService.Setup(s => s.SaveActividadAsync(It.IsAny<List<ILabor>>()))
                .Callback<List<ILabor>>(l => guardadas = l)
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var vmPulverizacion = CrearVmConClave();
            vmPulverizacion.TipoIdActividad = (int)TipoActividadEnum.Pulverizacion;
            vmPulverizacion.DatosEspecificos = new DatosEspecificosVM
            {
                IdProductoStock = 7,
                CantidadProductoStock = 3,
                IdDepositoStock = 2,
                CondicionesClimaticas = "Buenas"
            };
            AssertCrearLaborOk(await _controller.CrearLabor(vmPulverizacion));
            var pulverizacion = Assert.IsType<Pulverizacion>(guardadas!.Single());
            Assert.Equal(7, pulverizacion.IdProductoStock);
            Assert.Equal(3m, pulverizacion.CantidadProductoStock);
            Assert.Equal(2, pulverizacion.IdDepositoStock);

            var vmFertilizacion = CrearVmConClave();
            vmFertilizacion.TipoIdActividad = (int)TipoActividadEnum.Fertilizado;
            vmFertilizacion.DatosEspecificos = new DatosEspecificosVM
            {
                IdProductoStock = 8,
                CantidadProductoStock = 4,
                IdDepositoStock = 3
            };
            AssertCrearLaborOk(await _controller.CrearLabor(vmFertilizacion));
            var fertilizacion = Assert.IsType<Fertilizacion>(guardadas!.Single());
            Assert.Equal(8, fertilizacion.IdProductoStock);
            Assert.Equal(4m, fertilizacion.CantidadProductoStock);
            Assert.Equal(3, fertilizacion.IdDepositoStock);

            var vmSiembra = CrearVmConClave();
            vmSiembra.TipoIdActividad = (int)TipoActividadEnum.Siembra;
            vmSiembra.DatosEspecificos = new DatosEspecificosVM
            {
                IdCultivo = 1,
                IdProductoStock = 9,
                CantidadProductoStock = 5,
                IdDepositoStock = 4
            };
            AssertCrearLaborOk(await _controller.CrearLabor(vmSiembra));
            var siembra = Assert.IsType<Siembra>(guardadas!.Single());
            Assert.Equal(9, siembra.IdProductoStock);
            Assert.Equal(5m, siembra.CantidadProductoStock);
            Assert.Equal(4, siembra.IdDepositoStock);
        }

        [Fact]
        public async Task CrearLabor_ServicioLanzaExcepcion_Devuelve500()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ThrowsAsync(new InvalidOperationException("detalle"));

            var result = await _controller.CrearLabor(CrearVmConClave());

            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, objectResult.StatusCode);
            Assert.Equal("Ah ocurrido un error", ((GenericResponse<int>)objectResult.Value!).Message);
        }

        [Fact]
        public async Task CrearLabor_ServicioLanzaAccessViolation_SePropaga()
        {
            ConfigurarCampania();
            ConfigurarLote(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1 });
            _monedaService.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ThrowsAsync(new AccessViolationException("sin permiso"));

            await Assert.ThrowsAsync<AccessViolationException>(() => _controller.CrearLabor(CrearVmConClave()));
        }

        private static GenericResponse<int> AssertCrearLaborOk(IActionResult result)
        {
            var ok = Assert.IsType<OkObjectResult>(result);
            var response = Assert.IsType<GenericResponse<int>>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(string.Empty, response.Message);
            return response;
        }
    }
}
