using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Unidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    public class ProductoService : ServiceBase<Producto>, IProductoService
    {
        public ProductoService(IUnitOfWork unitOfWork, ILogger<ServiceBase<Producto>> logger, IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public override async Task<OperationResult<List<Producto>>> GetAllAsync()
        {
            try
            {
                var list = await GetQuery()
                    .AsNoTracking()
                    .Include(p => p.UnidadMedida)
                    .Include(p => p.Catalogo)
                    .OrderBy(p => p.Nombre)
                    .ThenBy(p => p.Id)
                    .ToListAsync();
                return OperationResult<List<Producto>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar productos");
                return OperationResult<List<Producto>>.Failure("No se pudieron leer los productos.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<Producto>> GetByIdAsync(int id)
        {
            try
            {
                var entity = await GetQuery()
                    .AsNoTracking()
                    .Include(p => p.UnidadMedida)
                    .Include(p => p.Catalogo)
                    .FirstOrDefaultAsync(p => p.Id == id);
                if (entity == null)
                    return OperationResult<Producto>.Failure("No se encontró el registro", "NOT_FOUND");

                return OperationResult<Producto>.SuccessResult(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer el producto con ID {Id}", id);
                return OperationResult<Producto>.Failure("No se pudo leer el registro.", "DATABASE_ERROR");
            }
        }

        public override Task<OperationResult> ValidateAsync(Producto entity)
        {
            if (entity == null)
                return Task.FromResult(OperationResult.Failure("El producto es inválido.", "VALIDATION_ERROR"));

            if (string.IsNullOrWhiteSpace(entity.Nombre))
                return Task.FromResult(OperationResult.Failure("El nombre del producto es obligatorio.", "VALIDATION_ERROR"));

            if (entity.Nombre.Length > 150)
                return Task.FromResult(OperationResult.Failure("El nombre del producto no puede superar los 150 caracteres.", "VALIDATION_ERROR"));

            if (!Enum.IsDefined(typeof(TipoProductoStockEnum), entity.Tipo))
                return Task.FromResult(OperationResult.Failure("El tipo de producto no es válido.", "VALIDATION_ERROR"));

            if (entity.StockMinimo.HasValue && entity.StockMinimo.Value < 0)
                return Task.FromResult(OperationResult.Failure("El stock mínimo no puede ser negativo.", "VALIDATION_ERROR"));

            if (entity.CostoReferencia.HasValue && entity.CostoReferencia.Value < 0)
                return Task.FromResult(OperationResult.Failure("El costo de referencia no puede ser negativo.", "VALIDATION_ERROR"));

            if (entity.Observacion != null && entity.Observacion.Length > 500)
                return Task.FromResult(OperationResult.Failure("La observación del producto no puede superar los 500 caracteres.", "VALIDATION_ERROR"));

            if (entity.RegistroSENASA != null && entity.RegistroSENASA.Length > 50)
                return Task.FromResult(OperationResult.Failure("El registro SENASA no puede superar los 50 caracteres.", "VALIDATION_ERROR"));

            if (entity.PrincipioActivo != null && entity.PrincipioActivo.Length > 200)
                return Task.FromResult(OperationResult.Failure("El principio activo no puede superar los 200 caracteres.", "VALIDATION_ERROR"));

            if (entity.CarenciaDias.HasValue && entity.CarenciaDias.Value < 0)
                return Task.FromResult(OperationResult.Failure("Los días de carencia no pueden ser negativos.", "VALIDATION_ERROR"));

            if (entity.PeriodoReingresoHoras.HasValue && entity.PeriodoReingresoHoras.Value < 0)
                return Task.FromResult(OperationResult.Failure("El período de reingreso no puede ser negativo.", "VALIDATION_ERROR"));

            return ValidarReferenciasAsync(entity);
        }

        private async Task<OperationResult> ValidarReferenciasAsync(Producto entity)
        {
            if (entity.IdUnidadMedida.HasValue)
            {
                var idUnidad = entity.IdUnidadMedida.Value;
                var unidadValida = idUnidad > 0
                    && await _unitOfWork.Repository<UnidadMedida>().Query()
                        .AnyAsync(u => u.Id == idUnidad && u.Activo);
                if (!unidadValida)
                {
                    return OperationResult.Failure(
                        "La unidad de medida no existe o no está activa.", "VALIDATION_ERROR");
                }
            }

            if (entity.IdCatalogo.HasValue)
            {
                var idCatalogo = entity.IdCatalogo.Value;
                var catalogoValido = idCatalogo > 0
                    && await _unitOfWork.Repository<Catalogo>().Query()
                        .AnyAsync(c => c.Id == idCatalogo);
                if (!catalogoValido)
                {
                    return OperationResult.Failure(
                        "El catálogo no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                }
            }

            return await base.ValidateAsync(entity);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            try
            {
                var producto = await _repository.Query().FirstOrDefaultAsync(p => p.Id == id);
                if (producto == null)
                {
                    return OperationResult.Failure(
                        "El registro que intenta eliminar no existe.", "NOT_FOUND");
                }

                var tieneHistorial = await _unitOfWork.Repository<MovimientoStock>().Query()
                        .AnyAsync(m => m.IdProducto == id)
                    || await _unitOfWork.Repository<StockProductoDeposito>().Query()
                        .AnyAsync(s => s.IdProducto == id)
                    || await _unitOfWork.Repository<CompraProductoDetalle>().Query()
                        .AnyAsync(d => d.IdProducto == id);

                if (tieneHistorial)
                {
                    // Baja lógica: preserva stock, movimientos y compras históricas.
                    producto.Activo = false;
                    await _repository.UpdateAsync(producto);
                    await _unitOfWork.SaveAsync();
                    return OperationResult.SuccessResult();
                }

                await _repository.DeleteAsync(producto);
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el producto con ID {Id}", id);
                return OperationResult.Failure("No se pudo eliminar el producto.", "DATABASE_ERROR");
            }
        }
    }
}
