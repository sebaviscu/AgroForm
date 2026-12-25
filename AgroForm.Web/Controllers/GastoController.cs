using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    public class GastoController : BaseController<Gasto, GastoVM, IGastoService>
    {
        private readonly IMonedaService _monedaService;
        private readonly IActividadService _actividadService;
        private readonly IOperacionIdempotenteService _operacionIdempotenteService;
        private readonly ICampaniaService _campaniaService;

        public GastoController(ILogger<GastoController> logger, IGastoService service, IMonedaService monedaService, IActividadService actividadService, IOperacionIdempotenteService operacionIdempotenteService, ICampaniaService campaniaService)
            : base(logger, service)
        {
            _monedaService = monedaService;
            _actividadService = actividadService;
            _operacionIdempotenteService = operacionIdempotenteService;
            _campaniaService = campaniaService;
        }

        public async Task<IActionResult> Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return View();
        }

        public override async Task<IActionResult> Create([FromBody] GastoVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                if (dto.ClaveIdempotencia != null)
                {
                    var resultado = await _operacionIdempotenteService.EjecutarConIdempotenciaAsync<GastoVM>(
                        dto.ClaveIdempotencia,
                        TiposOperacionIdempotente.Gasto,
                        () => CrearGastoInternoAsync(dto),
                        gasto => gasto.Id,
                        HttpContext.RequestAborted);

                    if (!resultado.Success)
                    {
                        gResponse.Success = false;
                        gResponse.Object = null;
                        gResponse.Message = resultado.ErrorMessage;
                        return EsErrorTransitorio(resultado.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                    }

                    if (resultado.Data!.YaSincronizada)
                    {
                        gResponse.Success = true;
                        gResponse.Object = new GastoVM { Id = resultado.Data.IdResultado ?? 0 };
                        gResponse.Message = "Operación ya sincronizada.";
                        return Ok(gResponse);
                    }

                    gResponse.Success = true;
                    gResponse.Object = resultado.Data.Data;
                    gResponse.Message = "Registro creado correctamente";
                    return Ok(gResponse);
                }

                var campania = await ValidarCampaniaActivaAsync();
                if (!campania.Success)
                {
                    gResponse.Success = false;
                    gResponse.Object = null;
                    gResponse.Message = campania.ErrorMessage;
                    return BadRequest(gResponse);
                }

                await PrepararGastoAsync(dto, campania.Data!.Id);

                var entity = MapEntradaSegura(dto, esAlta: true);
                var result = await _service.CreateAsync(entity);
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Object = null;
                    gResponse.Message = result.ErrorMessage;
                    return EsErrorTransitorio(result.ErrorCode)
                        ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                        : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = Map<Gasto, GastoVM>(result.Data);
                gResponse.Message = "Registro creado correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear el gasto.", "Create");
            }
        }

        private static bool EsErrorTransitorio(string? errorCode)
            => errorCode is "DATABASE_ERROR" or "SAVE_FAILED" or "TIMEOUT" or "TRANSIENT_ERROR";

        private async Task<OperationResult<GastoVM>> CrearGastoInternoAsync(GastoVM dto)
        {
            var campania = await ValidarCampaniaActivaAsync();
            if (!campania.Success)
                return OperationResult<GastoVM>.Failure(campania.ErrorMessage, campania.ErrorCode);

            await PrepararGastoAsync(dto, campania.Data!.Id);

            var entity = MapEntradaSegura(dto, esAlta: true);
            var result = await _service.CreateAsync(entity);
            if (!result.Success)
                return OperationResult<GastoVM>.Failure(result.ErrorMessage, result.ErrorCode);

            return OperationResult<GastoVM>.SuccessResult(Map<Gasto, GastoVM>(result.Data));
        }

        private async Task<OperationResult<Campania>> ValidarCampaniaActivaAsync()
        {
            var campaniaResult = await _campaniaService.GetCurrent();
            if (!campaniaResult.Success)
                return OperationResult<Campania>.Failure(campaniaResult.ErrorMessage, "VALIDATION_ERROR");

            var campania = campaniaResult.Data!;
            if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                || campania.EstadosCampania == EstadosCamapaña.Cancelada)
            {
                return OperationResult<Campania>.Failure(
                    "La campaña activa está finalizada o cancelada; no se pueden cargar gastos.",
                    "VALIDATION_ERROR");
            }

            return OperationResult<Campania>.SuccessResult(campania);
        }

        private async Task PrepararGastoAsync(GastoVM dto, int idCampania)
        {
            var tipoCambioUSD = await _monedaService.ObtenerTipoCambioActualAsync();

            dto.CostoARS = UtilidadService.CalcularCostoARS(dto.Costo, dto.EsDolar, tipoCambioUSD.TipoCambioReferencia);
            dto.CostoUSD = UtilidadService.CalcularCostoUSD(dto.Costo, dto.EsDolar, tipoCambioUSD.TipoCambioReferencia);
            dto.IdMoneda = dto.EsDolar ? (int)Monedas.DolarOficial : (int)Monedas.Peso;
            dto.IdCampania = idCampania;
        }

        public override async Task<IActionResult> Update([FromBody] GastoVM dto)
        {
            var user = ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                if (dto.ClaveIdempotencia != null)
                {
                    var resultado = await _operacionIdempotenteService.EjecutarConIdempotenciaAsync<GastoVM>(
                        dto.ClaveIdempotencia,
                        TiposOperacionIdempotente.GastoActualizar,
                        () => ActualizarGastoInternoAsync(dto, user),
                        gasto => gasto.Id,
                        HttpContext.RequestAborted);

                    if (!resultado.Success)
                    {
                        gResponse.Success = false;
                        gResponse.Object = null;
                        gResponse.Message = resultado.ErrorMessage;
                        return resultado.ErrorCode == "NOT_FOUND"
                            ? NotFound(gResponse)
                            : EsErrorTransitorio(resultado.ErrorCode)
                                ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                                : BadRequest(gResponse);
                    }

                    gResponse.Success = true;
                    if (resultado.Data!.YaSincronizada)
                    {
                        gResponse.Object = new GastoVM { Id = resultado.Data.IdResultado ?? 0 };
                        gResponse.Message = "Operación ya sincronizada.";
                    }
                    else
                    {
                        gResponse.Object = resultado.Data.Data;
                        gResponse.Message = "Registro actualizado correctamente";
                    }
                    return Ok(gResponse);
                }

                var actualizacion = await ActualizarGastoInternoAsync(dto, user);
                if (!actualizacion.Success)
                {
                    gResponse.Success = false;
                    gResponse.Object = null;
                    gResponse.Message = actualizacion.ErrorMessage;
                    return actualizacion.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : EsErrorTransitorio(actualizacion.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = actualizacion.Data;
                gResponse.Message = "Registro actualizado correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo actualizar el gasto.", "Update");
            }
        }

        private async Task<OperationResult<GastoVM>> ActualizarGastoInternoAsync(GastoVM dto, UserAuth user)
        {
            var tipoCambioUSD = await _monedaService.ObtenerTipoCambioActualAsync();

            dto.CostoARS = UtilidadService.CalcularCostoARS(dto.Costo, dto.EsDolar, tipoCambioUSD.TipoCambioReferencia);
            dto.CostoUSD = UtilidadService.CalcularCostoUSD(dto.Costo, dto.EsDolar, tipoCambioUSD.TipoCambioReferencia);
            dto.IdMoneda = dto.EsDolar ? (int)Monedas.DolarOficial : (int)Monedas.Peso;
            dto.IdCampania = user.IdCampaña.GetValueOrDefault();

            var entity = MapEntradaSegura(dto, esAlta: false);
            var result = await _service.UpdateAsync(entity);
            if (!result.Success)
                return OperationResult<GastoVM>.Failure(result.ErrorMessage, result.ErrorCode);

            return OperationResult<GastoVM>.SuccessResult(Map<Gasto, GastoVM>(result.Data));
        }

        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                var claveIdempotencia = HttpContext.Request.Query["claveIdempotencia"].FirstOrDefault();
                if (claveIdempotencia != null)
                {
                    var resultado = await _operacionIdempotenteService.EjecutarConIdempotenciaAsync<bool>(
                        claveIdempotencia,
                        TiposOperacionIdempotente.GastoEliminar,
                        async () =>
                        {
                            var eliminacion = await _service.DeleteAsync(id);
                            return eliminacion.Success
                                ? OperationResult<bool>.SuccessResult(true)
                                : OperationResult<bool>.Failure(eliminacion.ErrorMessage, eliminacion.ErrorCode);
                        },
                        obtenerIdResultado: null,
                        HttpContext.RequestAborted);

                    if (!resultado.Success)
                    {
                        gResponse.Success = false;
                        gResponse.Message = resultado.ErrorMessage;
                        return resultado.ErrorCode == "NOT_FOUND"
                            ? NotFound(gResponse)
                            : EsErrorTransitorio(resultado.ErrorCode)
                                ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                                : BadRequest(gResponse);
                    }

                    gResponse.Success = true;
                    gResponse.Message = resultado.Data!.YaSincronizada
                        ? "Operación ya sincronizada."
                        : "Registro eliminado correctamente";
                    return Ok(gResponse);
                }

                var result = await _service.DeleteAsync(id);
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return result.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : EsErrorTransitorio(result.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Message = "Registro eliminado correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo eliminar el gasto.", "Delete");
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetGatosIndex()
        {
            var gResponse = new GenericResponse<GastoDto>();
            try
            {
                var user = ValidarAutorizacion();

                var acividadesResult = await _actividadService.GetLaboresByAsync(user.IdCampaña);
                if (!acividadesResult.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = acividadesResult.ErrorMessage;
                    return BadRequest(gResponse);
                }

                var gastoDto = acividadesResult.Data.Adapt<List<GastoDto>>();

                var gastosResult = await _service.GetAllByCamapniaAsync();
                if (!gastosResult.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = gastosResult.ErrorMessage;
                    return BadRequest(gResponse);
                }

                var gastos = gastosResult.Data.Adapt<List<GastoDto>>();

                gastoDto.AddRange(gastos);

                gResponse.Success = true;
                gResponse.ListObject = gastoDto.Where(_ => _.Costo > 0).OrderBy(_ => _.Fecha).ToList();
                gResponse.Message = "Lista de gastos correctamente";

                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener gastos");
                gResponse.Success = false;
                gResponse.Message = "Ah ocurrido un error";
                return BadRequest(gResponse);
            }
        }
    }
}
