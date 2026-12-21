using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Globalization;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class LluviaAutomaticaService : ILluviaAutomaticaService
    {
        private const string FuenteOpenMeteo = "Open-Meteo";
        private const int MaxDiasRango = 92;

        private readonly IUnitOfWork _unitOfWork;
        private readonly IOpenMeteoService _openMeteoService;
        private readonly INotificacionService _notificacionService;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly ILogger<LluviaAutomaticaService> _logger;

        public LluviaAutomaticaService(
            IUnitOfWork unitOfWork,
            IOpenMeteoService openMeteoService,
            INotificacionService notificacionService,
            ITenantScopeAccessor tenantAccessor,
            ILogger<LluviaAutomaticaService> logger)
        {
            _unitOfWork = unitOfWork;
            _openMeteoService = openMeteoService;
            _notificacionService = notificacionService;
            _tenantAccessor = tenantAccessor;
            _logger = logger;
        }

        public Task<OperationResult<ResumenLluviaAutomaticaDto>> ProcesarDiaAsync(
            DateTime fecha,
            int? idLicencia = null,
            bool notificar = true,
            CancellationToken cancellationToken = default)
        {
            return ProcesarRangoAsync(fecha, fecha, idLicencia, notificar, cancellationToken);
        }

        public async Task<OperationResult<ResumenLluviaAutomaticaDto>> ProcesarRangoAsync(
            DateTime desde,
            DateTime hasta,
            int? idLicencia = null,
            bool notificar = false,
            CancellationToken cancellationToken = default)
        {
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desdeDate = desde.Date;
            var hastaDate = hasta.Date;

            if (desdeDate > hastaDate)
            {
                return OperationResult<ResumenLluviaAutomaticaDto>.Failure(
                    "La fecha 'desde' no puede ser posterior a 'hasta'.", "VALIDATION_ERROR");
            }

            if (hastaDate >= hoy)
            {
                return OperationResult<ResumenLluviaAutomaticaDto>.Failure(
                    "Solo se pueden procesar días cerrados.", "VALIDATION_ERROR");
            }

            if ((hastaDate - desdeDate).Days + 1 > MaxDiasRango)
            {
                return OperationResult<ResumenLluviaAutomaticaDto>.Failure(
                    $"El rango de fechas no puede superar los {MaxDiasRango} días.", "VALIDATION_ERROR");
            }

            if (desdeDate < hoy.AddDays(-MaxDiasRango))
            {
                return OperationResult<ResumenLluviaAutomaticaDto>.Failure(
                    $"La fecha 'desde' no puede ser anterior a {MaxDiasRango} días atrás.", "VALIDATION_ERROR");
            }

            var resumen = new ResumenLluviaAutomaticaDto
            {
                FechaDesde = desdeDate,
                FechaHasta = hastaDate
            };

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("job lluvia automática");

                var camposQuery = _unitOfWork.Repository<Campo>().Query().AsNoTracking();
                if (idLicencia.HasValue)
                    camposQuery = camposQuery.Where(c => c.IdLicencia == idLicencia.Value);

                var campos = await camposQuery.OrderBy(c => c.Id).ToListAsync(cancellationToken);

                var registrosRepo = _unitOfWork.Repository<RegistroClima>();
                var campaniasRepo = _unitOfWork.Repository<Campania>();

                var paresProcesados = new HashSet<(int IdLicencia, DateTime Fecha)>();
                var paresConEliminacion = new HashSet<(int IdLicencia, DateTime Fecha)>();

                foreach (var campo in campos)
                {
                    if (campo.Latitud == null || campo.Longitud == null)
                    {
                        resumen.OmitidosSinCoordenadas++;
                        continue;
                    }

                    if (!campo.IdLicencia.HasValue)
                    {
                        _logger.LogWarning("Campo {IdCampo} sin IdLicencia; se omite en la lluvia automática.", campo.Id);
                        resumen.Errores++;
                        continue;
                    }

                    var idLicenciaCampo = campo.IdLicencia.Value;
                    resumen.CamposProcesados++;

                    OperationResult<List<PrecipitacionDiariaDto>> resultadoApi;
                    try
                    {
                        resultadoApi = await _openMeteoService.ObtenerPrecipitacionDiariaAsync(
                            campo.Latitud.Value,
                            campo.Longitud.Value,
                            desdeDate,
                            hastaDate,
                            cancellationToken);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "Excepción al consultar Open-Meteo para el campo {IdCampo} de la licencia {IdLicencia}",
                            campo.Id, idLicenciaCampo);
                        resumen.Errores++;
                        continue;
                    }

                    if (!resultadoApi.Success)
                    {
                        _logger.LogWarning(
                            "No se pudo obtener la precipitación para el campo {IdCampo} de la licencia {IdLicencia}: {Error}",
                            campo.Id, idLicenciaCampo, resultadoApi.ErrorMessage);
                        resumen.Errores++;
                        continue;
                    }

                    var resultMap = new Dictionary<DateTime, decimal>();
                    foreach (var dato in resultadoApi.Data ?? new List<PrecipitacionDiariaDto>())
                    {
                        resultMap[dato.Fecha.Date] = dato.Milimetros;
                    }

                    for (var fecha = desdeDate; fecha <= hastaDate; fecha = fecha.AddDays(1))
                    {
                        // Open-Meteo no devolvió dato para esta fecha: no se asume 0 ni se toca
                        // un automático existente.
                        if (!resultMap.TryGetValue(fecha, out var mm))
                        {
                            _logger.LogWarning(
                                "Open-Meteo no devolvió precipitación para el campo {IdCampo} de la licencia {IdLicencia} el {Fecha:yyyy-MM-dd}",
                                campo.Id, idLicenciaCampo, fecha);
                            resumen.Errores++;
                            continue;
                        }

                        if (mm > 999.9m)
                        {
                            _logger.LogWarning(
                                "Open-Meteo devolvió un valor fuera de rango ({Milimetros} mm) para el campo {IdCampo} de la licencia {IdLicencia} el {Fecha:yyyy-MM-dd}",
                                mm, campo.Id, idLicenciaCampo, fecha);
                            resumen.Errores++;
                            continue;
                        }

                        var fechaSiguiente = fecha.AddDays(1);

                        var existeManual = await registrosRepo.Query().AnyAsync(r =>
                            r.IdLicencia == idLicenciaCampo
                            && r.IdCampo == campo.Id
                            && r.TipoClima == TipoClima.Lluvia
                            && r.Origen == OrigenRegistroClima.Manual
                            && r.Fecha >= fecha
                            && r.Fecha < fechaSiguiente,
                            cancellationToken);

                        if (existeManual)
                        {
                            resumen.OmitidosPorManual++;
                            continue;
                        }

                        var clave = $"openmeteo:{campo.Id}:{fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
                        var par = (IdLicencia: idLicenciaCampo, Fecha: fecha);
                        paresProcesados.Add(par);

                        var candidatos = await registrosRepo.Query()
                            .Where(r =>
                                r.IdLicencia == idLicenciaCampo
                                && r.IdCampo == campo.Id
                                && r.TipoClima == TipoClima.Lluvia
                                && r.Origen == OrigenRegistroClima.Automatico
                                && (r.ClaveExterna == clave
                                    || (r.Fecha >= fecha && r.Fecha < fechaSiguiente)))
                            .ToListAsync(cancellationToken);

                        var automatico = candidatos.FirstOrDefault(r => r.ClaveExterna == clave)
                            ?? candidatos.FirstOrDefault();

                        if (automatico != null)
                        {
                            if (automatico.Confirmado)
                            {
                                resumen.OmitidosConfirmados++;
                                continue;
                            }

                            if (mm < 0.1m)
                            {
                                await registrosRepo.DeleteAsync(automatico);
                                if (await GuardarCambiosAsync(campo.Id, idLicenciaCampo, fecha))
                                {
                                    resumen.RegistrosEliminadosPorCorreccion++;
                                    paresConEliminacion.Add(par);
                                }

                                continue;
                            }

                            var nuevoValor = Math.Round(mm, 1, MidpointRounding.AwayFromZero);
                            if (nuevoValor != automatico.Milimetros)
                            {
                                automatico.Milimetros = nuevoValor;
                                if (await GuardarCambiosAsync(campo.Id, idLicenciaCampo, fecha))
                                    resumen.RegistrosActualizados++;
                            }

                            continue;
                        }

                        if (mm < 0.1m)
                        {
                            resumen.SinLluvia++;
                            continue;
                        }

                        var idCampania = await campaniasRepo.Query()
                            .Where(c => c.IdLicencia == idLicenciaCampo
                                     && c.FechaInicio <= fecha
                                     && (c.FechaFin == null || c.FechaFin >= fecha))
                            .OrderByDescending(c => c.FechaInicio)
                            .Select(c => (int?)c.Id)
                            .FirstOrDefaultAsync(cancellationToken);

                        var nuevo = new RegistroClima
                        {
                            IdLicencia = idLicenciaCampo,
                            IdCampo = campo.Id,
                            IdCampania = idCampania,
                            Fecha = fecha.Date,
                            Milimetros = Math.Round(mm, 1, MidpointRounding.AwayFromZero),
                            TipoClima = TipoClima.Lluvia,
                            Origen = OrigenRegistroClima.Automatico,
                            Fuente = FuenteOpenMeteo,
                            ClaveExterna = clave,
                            Confirmado = false,
                            Observaciones = null
                        };

                        await registrosRepo.AddAsync(nuevo);
                        if (await GuardarCambiosAsync(campo.Id, idLicenciaCampo, fecha))
                            resumen.RegistrosCreados++;
                    }
                }

                await ProcesarNotificacionesAsync(
                    paresProcesados,
                    paresConEliminacion,
                    notificar,
                    resumen,
                    cancellationToken);

                _logger.LogInformation(
                    "Lluvia automática procesada de {Desde:yyyy-MM-dd} a {Hasta:yyyy-MM-dd}: campos={Campos}, creados={Creados}, actualizados={Actualizados}, eliminados={Eliminados}, errores={Errores}",
                    desdeDate, hastaDate, resumen.CamposProcesados, resumen.RegistrosCreados,
                    resumen.RegistrosActualizados, resumen.RegistrosEliminadosPorCorreccion, resumen.Errores);

                return OperationResult<ResumenLluviaAutomaticaDto>.SuccessResult(resumen);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error al procesar la lluvia automática de {Desde:yyyy-MM-dd} a {Hasta:yyyy-MM-dd}",
                    desdeDate, hastaDate);
                return OperationResult<ResumenLluviaAutomaticaDto>.Failure(
                    "No se pudo procesar la lluvia automática.", "DATABASE_ERROR");
            }
        }

        private async Task<bool> GuardarCambiosAsync(int idCampo, int idLicencia, DateTime fecha)
        {
            try
            {
                await _unitOfWork.SaveAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex,
                    "Conflicto de concurrencia al guardar la lluvia automática del campo {IdCampo} de la licencia {IdLicencia} el {Fecha:yyyy-MM-dd}",
                    idCampo, idLicencia, fecha);
                LimpiarEntradasRegistroClima(incluirModificadasYEliminadas: true);
                return false;
            }
            catch (DbUpdateException ex) when (EsColisionClaveExterna(ex))
            {
                _logger.LogWarning(ex,
                    "Colisión de ClaveExterna al guardar la lluvia automática del campo {IdCampo} de la licencia {IdLicencia} el {Fecha:yyyy-MM-dd}",
                    idCampo, idLicencia, fecha);
                LimpiarEntradasRegistroClima(incluirModificadasYEliminadas: false);
                return false;
            }
        }

        private void LimpiarEntradasRegistroClima(bool incluirModificadasYEliminadas)
        {
            var context = _unitOfWork.Context;
            if (context == null)
                return;

            DetacharPorEstado(context, EntityState.Added);
            if (incluirModificadasYEliminadas)
            {
                DetacharPorEstado(context, EntityState.Modified);
                DetacharPorEstado(context, EntityState.Deleted);
            }
        }

        private static void DetacharPorEstado(DbContext context, EntityState estado)
        {
            foreach (var entry in context.ChangeTracker.Entries<RegistroClima>()
                         .Where(e => e.State == estado)
                         .ToList())
            {
                entry.State = EntityState.Detached;
            }
        }

        private static bool EsColisionClaveExterna(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_RegistrosClima_ClaveExterna", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private async Task ProcesarNotificacionesAsync(
            HashSet<(int IdLicencia, DateTime Fecha)> paresProcesados,
            HashSet<(int IdLicencia, DateTime Fecha)> paresConEliminacion,
            bool notificar,
            ResumenLluviaAutomaticaDto resumen,
            CancellationToken cancellationToken)
        {
            if (paresProcesados.Count == 0)
                return;

            var registrosRepo = _unitOfWork.Repository<RegistroClima>();

            foreach (var par in paresProcesados.OrderBy(p => p.IdLicencia).ThenBy(p => p.Fecha))
            {
                var desde = par.Fecha.Date;
                var hasta = desde.AddDays(1);

                var cantidadCampos = await registrosRepo.Query()
                    .CountAsync(r =>
                        r.IdLicencia == par.IdLicencia
                        && r.TipoClima == TipoClima.Lluvia
                        && r.Origen == OrigenRegistroClima.Automatico
                        && r.Fecha >= desde
                        && r.Fecha < hasta,
                        cancellationToken);

                if (notificar)
                {
                    if (cantidadCampos > 0)
                    {
                        try
                        {
                            var avisoResult = await _notificacionService.CrearAvisosLluviaAsync(
                                par.IdLicencia, desde, cantidadCampos, cancellationToken);

                            if (avisoResult.Success)
                            {
                                resumen.NotificacionesCreadas += avisoResult.Data;
                            }
                            else
                            {
                                _logger.LogWarning(
                                    "No se pudieron crear los avisos de lluvia de la licencia {IdLicencia} para {Fecha}: {Error}",
                                    par.IdLicencia, desde, avisoResult.ErrorMessage);
                                resumen.Errores++;
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex,
                                "Error al crear los avisos de lluvia de la licencia {IdLicencia} para {Fecha}",
                                par.IdLicencia, desde);
                            resumen.Errores++;
                        }
                    }
                    else if (paresConEliminacion.Contains(par))
                    {
                        await SincronizarAvisosSeguroAsync(par.IdLicencia, desde, cancellationToken);
                    }
                }
                else if (paresConEliminacion.Contains(par))
                {
                    await SincronizarAvisosSeguroAsync(par.IdLicencia, desde, cancellationToken);
                }
            }
        }

        private async Task SincronizarAvisosSeguroAsync(int idLicencia, DateTime fecha, CancellationToken cancellationToken)
        {
            try
            {
                await _notificacionService.SincronizarAvisosLluviaAsync(idLicencia, fecha, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "No se pudieron sincronizar los avisos de lluvia de la licencia {IdLicencia} para {Fecha}",
                    idLicencia, fecha);
            }
        }
    }
}
