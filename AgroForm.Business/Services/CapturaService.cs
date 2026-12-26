using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Bandeja de capturas entrantes: listado, detalle, edición, cancelación
    /// y confirmación explícita (la única vía que crea la labor o el gasto).
    /// </summary>
    public class CapturaService : ServiceBase<CapturaEntrante>, ICapturaService
    {
        private readonly IConsumoServicioService _consumoServicio;
        private readonly IOperacionIdempotenteService _operacionIdempotente;
        private readonly IActividadService _actividadService;
        private readonly IMonedaService _monedaService;
        private readonly IConfiguration _configuration;

        public CapturaService(
            IUnitOfWork unitOfWork,
            ILogger<CapturaService> logger,
            IUserContext userContext,
            IConsumoServicioService consumoServicio,
            IOperacionIdempotenteService operacionIdempotente,
            IActividadService actividadService,
            IMonedaService monedaService,
            IConfiguration configuration)
            : base(unitOfWork, logger, userContext)
        {
            _consumoServicio = consumoServicio;
            _operacionIdempotente = operacionIdempotente;
            _actividadService = actividadService;
            _monedaService = monedaService;
            _configuration = configuration;
        }

        public async Task<OperationResult<List<CapturaEntranteDto>>> ListarAsync(
            EstadoCaptura? estado = null,
            TipoMensajeCaptura? tipoMensaje = null)
        {
            try
            {
                var query = GetQuery().AsNoTracking();
                if (estado.HasValue)
                    query = query.Where(c => c.Estado == estado.Value);
                if (tipoMensaje.HasValue)
                    query = query.Where(c => c.TipoMensaje == tipoMensaje.Value);

                var lista = await query
                    .OrderByDescending(c => c.Id)
                    .Take(200)
                    .ToListAsync();

                var ids = lista.Select(c => c.IdUsuario).Distinct().ToList();
                var usuarios = await _unitOfWork.Repository<Usuario>().Query()
                    .AsNoTracking()
                    .Where(u => ids.Contains(u.Id))
                    .Select(u => new { u.Id, u.Nombre })
                    .ToListAsync();
                var nombres = usuarios.ToDictionary(u => u.Id, u => u.Nombre);

                var dtos = lista
                    .Select(c => CapturaDtoMapper.ToDto(
                        c,
                        nombres.TryGetValue(c.IdUsuario, out var nombre) ? nombre : null))
                    .ToList();

                return OperationResult<List<CapturaEntranteDto>>.SuccessResult(dtos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar capturas entrantes.");
                return OperationResult<List<CapturaEntranteDto>>.Failure(
                    "No se pudieron obtener las capturas.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<CapturaEntranteDto>> ObtenerDetalleAsync(int id)
        {
            try
            {
                var captura = await GetQuery().AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
                if (captura == null)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "No se encontró la captura.", "NOT_FOUND");

                var usuario = await _unitOfWork.Repository<Usuario>().Query()
                    .AsNoTracking()
                    .Where(u => u.Id == captura.IdUsuario)
                    .Select(u => new { u.Id, u.Nombre })
                    .FirstOrDefaultAsync();

                return OperationResult<CapturaEntranteDto>.SuccessResult(
                    CapturaDtoMapper.ToDto(captura, usuario?.Nombre));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la captura {Id}.", id);
                return OperationResult<CapturaEntranteDto>.Failure(
                    "No se pudo obtener la captura.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<int>> ConfirmarAsync(int id)
        {
            if (!_userContext.IdLicencia.HasValue)
                return OperationResult<int>.Failure("No hay una licencia activa.", "NO_LICENSE");

            try
            {
                var captura = await GetQuery().FirstOrDefaultAsync(c => c.Id == id);
                if (captura == null)
                    return OperationResult<int>.Failure("No se encontró la captura.", "NOT_FOUND");

                if (captura.Estado == EstadoCaptura.Confirmada)
                    return OperationResult<int>.SuccessResult(captura.IdOperacionResultado ?? 0);
                if (captura.Estado == EstadoCaptura.Cancelada)
                    return OperationResult<int>.Failure("La captura fue cancelada.", "INVALID_STATE");
                if (captura.Estado == EstadoCaptura.Expirada)
                    return OperationResult<int>.Failure("La captura expiró.", "EXPIRED");

                var ahora = TimeHelper.GetArgentinaTime();
                if (captura.FechaExpira.HasValue && ahora > captura.FechaExpira.Value)
                {
                    captura.Estado = EstadoCaptura.Expirada;
                    await _unitOfWork.SaveAsync();
                    return OperationResult<int>.Failure("La captura expiró.", "EXPIRED");
                }

                if (captura.Estado != EstadoCaptura.PendienteConfirmacion)
                    return OperationResult<int>.Failure(
                        "La captura no está pendiente de confirmación; reintentá la extracción o editá el borrador.",
                        "INVALID_STATE");

                var borrador = CapturaBorradorJson.Deserializar(captura.BorradorJson);
                if (borrador == null)
                    return OperationResult<int>.Failure(
                        "El borrador de la captura no es válido; editalo o reintentá la extracción.",
                        "VALIDATION_ERROR");

                var snapshotResultado = await CapturaCatalogoHelper.CargarAsync(_unitOfWork, _userContext.IdCampaña);
                if (!snapshotResultado.Success || snapshotResultado.Data.Campania == null)
                    return OperationResult<int>.Failure(
                        snapshotResultado.ErrorMessage, snapshotResultado.ErrorCode);

                var snapshot = snapshotResultado.Data;
                var validacion = CapturaBorradorValidador.Validar(borrador, snapshot);
                if (!validacion.Valido)
                    return OperationResult<int>.Failure(
                        validacion.Mensaje ?? "Faltan datos para confirmar la captura.", "VALIDATION_ERROR");

                borrador = validacion.Borrador;
                return borrador.Tipo == "Gasto"
                    ? await ConfirmarGastoAsync(captura, borrador, snapshot)
                    : await ConfirmarLaborAsync(captura, borrador, snapshot);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al confirmar la captura {Id}.", id);
                return OperationResult<int>.Failure(
                    "No se pudo confirmar la captura.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<int>> ConfirmarGastoAsync(
            CapturaEntrante captura,
            BorradorCapturaDto borrador,
            CatalogoLicenciaSnapshot snapshot)
        {
            var campania = snapshot.Campania!;
            var clave = $"captura:{captura.Id}:confirmar";

            var resultado = await _operacionIdempotente.EjecutarConIdempotenciaAsync<int>(
                clave,
                TiposOperacionIdempotente.Gasto,
                async () =>
                {
                    var capturaTracked = await GetQuery().FirstOrDefaultAsync(c => c.Id == captura.Id);
                    if (capturaTracked == null)
                        return OperationResult<int>.Failure("No se encontró la captura.", "NOT_FOUND");

                    var gastoResultado = await CrearGastoAsync(borrador, campania);
                    if (!gastoResultado.Success)
                        return OperationResult<int>.Failure(gastoResultado.ErrorMessage, gastoResultado.ErrorCode);

                    var consumo = await AsegurarConsumoConfirmacionAsync(borrador);
                    if (!consumo.Success)
                        return OperationResult<int>.Failure(consumo.ErrorMessage, consumo.ErrorCode);

                    capturaTracked.Estado = EstadoCaptura.Confirmada;
                    capturaTracked.IdOperacionResultado = gastoResultado.Data.Id;
                    capturaTracked.Error = null;
                    capturaTracked.BorradorJson = CapturaBorradorJson.Serializar(borrador);
                    await _unitOfWork.SaveAsync();

                    return OperationResult<int>.SuccessResult(gastoResultado.Data.Id);
                },
                id => id);

            return await ResolverResultadoConfirmacionAsync(captura, resultado);
        }

        private async Task<OperationResult<int>> ConfirmarLaborAsync(
            CapturaEntrante captura,
            BorradorCapturaDto borrador,
            CatalogoLicenciaSnapshot snapshot)
        {
            var campania = snapshot.Campania!;
            var tipo = MapearTipoLabor(borrador.TipoLabor);
            if (!tipo.HasValue)
                return OperationResult<int>.Failure(
                    "El tipo de labor de la captura no es válido.", "VALIDATION_ERROR");

            var clave = $"captura:{captura.Id}:confirmar";
            var resultado = await _operacionIdempotente.EjecutarConIdempotenciaAsync<int>(
                clave,
                TiposOperacionIdempotente.Labor,
                async () =>
                {
                    var capturaTracked = await GetQuery().FirstOrDefaultAsync(c => c.Id == captura.Id);
                    if (capturaTracked == null)
                        return OperationResult<int>.Failure("No se encontró la captura.", "NOT_FOUND");

                    var campaniaActual = await _unitOfWork.Repository<Campania>().Query()
                        .FirstOrDefaultAsync(c => c.Id == campania.Id);
                    if (campaniaActual == null)
                        return OperationResult<int>.Failure(
                            "La campaña activa no existe o no pertenece a su licencia.", "NOT_FOUND");

                    if (campaniaActual.EstadosCampania == EstadosCamapaña.Planificada)
                        campaniaActual.EstadosCampania = EstadosCamapaña.EnCurso;

                    var ahora = TimeHelper.GetArgentinaTime();
                    var idCiclo = borrador.IdCicloCultivo;
                    if (tipo == TipoActividadEnum.Siembra && !idCiclo.HasValue)
                    {
                        var ciclo = new CicloCultivo
                        {
                            IdLote = borrador.IdLote!.Value,
                            IdCultivo = borrador.IdCultivo!.Value,
                            IdCampania = campania.Id,
                            FechaInicio = ahora
                        };
                        await _unitOfWork.Repository<CicloCultivo>().AddAsync(ciclo);
                        await _unitOfWork.SaveAsync();
                        idCiclo = ciclo.Id;
                    }

                    if (!idCiclo.HasValue)
                        return OperationResult<int>.Failure(
                            "El lote no tiene un ciclo de cultivo activo.", "VALIDATION_ERROR");

                    var moneda = await _monedaService.ObtenerTipoCambioActualAsync();
                    var tasa = moneda?.TipoCambioReferencia ?? 0m;
                    if (tasa <= 0m)
                        tasa = 1m;

                    var labor = ConstruirLabor(tipo.Value, borrador, campania.Id, idCiclo.Value, tasa, ahora, snapshot);
                    var guardado = await _actividadService.SaveActividadAsync(new List<ILabor> { labor });
                    if (!guardado.Success)
                        return OperationResult<int>.Failure(guardado.ErrorMessage, guardado.ErrorCode);

                    var consumo = await AsegurarConsumoConfirmacionAsync(borrador);
                    if (!consumo.Success)
                        return OperationResult<int>.Failure(consumo.ErrorMessage, consumo.ErrorCode);

                    capturaTracked.Estado = EstadoCaptura.Confirmada;
                    capturaTracked.IdOperacionResultado = labor.Id;
                    capturaTracked.Error = null;
                    capturaTracked.BorradorJson = CapturaBorradorJson.Serializar(borrador);
                    await _unitOfWork.SaveAsync();

                    return OperationResult<int>.SuccessResult(labor.Id);
                },
                id => id);

            return await ResolverResultadoConfirmacionAsync(captura, resultado);
        }

        private async Task<OperationResult<int>> ResolverResultadoConfirmacionAsync(
            CapturaEntrante captura,
            OperationResult<IdempotenciaResultado<int>> resultado)
        {
            if (!resultado.Success)
                return OperationResult<int>.Failure(resultado.ErrorMessage, resultado.ErrorCode);

            var idOperacion = resultado.Data.IdResultado
                ?? (resultado.Data.YaSincronizada ? 0 : resultado.Data.Data);

            if (resultado.Data.YaSincronizada && idOperacion > 0)
            {
                var capturaActual = await GetQuery().FirstOrDefaultAsync(c => c.Id == captura.Id);
                if (capturaActual != null
                    && capturaActual.Estado != EstadoCaptura.Confirmada
                    && capturaActual.Estado != EstadoCaptura.Cancelada)
                {
                    capturaActual.Estado = EstadoCaptura.Confirmada;
                    capturaActual.IdOperacionResultado = idOperacion;
                    capturaActual.Error = null;
                    await _unitOfWork.SaveAsync();
                }
            }

            return OperationResult<int>.SuccessResult(idOperacion);
        }

        private async Task<OperationResult<Gasto>> CrearGastoAsync(BorradorCapturaDto borrador, Campania campania)
        {
            var tipo = Enum.TryParse<TipoGastoEnum>(borrador.TipoGasto, ignoreCase: true, out var parseado)
                ? parseado
                : TipoGastoEnum.Otros;
            var ahora = TimeHelper.GetArgentinaTime();
            var fecha = DateOnly.FromDateTime(borrador.Fecha ?? ahora);
            var moneda = await _monedaService.ObtenerTipoCambioActualAsync();
            var tasa = moneda?.TipoCambioReferencia ?? 0m;
            if (tasa <= 0m)
                tasa = 1m;

            var gasto = new Gasto
            {
                TipoGasto = tipo,
                Observacion = CapturaTextoHelper.Truncar(borrador.Observacion ?? string.Empty, 500) ?? string.Empty,
                Fecha = fecha,
                Costo = borrador.Costo,
                CostoARS = UtilidadService.CalcularCostoARS(borrador.Costo, borrador.EsDolar, tasa),
                CostoUSD = UtilidadService.CalcularCostoUSD(borrador.Costo, borrador.EsDolar, tasa),
                IdMoneda = borrador.EsDolar ? (int)Monedas.DolarOficial : (int)Monedas.Peso,
                IdCampania = campania.Id
            };

            await _unitOfWork.Repository<Gasto>().AddAsync(gasto);
            var guardados = await _unitOfWork.SaveAsync();
            if (guardados <= 0)
                return OperationResult<Gasto>.Failure("No se pudo guardar el gasto.", "SAVE_FAILED");

            return OperationResult<Gasto>.SuccessResult(gasto);
        }

        private ILabor ConstruirLabor(
            TipoActividadEnum tipo,
            BorradorCapturaDto borrador,
            int idCampania,
            int idCicloCultivo,
            decimal tasa,
            DateTime ahora,
            CatalogoLicenciaSnapshot snapshot)
        {
            var fecha = borrador.Fecha ?? ahora;
            var esDolar = borrador.EsDolar;
            var monedaId = esDolar ? (int)Monedas.DolarOficial : (int)Monedas.Peso;
            var costoArs = UtilidadService.CalcularCostoARS(borrador.Costo, esDolar, tasa);
            var costoUsd = UtilidadService.CalcularCostoUSD(borrador.Costo, esDolar, tasa);
            var observacion = CapturaTextoHelper.Truncar(borrador.Observacion ?? string.Empty, 500) ?? string.Empty;

            ILabor labor;
            switch (tipo)
            {
                case TipoActividadEnum.Pulverizacion:
                    labor = new Pulverizacion
                    {
                        Fecha = fecha,
                        Observacion = observacion,
                        Costo = borrador.Costo,
                        CostoARS = costoArs,
                        CostoUSD = costoUsd,
                        IdMoneda = monedaId,
                        IdLote = borrador.IdLote!.Value,
                        IdTipoActividad = (int)TipoActividadEnum.Pulverizacion,
                        IdCampania = idCampania,
                        IdCicloCultivo = idCicloCultivo,
                        IdProductoAgroquimico = borrador.IdProductoAgroquimico,
                        Dosis = borrador.Dosis,
                        IdUnidadDosis = borrador.IdUnidadDosis,
                        Volumen = borrador.Volumen,
                        IdUnidadVolumen = borrador.IdUnidadVolumen,
                        CondicionesClimaticas = string.Empty,
                        IdProductoStock = borrador.IdProductoStock,
                        CantidadProductoStock = borrador.CantidadProductoStock,
                        IdDepositoStock = borrador.IdDepositoStock
                    };
                    break;

                case TipoActividadEnum.Fertilizado:
                    var dosisKgHa = CalcularCanonico(borrador.Dosis, borrador.IdUnidadDosis, snapshot.Unidades);
                    var cantidadKgHa = CalcularCanonico(borrador.Cantidad, borrador.IdUnidadCantidad, snapshot.Unidades);
                    labor = new Fertilizacion
                    {
                        Fecha = fecha,
                        Observacion = observacion,
                        Costo = borrador.Costo,
                        CostoARS = costoArs,
                        CostoUSD = costoUsd,
                        IdMoneda = monedaId,
                        IdLote = borrador.IdLote!.Value,
                        IdTipoActividad = (int)TipoActividadEnum.Fertilizado,
                        IdCampania = idCampania,
                        IdCicloCultivo = idCicloCultivo,
                        IdNutriente = borrador.IdNutriente,
                        Dosis = borrador.Dosis,
                        IdUnidadDosis = borrador.IdUnidadDosis,
                        DosisKgHa = dosisKgHa,
                        Cantidad = borrador.Cantidad,
                        IdUnidadCantidad = borrador.IdUnidadCantidad,
                        CantidadKgHa = cantidadKgHa,
                        IdProductoStock = borrador.IdProductoStock,
                        CantidadProductoStock = borrador.CantidadProductoStock,
                        IdDepositoStock = borrador.IdDepositoStock
                    };
                    break;

                case TipoActividadEnum.Siembra:
                    var superficieHa = CalcularCanonico(borrador.Superficie, borrador.IdUnidadSuperficie, snapshot.Unidades);
                    var densidadKgHa = CalcularCanonico(borrador.Densidad, borrador.IdUnidadDensidad, snapshot.Unidades);
                    labor = new Siembra
                    {
                        Fecha = fecha,
                        Observacion = observacion,
                        Costo = borrador.Costo,
                        CostoARS = costoArs,
                        CostoUSD = costoUsd,
                        IdMoneda = monedaId,
                        IdLote = borrador.IdLote!.Value,
                        IdTipoActividad = (int)TipoActividadEnum.Siembra,
                        IdCampania = idCampania,
                        IdCicloCultivo = idCicloCultivo,
                        IdCultivo = borrador.IdCultivo!.Value,
                        IdMetodoSiembra = borrador.IdMetodoSiembra,
                        Superficie = borrador.Superficie,
                        IdUnidadSuperficie = borrador.IdUnidadSuperficie,
                        SuperficieHa = superficieHa,
                        Densidad = borrador.Densidad,
                        IdUnidadDensidad = borrador.IdUnidadDensidad,
                        DensidadSemillaKgHa = densidadKgHa,
                        IdProductoStock = borrador.IdProductoStock,
                        CantidadProductoStock = borrador.CantidadProductoStock,
                        IdDepositoStock = borrador.IdDepositoStock
                    };
                    break;

                default:
                    labor = new OtraLabor
                    {
                        Fecha = fecha,
                        Observacion = observacion,
                        Costo = borrador.Costo,
                        CostoARS = costoArs,
                        CostoUSD = costoUsd,
                        IdMoneda = monedaId,
                        IdLote = borrador.IdLote!.Value,
                        IdTipoActividad = (int)TipoActividadEnum.OtrasLabores,
                        IdCampania = idCampania,
                        IdCicloCultivo = idCicloCultivo
                    };
                    break;
            }

            labor.IdUsuario = _userContext.IdUsuario;
            return labor;
        }

        private static decimal? CalcularCanonico(decimal? valor, int? idUnidad, List<UnidadMedida> unidades)
        {
            if (!valor.HasValue || !idUnidad.HasValue)
                return null;
            var unidad = unidades.FirstOrDefault(u => u.Id == idUnidad.Value);
            if (unidad == null || unidad.FactorConversion == 0m)
                return null;
            return UnidadConversionHelper.ACanonico(valor.Value, unidad);
        }

        private static TipoActividadEnum? MapearTipoLabor(string? tipoLabor)
        {
            return CapturaTextoHelper.Normalizar(tipoLabor) switch
            {
                "pulverizacion" => TipoActividadEnum.Pulverizacion,
                "fertilizacion" or "fertilizado" => TipoActividadEnum.Fertilizado,
                "siembra" => TipoActividadEnum.Siembra,
                "otraslabores" or "otras labores" or "otralabor" => TipoActividadEnum.OtrasLabores,
                _ => null
            };
        }

        private async Task<OperationResult> AsegurarConsumoConfirmacionAsync(BorradorCapturaDto borrador)
        {
            if (borrador.ConsumoRegistrado)
                return OperationResult.SuccessResult();

            var whatsApp = await _consumoServicio.RegistrarAsync("WhatsApp", 1);
            if (!whatsApp.Success)
                return OperationResult.Failure(whatsApp.ErrorMessage, whatsApp.ErrorCode);

            var ia = await _consumoServicio.RegistrarAsync("IA", 1);
            if (!ia.Success)
                return OperationResult.Failure(ia.ErrorMessage, ia.ErrorCode);

            borrador.ConsumoRegistrado = true;
            return OperationResult.SuccessResult();
        }

        public async Task<OperationResult<CapturaEntranteDto>> EditarAsync(int id, BorradorCapturaDto? borrador)
        {
            try
            {
                if (borrador == null)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "Los datos del borrador son inválidos.", "VALIDATION_ERROR");

                var captura = await GetQuery().FirstOrDefaultAsync(c => c.Id == id);
                if (captura == null)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "No se encontró la captura.", "NOT_FOUND");

                if (captura.Estado == EstadoCaptura.Confirmada)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "Una captura confirmada no se puede editar.", "INVALID_STATE");
                if (captura.Estado == EstadoCaptura.Cancelada)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "La captura fue cancelada.", "INVALID_STATE");

                var ahora = TimeHelper.GetArgentinaTime();
                if (captura.Estado == EstadoCaptura.Expirada
                    || (captura.FechaExpira.HasValue && ahora > captura.FechaExpira.Value))
                {
                    if (captura.Estado != EstadoCaptura.Expirada)
                    {
                        captura.Estado = EstadoCaptura.Expirada;
                        await _unitOfWork.SaveAsync();
                    }
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "La captura expiró.", "EXPIRED");
                }

                var existente = CapturaBorradorJson.Deserializar(captura.BorradorJson);
                borrador.ConsumoRegistrado = existente?.ConsumoRegistrado ?? false;
                borrador.TurnosAclaracion = existente?.TurnosAclaracion ?? borrador.TurnosAclaracion;
                // La edición manual reevalúa el borrador: no arrastra mensajes
                // de aclaración/error de la extracción anterior.
                borrador.Faltantes = null;
                borrador.Ambiguedades = null;
                borrador.PreguntaAclaracion = null;
                borrador.Resumen = null;

                var snapshotResultado = await CapturaCatalogoHelper.CargarAsync(_unitOfWork, _userContext.IdCampaña);
                if (!snapshotResultado.Success || snapshotResultado.Data.Campania == null)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        snapshotResultado.ErrorMessage, snapshotResultado.ErrorCode);

                var validacion = CapturaBorradorValidador.Validar(borrador, snapshotResultado.Data);
                if (!validacion.Valido)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        validacion.Mensaje ?? "Faltan datos para la captura.", "VALIDATION_ERROR");

                borrador = validacion.Borrador;
                captura.BorradorJson = CapturaBorradorJson.Serializar(borrador);
                captura.Estado = EstadoCaptura.PendienteConfirmacion;
                captura.Error = null;
                var horas = WhatsAppSettings.From(_configuration).ExpiracionCapturaHoras;
                captura.FechaExpira = ahora.AddHours(horas);
                await _unitOfWork.SaveAsync();

                return OperationResult<CapturaEntranteDto>.SuccessResult(CapturaDtoMapper.ToDto(captura));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al editar la captura {Id}.", id);
                return OperationResult<CapturaEntranteDto>.Failure(
                    "No se pudo editar la captura.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> CancelarAsync(int id)
        {
            try
            {
                var captura = await GetQuery().FirstOrDefaultAsync(c => c.Id == id);
                if (captura == null)
                    return OperationResult.Failure("No se encontró la captura.", "NOT_FOUND");

                if (captura.Estado == EstadoCaptura.Confirmada)
                    return OperationResult.Failure(
                        "No se puede cancelar una captura ya confirmada.", "INVALID_STATE");
                if (captura.Estado == EstadoCaptura.Cancelada)
                    return OperationResult.SuccessResult();
                if (captura.Estado == EstadoCaptura.Expirada)
                    return OperationResult.SuccessResult();

                captura.Estado = EstadoCaptura.Cancelada;
                captura.Error = null;
                captura.FechaExpira = null;
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cancelar la captura {Id}.", id);
                return OperationResult.Failure("No se pudo cancelar la captura.", "DATABASE_ERROR");
            }
        }
    }
}
