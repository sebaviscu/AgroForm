using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    public class CampoService : ServiceBase<Campo>, ICampoService
    {
        private readonly IPlanLicenciaService _planLicenciaService;

        public CampoService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<Campo>> logger,
            IUserContext userContext,
            IPlanLicenciaService planLicenciaService)
            : base(unitOfWork, logger, userContext)
        {
            _planLicenciaService = planLicenciaService;
        }

        public override IQueryable<Campo> GetQuery()
            => AlcanceClienteAsesor.FiltrarCampos(base.GetQuery(), _userContext);

        public override async Task<OperationResult<Campo>> CreateAsync(Campo entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<Campo>();

            if (entity == null)
                return OperationResult<Campo>.Failure("El campo es inválido.", "VALIDATION_ERROR");

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                var validacion = await _planLicenciaService.ValidarCreacionCampoAsync(entity);
                if (!validacion.Success)
                    return OperationResult<Campo>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                var validacionLotes = await ValidarYPrepararLotesAnidadosAsync(new[] { entity });
                if (!validacionLotes.Success)
                    return OperationResult<Campo>.Failure(validacionLotes.ErrorMessage, validacionLotes.ErrorCode);

                entity.Id = 0;
                LimpiarNavegacionesCampo(entity);

                return await base.CreateAsync(entity);
            });
        }

        public override async Task<OperationResult<List<Campo>>> CreateRangeAsync(List<Campo> entityList)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<List<Campo>>();

            if (entityList == null || entityList.Any(c => c == null))
            {
                return OperationResult<List<Campo>>.Failure(
                    "La lista de campos contiene un elemento inválido.", "VALIDATION_ERROR");
            }

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                var validacion = await _planLicenciaService.ValidarCreacionCamposAsync(entityList);
                if (!validacion.Success)
                    return OperationResult<List<Campo>>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                var validacionLotes = await ValidarYPrepararLotesAnidadosAsync(entityList);
                if (!validacionLotes.Success)
                    return OperationResult<List<Campo>>.Failure(validacionLotes.ErrorMessage, validacionLotes.ErrorCode);

                foreach (var campo in entityList)
                {
                    campo.Id = 0;
                    LimpiarNavegacionesCampo(campo);
                }

                return await base.CreateRangeAsync(entityList);
            });
        }

        public override async Task<OperationResult<Campo>> UpdateAsync(Campo entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<Campo>();

            if (entity == null)
                return OperationResult<Campo>.Failure("El campo es inválido.", "VALIDATION_ERROR");

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                var validacion = await _planLicenciaService.ValidarActualizacionCampoAsync(entity);
                if (!validacion.Success)
                    return OperationResult<Campo>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                return await base.UpdateAsync(entity);
            });
        }

        public override async Task<OperationResult<List<Campo>>> UpdateRangeAsync(List<Campo> entityList)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<List<Campo>>();

            if (entityList == null || entityList.Any(c => c == null))
            {
                return OperationResult<List<Campo>>.Failure(
                    "La lista de campos contiene un elemento inválido.", "VALIDATION_ERROR");
            }

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                var validacion = await _planLicenciaService.ValidarActualizacionCamposAsync(entityList);
                if (!validacion.Success)
                    return OperationResult<List<Campo>>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                return await base.UpdateRangeAsync(entityList);
            });
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura();

            return await base.DeleteAsync(id);
        }

        public override async Task<OperationResult> DeleteRangeAsync(List<int> ids)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura();

            return await base.DeleteRangeAsync(ids);
        }

        public override Task<OperationResult> ValidateAsync(Campo entity)
        {
            if (entity == null)
            {
                return Task.FromResult(OperationResult.Failure(
                    "El campo es inválido.", "VALIDATION_ERROR"));
            }

            if (entity.SuperficieHectareas.HasValue && entity.SuperficieHectareas.Value <= 0m)
            {
                return Task.FromResult(OperationResult.Failure(
                    "La superficie del campo debe ser mayor a cero.", "VALIDATION_ERROR"));
            }

            return base.ValidateAsync(entity);
        }

        private async Task<OperationResult> ValidarYPrepararLotesAnidadosAsync(IReadOnlyCollection<Campo> campos)
        {
            var lotes = campos
                .Where(c => c.Lotes != null)
                .SelectMany(c => c.Lotes!)
                .ToList();
            if (lotes.Count == 0)
                return OperationResult.SuccessResult();

            if (lotes.Any(l => l == null))
            {
                return OperationResult.Failure(
                    "La lista de lotes contiene un lote inválido.", "VALIDATION_ERROR");
            }

            var idLicencia = _userContext.IdLicencia;
            var idCampania = _userContext.IdCampaña;
            if (!idCampania.HasValue)
            {
                return OperationResult.Failure(
                    "No hay una campaña activa para crear los lotes del campo.", "NO_CAMPAIGN");
            }

            var campaniaValida = await _unitOfWork.Repository<Campania>().Query()
                .AnyAsync(c => c.Id == idCampania.Value && c.IdLicencia == idLicencia);
            if (!campaniaValida)
            {
                return OperationResult.Failure(
                    "La campaña activa no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
            }

            foreach (var lote in lotes)
            {
                if (lote.IdCampania != 0 && lote.IdCampania != idCampania.Value)
                {
                    return OperationResult.Failure(
                        "La campaña del lote no pertenece a la campaña activa de su licencia.", "VALIDATION_ERROR");
                }
            }

            var validacionPlan = await _planLicenciaService.ValidarCreacionLotesAsync(lotes);
            if (!validacionPlan.Success)
                return validacionPlan;

            foreach (var lote in lotes)
            {
                LoteService.LimpiarNavegaciones(lote);
                lote.Id = 0;
                lote.IdCampo = 0;
                lote.IdCampania = idCampania.Value;
            }

            return OperationResult.SuccessResult();
        }

        private static void LimpiarNavegacionesCampo(Campo campo)
        {
            campo.RegistrosClima = new();
        }

        public override async Task<OperationResult<List<Campo>>> GetAllWithDetailsAsync()
        {
            try
            {
                // El filtro de IdLicencia es global. Aquí solo aplicamos los detalles específicos.
                var campos = await GetQuery()
                    .Include(c => c.Lotes.Where(l => l.IdCampania == _userContext.IdCampaña))
                    .AsNoTracking()
                    .ToListAsync();

                var camposFiltrados = campos.Where(c => c.Lotes.Any()).ToList();

                return OperationResult<List<Campo>>.SuccessResult(camposFiltrados);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer todos los registros con detalles de Campo");
                return OperationResult<List<Campo>>.Failure($"Ocurrió un problema al leer los registros.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<Campo>> GetByIdWithDetailsAsync(int id)
        {
            try
            {
                var entity = await GetQuery()
                    .Include(c => c.Lotes.Where(l => l.IdCampania == _userContext.IdCampaña))
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (entity == null)
                    return OperationResult<Campo>.Failure("No se encontró el registro", "NOT_FOUND");

                return OperationResult<Campo>.SuccessResult(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer el registro con detalles con ID {Id}", id);
                return OperationResult<Campo>.Failure($"Ocurrió un problema al leer el registro.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<Campo>> GetHistorialByIdAsync(int id)
        {
            try
            {
                var entity = await GetQuery()
                    .Include(c => c.Lotes)
                        .ThenInclude(l => l.CicloCultivos)
                            .ThenInclude(cc => cc.Campania)
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == id);

                if (entity == null)
                    return OperationResult<Campo>.Failure("No se encontró el registro", "NOT_FOUND");

                return OperationResult<Campo>.SuccessResult(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer el historial del campo con ID {Id}", id);
                return OperationResult<Campo>.Failure($"Ocurrió un problema al leer el historial.", "DATABASE_ERROR");
            }
        }
    }
}
