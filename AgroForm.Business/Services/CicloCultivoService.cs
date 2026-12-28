using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class CicloCultivoService : ServiceBase<CicloCultivo>, ICicloCultivoService
    {
        public CicloCultivoService(IUnitOfWork unitOfWork, ILogger<CicloCultivoService> logger, IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public override async Task<OperationResult<CicloCultivo>> UpdateAsync(CicloCultivo entity)
        {
            try
            {
                if (!await ExisteEnLicenciaAsync<Lote>(entity.IdLote))
                {
                    return OperationResult<CicloCultivo>.Failure(
                        "El lote no existe o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
                }

                if (!await ExisteEnLicenciaAsync<Cultivo>(entity.IdCultivo))
                {
                    return OperationResult<CicloCultivo>.Failure(
                        "El cultivo no existe o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
                }

                return await base.UpdateAsync(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar el ciclo de cultivo {Id}", entity.Id);
                return OperationResult<CicloCultivo>.Failure(
                    "Ocurrió un problema al actualizar el ciclo de cultivo.",
                    "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Override of CreateAsync that adds cycle-specific logic:
        /// checks for an existing active cycle for the same lot+epoca,
        /// and sets FechaInicio/FechaFin defaults.
        /// </summary>
        public override async Task<OperationResult<CicloCultivo>> CreateAsync(CicloCultivo entity)
        {
            try
            {
                if (!await ExisteEnLicenciaAsync<Lote>(entity.IdLote))
                {
                    return OperationResult<CicloCultivo>.Failure(
                        "El lote no existe o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
                }

                if (!await ExisteEnLicenciaAsync<Cultivo>(entity.IdCultivo))
                {
                    return OperationResult<CicloCultivo>.Failure(
                        "El cultivo no existe o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
                }

                if (!_userContext.IdCampaña.HasValue)
                {
                    return OperationResult<CicloCultivo>.Failure(
                        "No hay una campaña activa para crear el ciclo de cultivo.",
                        "VALIDATION_ERROR");
                }

                // Check if there's already an active (non-closed) cycle for this lot + epoca
                var existingActivo = await _repository.Query()
                    .FirstOrDefaultAsync(c =>
                        c.IdLote == entity.IdLote &&
                        c.Epoca == entity.Epoca &&
                        c.FechaFin == null &&
                        c.IdCampania == _userContext.IdCampaña);

                if (existingActivo != null)
                {
                    _logger.LogInformation("Active cycle already exists for Lote={IdLote}, returning existing", entity.IdLote);
                    return OperationResult<CicloCultivo>.SuccessResult(existingActivo);
                }

                // Set default dates for new cycles
                entity.FechaInicio = TimeHelper.GetArgentinaTime();
                entity.FechaFin = null;

                // La campaña activa es obligatoria: CicloCultivo.IdCampania es una FK
                // no nullable y un ciclo sin campaña válida fallaría al persistir.
                entity.IdCampania = _userContext.IdCampaña.Value;

                return await base.CreateAsync(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating CicloCultivo for Lote={IdLote}", entity.IdLote);
                return OperationResult<CicloCultivo>.Failure($"Error al crear el ciclo de cultivo.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Convenience method that builds a CicloCultivo entity and delegates to CreateAsync.
        /// </summary>
        public async Task<OperationResult<CicloCultivo>> CrearCicloAsync(int idLote, int idCultivo, EpocaSiembra? epoca)
        {
            var ciclo = new CicloCultivo
            {
                IdLote = idLote,
                IdCultivo = idCultivo,
                Epoca = epoca
            };
            return await CreateAsync(ciclo);
        }

        /// <summary>
        /// Closes a crop cycle by setting FechaFin.
        /// </summary>
        public async Task<OperationResult<CicloCultivo>> CerrarCicloAsync(int idCicloCultivo)
        {
            try
            {
                var ciclo = await _repository.GetAsync(c => c.Id == idCicloCultivo);
                if (ciclo == null)
                {
                    return OperationResult<CicloCultivo>.Failure("No se encontró el ciclo de cultivo.", "NOT_FOUND");
                }

                ciclo.FechaFin = TimeHelper.GetArgentinaTime();
                return await UpdateAsync(ciclo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error closing CicloCultivo Id={IdCicloCultivo}", idCicloCultivo);
                return OperationResult<CicloCultivo>.Failure($"Error al cerrar el ciclo de cultivo.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Gets the active (non-closed) cycle for a given lot and optional epoca.
        /// </summary>
        public async Task<OperationResult<CicloCultivo?>> ObtenerCicloActivoAsync(int idLote, EpocaSiembra? epoca = null)
        {
            try
            {
                var query = _repository.Query()
                    .Where(c =>
                        c.IdLote == idLote &&
                        c.FechaFin == null &&
                        c.IdCampania == _userContext.IdCampaña);

                if (epoca.HasValue)
                {
                    query = query.Where(c => c.Epoca == epoca.Value);
                }

                var ciclo = await query
                    .Include(c => c.Cultivo)
                    .FirstOrDefaultAsync();

                return OperationResult<CicloCultivo?>.SuccessResult(ciclo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting active CicloCultivo for Lote={IdLote}", idLote);
                return OperationResult<CicloCultivo?>.Failure($"Error al obtener el ciclo activo.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Gets all active (non-closed) cycles of the current campaign in a single query.
        /// </summary>
        public async Task<OperationResult<List<CicloCultivo>>> ObtenerCiclosActivosAsync()
        {
            try
            {
                var ciclos = await _repository.Query()
                    .Where(c => c.FechaFin == null && c.IdCampania == _userContext.IdCampaña)
                    .ToListAsync();

                return OperationResult<List<CicloCultivo>>.SuccessResult(ciclos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting active CicloCultivos for current campaign");
                return OperationResult<List<CicloCultivo>>.Failure(
                    "Error al obtener los ciclos activos.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Gets all cycles for a given lot, ordered by FechaInicio descending.
        /// </summary>
        public async Task<OperationResult<List<CicloCultivo>>> ObtenerCiclosPorLoteAsync(int idLote)
        {
            try
            {
                var ciclos = await _repository.Query()
                    .Where(c => c.IdLote == idLote && c.IdCampania == _userContext.IdCampaña)
                    .Include(c => c.Cultivo)
                    .OrderByDescending(c => c.FechaInicio)
                    .ToListAsync();

                return OperationResult<List<CicloCultivo>>.SuccessResult(ciclos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting CicloCultivos for Lote={IdLote}", idLote);
                return OperationResult<List<CicloCultivo>>.Failure($"Error al obtener los ciclos.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Override of GetAllByCamapniaAsync that includes related entities and adds ordering.
        /// Replaces the former ObtenerCiclosCampaniaActualAsync.
        /// </summary>
        public override async Task<OperationResult<List<CicloCultivo>>> GetAllByCamapniaAsync()
        {
            try
            {
                var ciclos = await _repository.Query()
                    .Where(c => c.IdCampania == _userContext.IdCampaña)
                    .Include(c => c.Cultivo)
                    .Include(c => c.Lote)
                        .ThenInclude(l => l.Campo)
                    .Include(c => c.Siembras)
                    .Include(c => c.Riegos)
                    .Include(c => c.Fertilizaciones)
                    .Include(c => c.Pulverizaciones)
                    .Include(c => c.Monitoreos)
                    .Include(c => c.AnalisisSuelos)
                    .Include(c => c.Cosechas)
                    .Include(c => c.OtrasLabores)
                    .Include(c => c.Acopios)
                    .OrderByDescending(c => c.FechaInicio)
                    .ToListAsync();

                return OperationResult<List<CicloCultivo>>.SuccessResult(ciclos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting CicloCultivos for current campaign");
                return OperationResult<List<CicloCultivo>>.Failure($"Error al obtener los ciclos.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Override of GetByIdWithDetailsAsync that includes all related labor collections.
        /// Replaces the former ObtenerCicloConDetallesAsync.
        /// </summary>
        public override async Task<OperationResult<CicloCultivo>> GetByIdWithDetailsAsync(int id)
        {
            try
            {
                var ciclo = await _repository.Query()
                    .Where(c => c.Id == id)
                    .Include(c => c.Cultivo)
                    .Include(c => c.Lote)
                        .ThenInclude(l => l.Campo)
                    .Include(c => c.Campania)
                    .Include(c => c.Siembras)
                        .ThenInclude(s => s.Cultivo)
                    .Include(c => c.Riegos)
                    .Include(c => c.Fertilizaciones)
                    .Include(c => c.Pulverizaciones)
                    .Include(c => c.Monitoreos)
                    .Include(c => c.AnalisisSuelos)
                    .Include(c => c.Cosechas)
                    .Include(c => c.OtrasLabores)
                    .Include(c => c.Acopios)
                    .FirstOrDefaultAsync();

                if (ciclo == null)
                {
                    return OperationResult<CicloCultivo>.Failure("No se encontró el ciclo de cultivo.", "NOT_FOUND");
                }

                return OperationResult<CicloCultivo>.SuccessResult(ciclo);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting CicloCultivo details Id={Id}", id);
                return OperationResult<CicloCultivo>.Failure($"Error al obtener los detalles del ciclo.", "DATABASE_ERROR");
            }
        }
    }
}
