using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class PrecioGranoService : ServiceBase<PrecioGrano>, IPrecioGranoService
    {
        public PrecioGranoService(IUnitOfWork unitOfWork, ILogger<ServiceBase<PrecioGrano>> logger, IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public override async Task<OperationResult<List<PrecioGrano>>> GetAllByCamapniaAsync()
        {
            try
            {
                var idCampania = _userContext.IdCampaña;
                var list = await GetQuery()
                    .AsNoTracking()
                    .Include(p => p.Cultivo)
                    .Include(p => p.Campania)
                    .Where(p => idCampania.HasValue && p.IdCampania == idCampania.Value)
                    .OrderBy(p => p.Cultivo != null ? p.Cultivo.Nombre : string.Empty)
                    .ThenBy(p => p.Id)
                    .ToListAsync();

                return OperationResult<List<PrecioGrano>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar precios de grano de la campaña activa");
                return OperationResult<List<PrecioGrano>>.Failure("No se pudieron leer los precios de grano.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<PrecioGrano>> CreateAsync(PrecioGrano entity)
        {
            if (!_userContext.IdCampaña.HasValue)
                return OperationResult<PrecioGrano>.Failure("No hay una campaña activa para configurar el precio de grano.", "NO_CAMPAIGN");

            // La campaña activa sale de la sesión/claims, nunca del payload.
            entity.IdCampania = _userContext.IdCampaña.Value;
            return await base.CreateAsync(entity);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            try
            {
                var precio = await GetQuery().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
                if (precio == null)
                    return OperationResult.Failure("El registro que intenta eliminar no existe.", "NOT_FOUND");

                var campania = await _unitOfWork.Repository<Campania>().GetAsync(c => c.Id == precio.IdCampania);
                if (campania == null)
                    return OperationResult.Failure("El registro que intenta eliminar no existe.", "NOT_FOUND");

                if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                    || campania.EstadosCampania == EstadosCamapaña.Cancelada)
                    return OperationResult.Failure("No se pueden eliminar precios de grano de una campaña finalizada o cancelada.", "VALIDATION_ERROR");

                return await base.DeleteAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el precio de grano con ID {Id}", id);
                return OperationResult.Failure("No se pudo eliminar el precio de grano.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult> ValidateAsync(PrecioGrano entity)
        {
            if (entity.PrecioTonelada <= 0)
                return OperationResult.Failure("El precio por tonelada debe ser mayor a cero.", "VALIDATION_ERROR");

            if (entity.PrecioToneladaARS <= 0 || entity.PrecioToneladaUSD <= 0)
                return OperationResult.Failure("Los importes en ARS y USD deben ser mayores a cero.", "VALIDATION_ERROR");

            if (entity.IdMoneda != (int)Monedas.Peso && entity.IdMoneda != (int)Monedas.DolarOficial)
                return OperationResult.Failure("La moneda del precio de grano debe ser pesos o dólares.", "VALIDATION_ERROR");

            if (entity.FechaVigencia == default)
                return OperationResult.Failure("La fecha de vigencia es obligatoria.", "VALIDATION_ERROR");

            var campania = await _unitOfWork.Repository<Campania>().GetAsync(c => c.Id == entity.IdCampania);
            if (campania == null)
                return OperationResult.Failure("La campaña no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

            if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                || campania.EstadosCampania == EstadosCamapaña.Cancelada)
                return OperationResult.Failure("No se pueden configurar precios de grano sobre una campaña finalizada o cancelada.", "VALIDATION_ERROR");

            if (!await ExisteEnLicenciaAsync<Cultivo>(entity.IdCultivo))
                return OperationResult.Failure("El cultivo no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

            var duplicado = await GetQuery().AnyAsync(p =>
                p.Id != entity.Id
                && p.IdCampania == entity.IdCampania
                && p.IdCultivo == entity.IdCultivo);

            if (duplicado)
                return OperationResult.Failure("Ya existe un precio de grano configurado para ese cultivo en la campaña.", "DUPLICATE");

            return OperationResult.SuccessResult();
        }
    }
}
