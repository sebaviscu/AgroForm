using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Web.Models;
using AgroForm.Web.Models.IndexVM;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System.Security.Claims;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class ActividadController : Controller
    {
        private readonly ICampoService _campoService;
        protected readonly ILogger<ActividadController> _logger;
        protected readonly IActividadService _service;
        private readonly IMonedaService _monedaService;
        private readonly ICampaniaService _campaniaService;
        private readonly ICicloCultivoService _cicloCultivoService;
        private readonly IUnidadMedidaService _unidadMedidaService;
        private readonly IOperacionIdempotenteService _operacionIdempotenteService;
        private readonly ILoteService _loteService;
        protected string CurrentUser => HttpContext?.User?.Identity?.Name ?? "Anonimo";

        public ActividadController(ILogger<ActividadController> logger, IActividadService service, ICampoService campoService, IMonedaService monedaService, ICampaniaService campaniaService, ICicloCultivoService cicloCultivoService, IUnidadMedidaService unidadMedidaService, IOperacionIdempotenteService operacionIdempotenteService, ILoteService loteService)
        {
            _logger = logger;
            _service = service;
            _campoService = campoService;
            _monedaService = monedaService;
            _campaniaService = campaniaService;
            _cicloCultivoService = cicloCultivoService;
            _unidadMedidaService = unidadMedidaService;
            _operacionIdempotenteService = operacionIdempotenteService;
            _loteService = loteService;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                var user = ValidarAutorizacion(new[] { Roles.Administrador });

                var campos = await _campoService.GetAllAsync();
                if (!campos.Success)
                {
                    return BadRequest(campos.ErrorMessage);
                }

                var camposList = campos.Data ?? new List<Campo>();
                var idsLotes = camposList.SelectMany(c => c.Lotes).Select(l => l.Id).ToList();

                var actividades = await _service.GetLaboresByAsync(IdCampania: user.IdCampaña, IdsLotes: idsLotes);

                if (!actividades.Success)
                {
                    return BadRequest(actividades.ErrorMessage);
                }

                var vm = new ActividadesIndexVM
                {
                    Campos = camposList.Select(c => new SelectListItem
                    {
                        Value = c.Id.ToString(),
                        Text = c.Nombre
                    }).ToList(),
                    Labores = actividades.Data
                };

                // Agregar opción "TODOS"
                vm.Campos.Insert(0, new SelectListItem { Value = "", Text = "TODOS", Selected = true });

                return View(vm);
            }
            catch (UnauthorizedAccessException)
            {
                return RedirectToAction("Login", "Access");
            }
        }


        [HttpPost]
        public async Task<IActionResult> EditarLabor([FromBody] ActividadRapidaVM model)
        {
            var gResponse = new GenericResponse<int>();
            try
            {
                var user = ValidarAutorizacion(new[] { Roles.Administrador });

                if (!ModelState.IsValid)
                {
                    var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                    gResponse.Success = false;
                    gResponse.Message = $"Ah ocurrido un error: {string.Join(", ", errors)}";
                    return BadRequest(gResponse);
                }

                if (model.ClaveIdempotencia != null)
                {
                    var resultado = await _operacionIdempotenteService.EjecutarConIdempotenciaAsync<bool>(
                        model.ClaveIdempotencia,
                        TiposOperacionIdempotente.LaborActualizar,
                        () => EditarLaborInternoAsync(model, user),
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
                        : "Labor actualizada correctamente.";
                    return Ok(gResponse);
                }

                var actualizacion = await EditarLaborInternoAsync(model, user);
                if (!actualizacion.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = actualizacion.ErrorMessage;
                    return actualizacion.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Message = "Labor actualizada correctamente.";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar labor rápida");
                gResponse.Success = false;
                gResponse.Message = "Ah ocurrido un error";
                return BadRequest(gResponse);
            }
        }

        private async Task<OperationResult<bool>> EditarLaborInternoAsync(ActividadRapidaVM model, UserAuth user)
        {
            var tipoCambioUSD = await _monedaService.ObtenerTipoCambioActualAsync();

            var actividad = await ArmarLaborAsync(model, user, tipoCambioUSD.TipoCambioReferencia, esEdicion: true);

            var result = await _service.UpdateActividadAsync(actividad);

            if (!result.Success)
                return OperationResult<bool>.Failure(result.ErrorMessage, result.ErrorCode);

            return OperationResult<bool>.SuccessResult(true);
        }

        private async Task<ILabor> ArmarLaborAsync(ActividadRapidaVM model, UserAuth user, decimal tipoCambioUSD, bool esEdicion = false)
        {
            ILabor actividad = null;

            switch ((TipoActividadEnum)model.TipoIdActividad)
            {
                case TipoActividadEnum.Siembra:
                    var siembra = new Siembra
                    {
                        Superficie = model.DatosEspecificos?.Superficie,
                        IdUnidadSuperficie = model.DatosEspecificos?.IdUnidadSuperficie,
                        Densidad = model.DatosEspecificos?.Densidad,
                        IdUnidadDensidad = model.DatosEspecificos?.IdUnidadDensidad,
                        IdMetodoSiembra = model.DatosEspecificos?.IdMetodoSiembra,
                        IdCultivo = model.DatosEspecificos?.IdCultivo ?? throw new Exception("Cultivo es requerido para la siembra"),
                        IdProductoStock = model.DatosEspecificos?.IdProductoStock,
                        CantidadProductoStock = model.DatosEspecificos?.CantidadProductoStock,
                        IdDepositoStock = model.DatosEspecificos?.IdDepositoStock
                    };

                    // Calcular SuperficieHa (valor canónico = hectáreas)
                    if (siembra.Superficie.HasValue && siembra.IdUnidadSuperficie.HasValue)
                    {
                        var unidadSuperficie = await _unidadMedidaService.GetByIdAsync(siembra.IdUnidadSuperficie.Value);
                        if (unidadSuperficie != null)
                            siembra.SuperficieHa = UnidadConversionHelper.ACanonico(siembra.Superficie.Value, unidadSuperficie);
                    }

                    // Calcular DensidadSemillaKgHa (valor canónico = kg/ha)
                    if (siembra.Densidad.HasValue && siembra.IdUnidadDensidad.HasValue)
                    {
                        var unidadDensidad = await _unidadMedidaService.GetByIdAsync(siembra.IdUnidadDensidad.Value);
                        if (unidadDensidad != null)
                            siembra.DensidadSemillaKgHa = UnidadConversionHelper.ACanonico(siembra.Densidad.Value, unidadDensidad);
                    }

                    // Obtener Epoca desde el CicloCultivo asociado
                    if (model.IdCicloCultivo.HasValue)
                    {
                        var ciclo = await _cicloCultivoService.GetByIdAsync(model.IdCicloCultivo.Value);
                        if (ciclo?.Data != null)
                            siembra.Epoca = ciclo.Data.Epoca;
                    }

                    actividad = siembra;
                    break;

                case TipoActividadEnum.Riego:
                    var riego = new Riego
                    {
                        HorasRiego = model.DatosEspecificos?.HorasRiego,
                        VolumenAgua = model.DatosEspecificos?.VolumenAgua,
                        IdUnidadVolumenAgua = model.DatosEspecificos?.IdUnidadVolumenAgua,
                        IdMetodoRiego = model.DatosEspecificos?.IdMetodoRiego,
                        IdFuenteAgua = model.DatosEspecificos?.IdFuenteAgua
                    };

                    // Calcular VolumenAguaM3 (valor canónico = metros cúbicos)
                    if (riego.VolumenAgua.HasValue && riego.IdUnidadVolumenAgua.HasValue)
                    {
                        var unidadVolumen = await _unidadMedidaService.GetByIdAsync(riego.IdUnidadVolumenAgua.Value);
                        if (unidadVolumen != null)
                            riego.VolumenAguaM3 = UnidadConversionHelper.ACanonico(riego.VolumenAgua.Value, unidadVolumen);
                    }

                    actividad = riego;
                    break;

                case TipoActividadEnum.Fertilizado:
                    var fertilizacion = new Fertilizacion
                    {
                        Cantidad = model.DatosEspecificos?.Cantidad,
                        IdUnidadCantidad = model.DatosEspecificos?.IdUnidadCantidad,
                        Dosis = model.DatosEspecificos?.Dosis,
                        IdUnidadDosis = model.DatosEspecificos?.IdUnidadDosis,
                        IdNutriente = model.DatosEspecificos?.IdNutriente,
                        IdTipoFertilizante = model.DatosEspecificos?.IdTipoFertilizante,
                        IdMetodoAplicacion = model.DatosEspecificos?.IdMetodoAplicacion,
                        IdProductoStock = model.DatosEspecificos?.IdProductoStock,
                        CantidadProductoStock = model.DatosEspecificos?.CantidadProductoStock,
                        IdDepositoStock = model.DatosEspecificos?.IdDepositoStock
                    };

                    // Calcular CantidadKgHa (valor canónico = kg/ha)
                    if (fertilizacion.Cantidad.HasValue && fertilizacion.IdUnidadCantidad.HasValue)
                    {
                        var unidadCantidad = await _unidadMedidaService.GetByIdAsync(fertilizacion.IdUnidadCantidad.Value);
                        if (unidadCantidad != null)
                            fertilizacion.CantidadKgHa = UnidadConversionHelper.ACanonico(fertilizacion.Cantidad.Value, unidadCantidad);
                    }

                    // Calcular DosisKgHa (valor canónico = kg/ha)
                    if (fertilizacion.Dosis.HasValue && fertilizacion.IdUnidadDosis.HasValue)
                    {
                        var unidadDosis = await _unidadMedidaService.GetByIdAsync(fertilizacion.IdUnidadDosis.Value);
                        if (unidadDosis != null)
                            fertilizacion.DosisKgHa = UnidadConversionHelper.ACanonico(fertilizacion.Dosis.Value, unidadDosis);
                    }

                    actividad = fertilizacion;
                    break;

                case TipoActividadEnum.Pulverizacion:
                    actividad = new Pulverizacion
                    {
                        Volumen = model.DatosEspecificos?.Volumen,
                        IdUnidadVolumen = model.DatosEspecificos?.IdUnidadVolumen,
                        Dosis = model.DatosEspecificos?.Dosis,
                        IdUnidadDosis = model.DatosEspecificos?.IdUnidadDosis,
                        CondicionesClimaticas = model.DatosEspecificos?.CondicionesClimaticas ?? string.Empty,
                        IdProductoAgroquimico = model.DatosEspecificos?.IdProductoAgroquimico,
                        IdProductoStock = model.DatosEspecificos?.IdProductoStock,
                        CantidadProductoStock = model.DatosEspecificos?.CantidadProductoStock,
                        IdDepositoStock = model.DatosEspecificos?.IdDepositoStock
                    };
                    break;

                case TipoActividadEnum.Monitoreo:
                    actividad = new Monitoreo
                    {
                        IdTipoMonitoreo = model.DatosEspecificos?.IdTipoMonitoreo,
                        IdEstadoFenologico = model.DatosEspecificos?.IdEstadoFenologico,
                        IdMonitoreo = model.DatosEspecificos.IdMonitoreo.Value
                    };
                    break;

                case TipoActividadEnum.AnalisisSuelo:
                    actividad = new AnalisisSuelo
                    {
                        ProfundidadCm = model.DatosEspecificos?.ProfundidadCm,
                        PH = model.DatosEspecificos?.PH,
                        MateriaOrganica = model.DatosEspecificos?.MateriaOrganica,
                        Nitrogeno = model.DatosEspecificos?.Nitrogeno,
                        Fosforo = model.DatosEspecificos?.Fosforo,
                        Potasio = model.DatosEspecificos?.Potasio,
                        ConductividadElectrica = model.DatosEspecificos?.ConductividadElectrica,
                        CIC = model.DatosEspecificos?.CIC,
                        Textura = model.DatosEspecificos?.Textura ?? string.Empty,
                        IdLaboratorio = model.DatosEspecificos?.IdLaboratorio

                    };
                    break;

                case TipoActividadEnum.Cosecha:
                    var cosecha = new Cosecha
                    {
                        Rendimiento = model.DatosEspecificos?.Rendimiento,
                        IdUnidadRendimiento = model.DatosEspecificos?.IdUnidadRendimiento,
                        HumedadGrano = model.DatosEspecificos?.HumedadGrano,
                        SuperficieCosechada = model.DatosEspecificos?.SuperficieCosechada,
                        IdUnidadSuperficieCosechada = model.DatosEspecificos?.IdUnidadSuperficieCosechada,
                        IdCultivo = model.DatosEspecificos?.IdCultivo ?? throw new Exception("Cultivo es requerido para la cosecha")
                    };

                    // Calcular RendimientoTonHa (valor canónico = ton/ha)
                    if (cosecha.Rendimiento.HasValue && cosecha.IdUnidadRendimiento.HasValue)
                    {
                        var unidadRendimiento = await _unidadMedidaService.GetByIdAsync(cosecha.IdUnidadRendimiento.Value);
                        if (unidadRendimiento != null)
                            cosecha.RendimientoTonHa = UnidadConversionHelper.ACanonico(cosecha.Rendimiento.Value, unidadRendimiento);
                    }

                    // Calcular SuperficieCosechadaHa (valor canónico = hectáreas)
                    if (cosecha.SuperficieCosechada.HasValue && cosecha.IdUnidadSuperficieCosechada.HasValue)
                    {
                        var unidadSuperficie = await _unidadMedidaService.GetByIdAsync(cosecha.IdUnidadSuperficieCosechada.Value);
                        if (unidadSuperficie != null)
                            cosecha.SuperficieCosechadaHa = UnidadConversionHelper.ACanonico(cosecha.SuperficieCosechada.Value, unidadSuperficie);
                    }

                    actividad = cosecha;
                    break;

                case TipoActividadEnum.OtrasLabores:
                    actividad = new OtraLabor
                    {

                    };
                    break;

                case TipoActividadEnum.Acopio:
                    actividad = new Acopio
                    {
                        Codigo = model.DatosEspecificos?.Codigo ?? string.Empty,
                        TipoAcopio = model.DatosEspecificos?.TipoAcopio ?? TipoAcopio.SiloBolsa,
                        IdCultivo = model.DatosEspecificos?.IdCultivo ?? 0,
                        FechaIngreso = model.DatosEspecificos?.FechaIngreso,
                        CantidadActualTn = model.DatosEspecificos?.CantidadActualTn,
                        CapacidadTotalTn = model.DatosEspecificos?.CapacidadTotalTn,
                        HumedadGrano = model.DatosEspecificos?.HumedadGrano,
                        Estado = model.DatosEspecificos?.Estado ?? string.Empty,
                        Ubicacion = model.DatosEspecificos?.Ubicacion ?? string.Empty,
                        Longitud = model.DatosEspecificos?.Longitud,
                        Diametro = model.DatosEspecificos?.Diametro,
                        FechaEmbolsado = model.DatosEspecificos?.FechaEmbolsado,
                        TipoSilo = model.DatosEspecificos?.TipoSilo,
                        Aireacion = model.DatosEspecificos?.Aireacion,
                        TemperaturaGrano = model.DatosEspecificos?.TemperaturaGrano,
                        Empresa = model.DatosEspecificos?.Empresa,
                        NumeroContrato = model.DatosEspecificos?.NumeroContrato,
                        TarifaAlmacenaje = model.DatosEspecificos?.TarifaAlmacenaje,
                    };
                    break;
            }

            var esDolar = model.DatosEspecificos?.EsDolar == true;
            //actividad.IdUsuario = user.IdUsuario,;
            if (model.IdLabor.HasValue)
                actividad.Id = model.IdLabor.GetValueOrDefault();

            if (!esEdicion)
            {
                actividad.IdCampania = user.IdCampaña.GetValueOrDefault();
                actividad.RegistrationDate = TimeHelper.GetArgentinaTime();
                actividad.RegistrationUser = user.UserName;
                actividad.IdLicencia = user.IdLicencia;
            }

            actividad.Costo = model.DatosEspecificos?.Costo;
            actividad.IdMoneda = esDolar ? (int)Monedas.DolarOficial : (int)Monedas.Peso;
            actividad.Fecha = model.Fecha;
            actividad.IdTipoActividad = model.TipoIdActividad;
            actividad.Observacion = model.Observacion ?? string.Empty;
            actividad.IdLote = model.IdLote ?? throw new Exception("No se envió Id del lote.");

            if (model.IdCicloCultivo.HasValue)
                ((dynamic)actividad).IdCicloCultivo = model.IdCicloCultivo.Value;
            actividad.CostoARS = UtilidadService.CalcularCostoARS(actividad.Costo, esDolar, tipoCambioUSD);
            actividad.CostoUSD = UtilidadService.CalcularCostoUSD(actividad.Costo, esDolar, tipoCambioUSD);

            return actividad;
        }

        [HttpPost]
        public async Task<IActionResult> CrearLabor([FromBody] ActividadRapidaVM model)
        {
            var gResponse = new GenericResponse<int>();
            try
            {
                var user = ValidarAutorizacion(new[] { Roles.Administrador });

                if (model.ClaveIdempotencia != null)
                {
                    var idCreado = 0;
                    var resultado = await _operacionIdempotenteService.EjecutarConIdempotenciaAsync<bool>(
                        model.ClaveIdempotencia,
                        TiposOperacionIdempotente.Labor,
                        () => CrearLaborInternoAsync(model, user, id => idCreado = id),
                        _ => idCreado > 0 ? idCreado : null,
                        HttpContext.RequestAborted);

                    if (!resultado.Success)
                    {
                        gResponse.Success = false;
                        gResponse.Message = resultado.ErrorMessage;
                        return EsErrorTransitorio(resultado.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                    }

                    gResponse.Success = true;
                    gResponse.Object = resultado.Data!.YaSincronizada
                        ? resultado.Data.IdResultado ?? 0
                        : idCreado;
                    gResponse.Message = resultado.Data.YaSincronizada ? "Operación ya sincronizada." : string.Empty;
                    return Ok(gResponse);
                }

                var idNuevo = 0;
                var creacion = await CrearLaborInternoAsync(model, user, id => idNuevo = id);
                gResponse.Success = creacion.Success;
                gResponse.Message = creacion.ErrorMessage;
                if (creacion.Success)
                    gResponse.Object = idNuevo;

                // Compatibilidad con el quick-add existente: un fallo al guardar
                // (no una validación previa) respondía 200 con Success=false.
                return creacion.Success || creacion.ErrorCode == "SAVE_FAILED"
                    ? Ok(gResponse)
                    : BadRequest(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear labor rápida");
                gResponse.Success = false;
                gResponse.Message = "Ah ocurrido un error";
                return StatusCode(StatusCodes.Status500InternalServerError, gResponse);
            }
        }

        private static bool EsErrorTransitorio(string? errorCode)
            => errorCode is "DATABASE_ERROR" or "SAVE_FAILED" or "TIMEOUT" or "TRANSIENT_ERROR";

        private async Task<OperationResult<bool>> CrearLaborInternoAsync(
            ActividadRapidaVM model,
            UserAuth user,
            Action<int> alCrear)
        {
            // Validación de seguridad: verificar que los datos requeridos estén presentes
            if (model.Fecha == default ||
                model.LotesIds == null || model.LotesIds.Count == 0 ||
                model.TipoIdActividad == 0)
            {
                return OperationResult<bool>.Failure(
                    "Complete todos los campos requeridos antes de guardar", "VALIDATION_ERROR");
            }

            if (model.LotesIds.Count > 1 && model.IdCicloCultivo.HasValue)
            {
                return OperationResult<bool>.Failure(
                    "El ciclo de cultivo solo se puede asignar a un lote. Enviá una labor por lote o quitá el ciclo.",
                    "VALIDATION_ERROR");
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                return OperationResult<bool>.Failure(
                    $"Ah ocurrido un error: {string.Join(", ", errors)}", "VALIDATION_ERROR");
            }

            var campaniaResult = await _campaniaService.GetCurrent();
            if (!campaniaResult.Success)
                return OperationResult<bool>.Failure(campaniaResult.ErrorMessage, "VALIDATION_ERROR");

            var campania = campaniaResult.Data!;
            if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                || campania.EstadosCampania == EstadosCamapaña.Cancelada)
            {
                return OperationResult<bool>.Failure(
                    "La campaña activa está finalizada o cancelada; no se pueden cargar labores.",
                    "VALIDATION_ERROR");
            }

            foreach (var loteId in model.LotesIds)
            {
                var loteResult = await _loteService.GetByIdAsync(loteId);
                if (!loteResult.Success
                    || loteResult.Data == null
                    || loteResult.Data.IdLicencia != user.IdLicencia
                    || loteResult.Data.IdCampania != campania.Id)
                {
                    return OperationResult<bool>.Failure(
                        "El lote no existe o no pertenece a la campaña activa.", "VALIDATION_ERROR");
                }
            }

            if (model.IdCicloCultivo.HasValue)
            {
                var cicloResult = await _cicloCultivoService.GetByIdAsync(model.IdCicloCultivo.Value);
                if (!cicloResult.Success
                    || cicloResult.Data == null
                    || cicloResult.Data.IdLicencia != user.IdLicencia
                    || cicloResult.Data.IdCampania != campania.Id
                    || !model.LotesIds.Contains(cicloResult.Data.IdLote))
                {
                    return OperationResult<bool>.Failure(
                        "El ciclo de cultivo no existe o no pertenece a la campaña activa.", "VALIDATION_ERROR");
                }
            }

            var errorUnidades = await ValidarUnidadesAsync(model.DatosEspecificos, model.TipoIdActividad);
            if (errorUnidades != null)
                return OperationResult<bool>.Failure(errorUnidades, "VALIDATION_ERROR");

            var tipoCambioUSD = await _monedaService.ObtenerTipoCambioActualAsync();
            var actividades = new List<ILabor>();
            var idCicloCultivoSolicitado = model.IdCicloCultivo;

            foreach (var loteId in model.LotesIds)
            {
                model.IdLote = loteId;

                // Si no viene IdCicloCultivo, buscar ciclo activo o crear uno automáticamente.
                // El ciclo se resuelve por lote para no reutilizar el del primer lote.
                var idCicloCultivo = idCicloCultivoSolicitado;
                if (!idCicloCultivo.HasValue)
                {
                    var cicloActivo = await _cicloCultivoService.ObtenerCicloActivoAsync(loteId);
                    if (cicloActivo.Success && cicloActivo.Data != null)
                    {
                        idCicloCultivo = cicloActivo.Data.Id;
                    }
                    else
                    {
                        // Si es siembra, crear ciclo automáticamente
                        if ((TipoActividadEnum)model.TipoIdActividad == TipoActividadEnum.Siembra)
                        {
                            var nuevoCiclo = await _cicloCultivoService.CrearCicloAsync(
                                loteId,
                                model.DatosEspecificos?.IdCultivo ?? 0,
                                null);
                            if (nuevoCiclo.Success)
                                idCicloCultivo = nuevoCiclo.Data.Id;
                        }
                    }
                }

                model.IdCicloCultivo = idCicloCultivo;
                var actividad = await ArmarLaborAsync(model, user, tipoCambioUSD.TipoCambioReferencia);
                actividad.IdCampania = campania.Id;
                actividades.Add(actividad);
            }

            if (campania.EstadosCampania == EstadosCamapaña.Planificada)
            {
                campania.EstadosCampania = EstadosCamapaña.EnCurso;
                await _campaniaService.UpdateAsync(campania);
            }

            var response = await _service.SaveActividadAsync(actividades);
            if (!response.Success)
            {
                var errorCode = response.ErrorCode is "VALIDATION_ERROR" or "NOT_FOUND"
                    ? response.ErrorCode
                    : "SAVE_FAILED";
                return OperationResult<bool>.Failure(response.ErrorMessage, errorCode);
            }

            alCrear(actividades[0].Id);

            return OperationResult<bool>.SuccessResult(true);
        }

        private const string MensajeUnidadInvalida =
            "La unidad de medida seleccionada no es válida para el campo de la labor.";

        private async Task<string?> ValidarUnidadesAsync(DatosEspecificosVM? datos, int tipoIdActividad)
        {
            if (datos == null)
                return null;

            var unidades = new (int? Id, string NombreCampo, string NombrePropiedad)[]
            {
                (datos.IdUnidadSuperficie, "Superficie", "Superficie"),
                (datos.IdUnidadDensidad, "Densidad", "Densidad"),
                (datos.IdUnidadVolumenAgua, "Volumen", "VolumenAgua"),
                (datos.IdUnidadVolumen, "Volumen", "Volumen"),
                (datos.IdUnidadDosis, "Dosis", "Dosis"),
                (datos.IdUnidadCantidad, "Cantidad", "Cantidad"),
                (datos.IdUnidadRendimiento, "Rendimiento", "Rendimiento"),
                (datos.IdUnidadSuperficieCosechada, "Superficie", "SuperficieCosechada")
            };

            if (unidades.All(u => !u.Id.HasValue))
                return null;

            var configuracion = await _unidadMedidaService.GetConfigUnidadesAsync(tipoIdActividad);

            foreach (var item in unidades)
            {
                if (!item.Id.HasValue)
                    continue;

                if (item.Id.Value <= 0)
                    return MensajeUnidadInvalida;

                var unidad = await _unidadMedidaService.GetByIdAsync(item.Id.Value);
                if (unidad == null || !unidad.Activo)
                    return MensajeUnidadInvalida;

                var campo = configuracion?.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, item.NombreCampo, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(c.NombrePropiedad, item.NombrePropiedad, StringComparison.OrdinalIgnoreCase));

                if (campo == null || !campo.Unidades.Any(u => u.Id == item.Id.Value))
                    return MensajeUnidadInvalida;
            }

            return null;
        }

        [HttpGet]
        public virtual async Task<IActionResult> GetRecent()
        {
            var user = ValidarAutorizacion();

            var gResponse = new GenericResponse<LaborDTO>();

            var result = await _service.GetLaboresByAsync(user.IdCampaña);

            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.ListObject = result.Data;
            gResponse.Message = "Datos obtenidos correctamente";
            return Ok(gResponse);
        }

        [HttpGet]
        public async Task<IActionResult> GetBy(int id, int idTipoActividad)
        {
            var gResponse = new GenericResponse<object>();

            try
            {
                var entity = await _service.GetLaboresByAsync(id, (TipoActividadEnum)idTipoActividad);

                gResponse.Success = true;
                gResponse.Object = entity;
                gResponse.Message = "Labor recuperado correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al recuperar labor");
                gResponse.Success = false;
                gResponse.Message = "Ah ocurrido un error";
                return BadRequest(gResponse);
            }

        }

        [HttpDelete]
        public async Task<IActionResult> Delete(int id, int idTipoActividad, [FromQuery] string? claveIdempotencia = null)
        {
            var gResponse = new GenericResponse<int>();

            ValidarAutorizacion(new[] { Roles.Administrador });

            try
            {
                if (claveIdempotencia != null)
                {
                    var resultado = await _operacionIdempotenteService.EjecutarConIdempotenciaAsync<bool>(
                        claveIdempotencia,
                        TiposOperacionIdempotente.LaborEliminar,
                        async () =>
                        {
                            var eliminacion = await _service.EliminarActividadAsync(
                                id, (TipoActividadEnum)idTipoActividad);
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
                        : "Labor eliminada correctamente";
                    return Ok(gResponse);
                }

                var eliminacionDirecta = await _service.EliminarActividadAsync(
                    id, (TipoActividadEnum)idTipoActividad);
                if (!eliminacionDirecta.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = eliminacionDirecta.ErrorMessage;
                    return eliminacionDirecta.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : EsErrorTransitorio(eliminacionDirecta.ErrorCode)
                            ? StatusCode(StatusCodes.Status503ServiceUnavailable, gResponse)
                            : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Message = "Labor eliminada correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al borrar labor");
                gResponse.Success = false;
                gResponse.Message = "Ah ocurrido un error";
                return BadRequest(gResponse);
            }

        }

        private UserAuth ValidarAutorizacion(Roles[]? rolesPermitidos = null)
        {
            if (!HttpContext.User.Identity.IsAuthenticated)
                throw new UnauthorizedAccessException("El usuario no esta autenticado");

            var claimUser = HttpContext.User;

            var userName = UtilidadService.GetClaimValue<string>(claimUser, ClaimTypes.Name) ?? string.Empty;

            // Un claim de rol ausente o inválido no puede interpretarse como
            // Administrador (Roles.Administrador == 0 es el default del enum).
            var rol = UtilidadService.GetClaimValue<Roles?>(claimUser, ClaimTypes.Role);

            var userAuth = new UserAuth
            {
                UserName = userName,
                IdLicencia = UtilidadService.GetClaimValue<int?>(claimUser, "Licencia"),
                IdCampaña = UtilidadService.GetClaimValue<int?>(claimUser, "Campania"),
                IdUsuario = UtilidadService.GetClaimValue<int>(claimUser, ClaimTypes.NameIdentifier),
                IdRol = rol,
                Moneda = UtilidadService.GetClaimValue<Monedas>(claimUser, "Moneda")
            };

            if (rolesPermitidos != null)
            {
                // SuperAdmin siempre tiene acceso (incluso cuando "simula" una licencia).
                // Sin rol válido la autorización falla cerrada.
                userAuth.Result = rol == Roles.SuperAdmin
                    || (rol.HasValue && rolesPermitidos.Contains(rol.Value));

                if (!userAuth.Result)
                {
                    var controller = ControllerContext.ActionDescriptor.ControllerName;
                    var action = ControllerContext.ActionDescriptor.ActionName;
                    var fullUrl = HttpContext.Request.Path + HttpContext.Request.QueryString;

                    _logger.LogError("Acceso denegado: Usuario {UserName} intento acceder a {Controller}/{Action} ({Url})", userName, controller, action, fullUrl);

                    throw new AccessViolationException($" * * * * {userName} USUARIO CON PERMISOS INSUFICIENTES * * * * ");
                }
            }

            return userAuth;
        }

    }
}