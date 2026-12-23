using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Depósitos de una licencia. El depósito predeterminado se crea de forma
    /// perezosa en la primera operación de stock (no requiere migrar licencias
    /// existentes) y siempre hay a lo sumo uno activo por licencia.
    /// </summary>
    public class DepositoService : ServiceBase<Deposito>, IDepositoService
    {
        public DepositoService(IUnitOfWork unitOfWork, ILogger<ServiceBase<Deposito>> logger, IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public async Task<OperationResult<Deposito>> ObtenerDepositoPredeterminadoAsync()
        {
            try
            {
                if (!_userContext.IdLicencia.HasValue)
                {
                    return OperationResult<Deposito>.Failure(
                        "No hay una licencia activa para operar con depósitos.", "VALIDATION_ERROR");
                }

                var repo = _unitOfWork.Repository<Deposito>();
                var predeterminado = await repo.Query()
                    .FirstOrDefaultAsync(d => d.Activo && d.EsPredeterminado);
                if (predeterminado != null)
                    return OperationResult<Deposito>.SuccessResult(predeterminado);

                var activo = await repo.Query()
                    .OrderBy(d => d.Id)
                    .FirstOrDefaultAsync(d => d.Activo);
                if (activo != null)
                {
                    activo.EsPredeterminado = true;
                    await _unitOfWork.SaveAsync();
                    return OperationResult<Deposito>.SuccessResult(activo);
                }

                var nuevo = new Deposito
                {
                    Nombre = "Depósito principal",
                    Activo = true,
                    EsPredeterminado = true
                };
                try
                {
                    await repo.AddAsync(nuevo);
                    await _unitOfWork.SaveAsync();
                    return OperationResult<Deposito>.SuccessResult(nuevo);
                }
                catch (DbUpdateException ex) when (EsColisionPredeterminado(ex))
                {
                    // Otra operación concurrente creó el depósito predeterminado:
                    // se descarta el intento y se devuelve el existente.
                    _unitOfWork.Context.Entry(nuevo).State = EntityState.Detached;
                    var concurrente = await repo.Query()
                        .FirstOrDefaultAsync(d => d.Activo && d.EsPredeterminado)
                        ?? await repo.Query().OrderBy(d => d.Id).FirstOrDefaultAsync(d => d.Activo);
                    if (concurrente != null)
                        return OperationResult<Deposito>.SuccessResult(concurrente);
                    throw;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el depósito predeterminado");
                return OperationResult<Deposito>.Failure(
                    "No se pudo obtener el depósito predeterminado.", "DATABASE_ERROR");
            }
        }

        private static bool EsColisionPredeterminado(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_Depositos_IdLicencia_Predeterminado", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        public override async Task<OperationResult<Deposito>> CreateAsync(Deposito entity)
        {
            if (entity == null)
                return OperationResult<Deposito>.Failure("El depósito es inválido.", "VALIDATION_ERROR");

            try
            {
                if (entity.EsPredeterminado)
                    await QuitarPredeterminadoAsync(entity.Id);

                return await base.CreateAsync(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear el depósito");
                return OperationResult<Deposito>.Failure("No se pudo crear el depósito.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<Deposito>> UpdateAsync(Deposito entity)
        {
            if (entity == null)
                return OperationResult<Deposito>.Failure("El depósito es inválido.", "VALIDATION_ERROR");

            try
            {
                if (entity.EsPredeterminado)
                    await QuitarPredeterminadoAsync(entity.Id);

                return await base.UpdateAsync(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar el depósito con ID {Id}", entity.Id);
                return OperationResult<Deposito>.Failure("No se pudo actualizar el depósito.", "DATABASE_ERROR");
            }
        }

        public override Task<OperationResult> ValidateAsync(Deposito entity)
        {
            if (entity == null)
                return Task.FromResult(OperationResult.Failure("El depósito es inválido.", "VALIDATION_ERROR"));

            if (string.IsNullOrWhiteSpace(entity.Nombre))
                return Task.FromResult(OperationResult.Failure("El nombre del depósito es obligatorio.", "VALIDATION_ERROR"));

            if (entity.Nombre.Length > 150)
                return Task.FromResult(OperationResult.Failure("El nombre del depósito no puede superar los 150 caracteres.", "VALIDATION_ERROR"));

            if (entity.Direccion != null && entity.Direccion.Length > 250)
                return Task.FromResult(OperationResult.Failure("La dirección del depósito no puede superar los 250 caracteres.", "VALIDATION_ERROR"));

            if (entity.Observacion != null && entity.Observacion.Length > 500)
                return Task.FromResult(OperationResult.Failure("La observación del depósito no puede superar los 500 caracteres.", "VALIDATION_ERROR"));

            return base.ValidateAsync(entity);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            try
            {
                var deposito = await _repository.Query().FirstOrDefaultAsync(d => d.Id == id);
                if (deposito == null)
                {
                    return OperationResult.Failure(
                        "El registro que intenta eliminar no existe.", "NOT_FOUND");
                }

                var tieneMovimientos = await _unitOfWork.Repository<MovimientoStock>().Query()
                    .AnyAsync(m => m.IdDeposito == id)
                    || await _unitOfWork.Repository<StockProductoDeposito>().Query()
                        .AnyAsync(s => s.IdDeposito == id);

                if (tieneMovimientos)
                {
                    // Baja lógica: no se borra físicamente un depósito con historial.
                    deposito.Activo = false;
                    deposito.EsPredeterminado = false;
                    await _repository.UpdateAsync(deposito);
                    await _unitOfWork.SaveAsync();
                    return OperationResult.SuccessResult();
                }

                await _repository.DeleteAsync(deposito);
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el depósito con ID {Id}", id);
                return OperationResult.Failure("No se pudo eliminar el depósito.", "DATABASE_ERROR");
            }
        }

        private async Task QuitarPredeterminadoAsync(int exceptoId)
        {
            var actuales = await _repository.Query()
                .Where(d => d.EsPredeterminado && d.Id != exceptoId)
                .ToListAsync();

            foreach (var deposito in actuales)
                deposito.EsPredeterminado = false;
        }
    }
}
