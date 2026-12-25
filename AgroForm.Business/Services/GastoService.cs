using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    public class GastoService : ServiceBase<Gasto>, IGastoService
    {
        public GastoService(IUnitOfWork unitOfWork, ILogger<GastoService> logger, IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            try
            {
                return await EfTransactionHelper.ExecuteAsync(_unitOfWork.Context, async () =>
                {
                    // El query filter global restringe a la licencia activa.
                    var entity = await _repository.Query().FirstOrDefaultAsync(x => x.Id == id);
                    if (entity == null)
                    {
                        return OperationResult.Failure(
                            "El registro que intenta eliminar no existe.", "NOT_FOUND");
                    }

                    var repoAdjuntos = _unitOfWork.Repository<AdjuntoOperacion>();
                    var adjuntos = await repoAdjuntos.Query()
                        .Where(a => a.TipoEntidad == TiposAdjuntoOperacion.Gasto && a.IdEntidad == id)
                        .ToListAsync();
                    if (adjuntos.Count > 0)
                        await repoAdjuntos.DeleteRangeAsync(adjuntos);

                    await _repository.DeleteAsync(entity);
                    var result = await _unitOfWork.SaveAsync();
                    if (result <= 0)
                    {
                        return OperationResult.Failure(
                            "No se pudo eliminar el registro de la base de datos.", "SAVE_FAILED");
                    }

                    return OperationResult.SuccessResult();
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el registro con ID {Id}", id);
                return OperationResult.Failure("No se pudo eliminar el registro.", "DATABASE_ERROR");
            }
        }
    }
}
