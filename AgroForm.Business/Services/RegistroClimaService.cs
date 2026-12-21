using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class RegistroClimaService : ServiceBase<RegistroClima>, IRegistroClimaService
    {
        private readonly INotificacionService _notificacionService;

        public RegistroClimaService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<RegistroClima>> logger,
            IUserContext userContext,
            INotificacionService notificacionService)
            : base(unitOfWork, logger, userContext)
        {
            _notificacionService = notificacionService;
        }

        public override async Task<OperationResult> ValidateAsync(RegistroClima entity)
        {
            if (!await ExisteEnLicenciaAsync<Campo>(entity.IdCampo))
            {
                return OperationResult.Failure(
                    "El campo no existe o no pertenece a su licencia.",
                    "VALIDATION_ERROR");
            }

            if (!Enum.IsDefined(typeof(TipoClima), entity.TipoClima))
            {
                return OperationResult.Failure(
                    "El tipo de clima no es válido.",
                    "VALIDATION_ERROR");
            }

            if (entity.TipoClima == TipoClima.Lluvia && (entity.Milimetros < 0.1m || entity.Milimetros > 999.9m))
            {
                return OperationResult.Failure(
                    "Los milímetros de lluvia deben estar entre 0,1 y 999,9.",
                    "VALIDATION_ERROR");
            }

            if (entity.TipoClima == TipoClima.Granizo && entity.Milimetros != 0m)
            {
                return OperationResult.Failure(
                    "El granizo no debe informar milímetros.",
                    "VALIDATION_ERROR");
            }

            return OperationResult.SuccessResult();
        }

        public override async Task<OperationResult<RegistroClima>> CreateAsync(RegistroClima entity)
        {
            try
            {
                // Se valida antes de convertir/insertar: si el payload es inválido,
                // un automático existente no se modifica.
                var validacion = await ValidateAsync(entity);
                if (!validacion.Success)
                {
                    return OperationResult<RegistroClima>.Failure(
                        validacion.ErrorMessage,
                        "VALIDATION_ERROR");
                }

                // El servidor siempre define el origen y la procedencia de un alta manual.
                entity.Origen = OrigenRegistroClima.Manual;
                entity.Fuente = null;
                entity.ClaveExterna = null;
                entity.Confirmado = true;
                entity.IdCampania = _userContext.IdCampaña;

                if (entity.TipoClima == TipoClima.Lluvia)
                {
                    var desde = entity.Fecha.Date;
                    var hasta = desde.AddDays(1);

                    var automatico = await _repository.Query().FirstOrDefaultAsync(r =>
                        r.IdCampo == entity.IdCampo
                        && r.TipoClima == TipoClima.Lluvia
                        && r.Origen == OrigenRegistroClima.Automatico
                        && r.Fecha >= desde
                        && r.Fecha < hasta);

                    if (automatico != null)
                    {
                        // El registro manual pisa al automático del mismo campo y día:
                        // se convierte la fila existente para no sumar doble.
                        automatico.Fecha = entity.Fecha;
                        automatico.Milimetros = entity.Milimetros;
                        automatico.TipoClima = entity.TipoClima;
                        automatico.Observaciones = entity.Observaciones;
                        automatico.IdCampo = entity.IdCampo;
                        automatico.IdCampania = entity.IdCampania;
                        automatico.Origen = OrigenRegistroClima.Manual;
                        automatico.Fuente = null;
                        automatico.ClaveExterna = null;
                        automatico.Confirmado = true;

                        var guardado = await _unitOfWork.SaveAsync();
                        if (guardado <= 0)
                        {
                            return OperationResult<RegistroClima>.Failure(
                                "No se pudo insertar el registro.",
                                "SAVE_FAILED");
                        }

                        await SincronizarAvisosSafeAsync(
                            ResolverLicencia(automatico.IdLicencia),
                            entity.Fecha);

                        return OperationResult<RegistroClima>.SuccessResult(automatico);
                    }
                }

                var result = await base.CreateAsync(entity);
                if (result.Success)
                {
                    await SincronizarAvisosSafeAsync(
                        ResolverLicencia(entity.IdLicencia),
                        entity.Fecha);
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al insertar el registro RegistroClima");
                return OperationResult<RegistroClima>.Failure("No se pudo insertar el registro.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<RegistroClima>> UpdateAsync(RegistroClima entity)
        {
            try
            {
                var validacion = await ValidateAsync(entity);
                if (!validacion.Success)
                {
                    return OperationResult<RegistroClima>.Failure(
                        validacion.ErrorMessage,
                        "VALIDATION_ERROR");
                }

                var original = await _repository.Query().FirstOrDefaultAsync(x => x.Id == entity.Id);
                if (original == null)
                {
                    return OperationResult<RegistroClima>.Failure(
                        "El registro que intenta actualizar no existe.",
                        "NOT_FOUND");
                }

                var oldFecha = original.Fecha;

                if (entity.TipoClima == TipoClima.Lluvia)
                {
                    var desde = entity.Fecha.Date;
                    var hasta = desde.AddDays(1);

                    var otros = await _repository.Query()
                        .Where(r =>
                            r.Id != original.Id
                            && r.IdCampo == entity.IdCampo
                            && r.TipoClima == TipoClima.Lluvia
                            && r.Fecha >= desde
                            && r.Fecha < hasta)
                        .ToListAsync();

                    if (otros.Any(r => r.Origen == OrigenRegistroClima.Manual))
                    {
                        return OperationResult<RegistroClima>.Failure(
                            "Ya existe un registro manual de lluvia para ese campo y fecha.",
                            "VALIDATION_ERROR");
                    }

                    // El manual resultante absorbe/elimina los automáticos del mismo campo/día
                    // para evitar doble conteo.
                    foreach (var otro in otros)
                    {
                        await _repository.DeleteAsync(otro);
                    }
                }

                // Solo se copian campos mutables; el payload no puede mover licencia,
                // campaña, auditoría ni el origen/procedencia del registro.
                original.Fecha = entity.Fecha;
                original.Milimetros = entity.Milimetros;
                original.TipoClima = entity.TipoClima;
                original.Observaciones = entity.Observaciones;
                original.IdCampo = entity.IdCampo;

                original.Origen = OrigenRegistroClima.Manual;
                original.Fuente = null;
                original.ClaveExterna = null;
                original.Confirmado = true;

                var result = await _unitOfWork.SaveAsync();
                if (result <= 0)
                {
                    return OperationResult<RegistroClima>.Failure(
                        "No se pudo actualizar el registro.",
                        "SAVE_FAILED");
                }

                var idLicencia = ResolverLicencia(original.IdLicencia);
                await SincronizarAvisosSafeAsync(idLicencia, oldFecha);
                if (original.Fecha.Date != oldFecha.Date)
                    await SincronizarAvisosSafeAsync(idLicencia, original.Fecha);

                return OperationResult<RegistroClima>.SuccessResult(original);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar el registro de clima con ID {Id}", entity?.Id ?? 0);
                return OperationResult<RegistroClima>.Failure("No se pudo actualizar el registro.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            RegistroClima? original = null;
            try
            {
                original = await _repository.Query().FirstOrDefaultAsync(x => x.Id == id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo leer el registro de clima {Id} antes de eliminar", id);
            }

            var result = await base.DeleteAsync(id);

            if (result.Success && original != null)
            {
                await SincronizarAvisosSafeAsync(
                    ResolverLicencia(original.IdLicencia),
                    original.Fecha);
            }

            return result;
        }

        public override async Task<OperationResult<List<RegistroClima>>> GetAllWithDetailsAsync()
        {
            var list = await GetQuery()
                     .Include(c => c.Campo)
                     .AsNoTracking()
                     .ToListAsync();

            return OperationResult<List<RegistroClima>>.SuccessResult(list);
        }

        public async Task<OperationResult<List<RegistroClima>>> GetByCampaniaAsync(int? idCampania)
        {
            var list = await GetQuery()
                     .Where(_ => _.IdCampania == idCampania || _.IdCampania == null)
                     .Include(c => c.Campo)
                     .AsNoTracking()
                     .ToListAsync();

            return OperationResult<List<RegistroClima>>.SuccessResult(list);
        }

        public async Task<OperationResult<List<RegistroClima>>> GetRegistroClimasAsync(int meses = 6, int idCampo = 0)
        {
            try
            {
                var fechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-meses);

                var query = GetQuery()
                    .Where(_ => _.Fecha >= fechaInicio)
                    .Where(_ => _.TipoClima == TipoClima.Lluvia || _.TipoClima == TipoClima.Granizo)
                    .AsNoTracking();

                if (idCampo > 0)
                {
                    query = query.Where(rc => rc.IdCampo == idCampo);
                }

                var lista = await query.ToListAsync();
                return OperationResult<List<RegistroClima>>.SuccessResult(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener Registro de clima {meses}, {idCampo}", meses, idCampo);
                return OperationResult<List<RegistroClima>>.Failure($"Error al obtener Registro de clima.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<RegistroClima>>> GetRegistroClimasHistoricoAsync(int meses = 6, int idCampo = 0)
        {
            try
            {
                var fechaFinActual = TimeHelper.GetArgentinaTime();
                var fechaInicioActual = fechaFinActual.AddMonths(-meses);

                // Mismo período del año anterior
                var fechaInicioHistorico = fechaInicioActual.AddYears(-1);
                var fechaFinHistorico = fechaFinActual.AddYears(-1);

                var query = GetQuery()
                    .Where(_ => _.Fecha >= fechaInicioHistorico && _.Fecha <= fechaFinHistorico)
                    .Where(_ => _.TipoClima == TipoClima.Lluvia || _.TipoClima == TipoClima.Granizo)
                    .AsNoTracking();

                if (idCampo > 0)
                {
                    query = query.Where(rc => rc.IdCampo == idCampo);
                }

                var lista = await query.ToListAsync();
                return OperationResult<List<RegistroClima>>.SuccessResult(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener Registro de clima histórico {meses}, {idCampo}", meses, idCampo);
                return OperationResult<List<RegistroClima>>.Failure($"Error al obtener Registro de clima histórico.", "DATABASE_ERROR");
            }
        }

        private int ResolverLicencia(int? idLicencia)
        {
            return idLicencia ?? _userContext.IdLicencia ?? 0;
        }

        private async Task SincronizarAvisosSafeAsync(int idLicencia, DateTime fecha)
        {
            if (idLicencia <= 0)
                return;

            try
            {
                await _notificacionService.SincronizarAvisosLluviaAsync(idLicencia, fecha);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "No se pudieron sincronizar los avisos de lluvia de la licencia {IdLicencia} para la fecha {Fecha}",
                    idLicencia, fecha);
            }
        }
    }
}
