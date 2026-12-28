using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    public class ServiceBase<T> : IServiceBase<T> where T : EntityBase
    {
        protected readonly IUnitOfWork _unitOfWork;
        protected readonly ILogger _logger;
        protected readonly IUserContext _userContext;
        protected readonly IGenericRepository<T> _repository;

        public ServiceBase(IUnitOfWork unitOfWork, ILogger logger, IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _repository = _unitOfWork.Repository<T>();
        }

        public virtual async Task<OperationResult<List<T>>> GetAllAsync()
        {
            try
            {
                // El filtro por licencia lo aplica el query filter global de EF Core;
                // GetQuery() permite además aplicar alcances por servicio (p. ej. ClienteAsesor).
                var list = await GetQuery().AsNoTracking().ToListAsync();
                return OperationResult<List<T>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer todos los registros de {TypeName}", typeof(T).Name);
                return OperationResult<List<T>>.Failure($"No se pudieron leer los registros.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult<List<T>>> GetAllByCamapniaAsync()
        {
            try
            {
                IQueryable<T> query = GetQuery().AsNoTracking();

                if (typeof(IEntityBaseWithCampania).IsAssignableFrom(typeof(T)))
                {
                    // Solo filtrar por campaña si el claim tiene un valor
                    if (_userContext.IdCampaña.HasValue)
                    {
                        query = query.Where(e => EF.Property<int>(e, "IdCampania") == _userContext.IdCampaña.Value);
                    }
                    else
                    {
                        // Si no hay campaña activa, no devolver registros
                        query = query.Where(e => false);
                    }
                }

                var list = await query.ToListAsync();
                return OperationResult<List<T>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer los registros de {TypeName} por campaña", typeof(T).Name);
                return OperationResult<List<T>>.Failure($"No se pudieron leer los registros.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult<List<T>>> GetAllWithDetailsAsync()
        {
            return await GetAllAsync();
        }

        public virtual async Task<OperationResult<T>> GetByIdAsync(int id)
        {
            try
            {
                // El query filter global ya restringe por licencia; GetQuery()
                // agrega el alcance del servicio si corresponde.
                var entity = await GetQuery()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == id);

                if (entity == null)
                    return OperationResult<T>.Failure("No se encontró el registro", "NOT_FOUND");

                return OperationResult<T>.SuccessResult(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer el registro con ID {Id}", id);
                return OperationResult<T>.Failure($"No se pudo leer el registro.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult<T>> GetByIdWithDetailsAsync(int id)
        {
            return await GetByIdAsync(id);
        }

        public virtual async Task<OperationResult<T>> CreateAsync(T entity)
        {
            try
            {
                var validationResult = await ValidateAsync(entity);
                if (!validationResult.Success)
                    return OperationResult<T>.Failure(validationResult.ErrorMessage);

                // Las entidades estrictas reciben IdLicencia en SaveChanges (write guard).
                // Las opcionales (catálogos/usuarios) conservan el comportamiento global/propio.
                if (entity is IOptionalLicenciaEntity entidadOpcional)
                {
                    if (!_userContext.IsSuperAdmin || _userContext.IdLicencia.HasValue)
                    {
                        entidadOpcional.IdLicencia = _userContext.IdLicencia;
                    }
                }

                if (entity is IEntityBaseWithCampania entidadConCampania && _userContext.IdCampaña.HasValue)
                    entidadConCampania.IdCampania = _userContext.IdCampaña.Value;

                if (entity is IEntityBaseWithMoneda entidadConMoneda)
                    entidadConMoneda.IdMoneda = (int)_userContext.User.Moneda;

                await _repository.AddAsync(entity);
                int result = await _unitOfWork.SaveAsync();

                if (result > 0)
                    return OperationResult<T>.SuccessResult(entity);

                return OperationResult<T>.Failure("No se pudo insertar el registro en la base de datos.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al insertar el registro {TypeName}", typeof(T).Name);
                return OperationResult<T>.Failure($"No se pudo insertar el registro.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult<List<T>>> CreateRangeAsync(List<T> entityList)
        {
            if (entityList == null)
                return OperationResult<List<T>>.Failure("La lista de registros es obligatoria.", "VALIDATION_ERROR");
            if (entityList.Count == 0)
                return OperationResult<List<T>>.Failure("La lista de registros no puede estar vacía.", "VALIDATION_ERROR");

            try
            {
                foreach (var entity in entityList)
                {
                    var validationResult = await ValidateAsync(entity);
                    if (!validationResult.Success)
                        return OperationResult<List<T>>.Failure($"Error de validacion en el registro: {validationResult.ErrorMessage}", "VALIDATION_ERROR");

                    // Las entidades estrictas reciben IdLicencia en SaveChanges (write guard).
                    if (entity is IOptionalLicenciaEntity entidadOpcional)
                    {
                        if (!_userContext.IsSuperAdmin || _userContext.IdLicencia.HasValue)
                        {
                            entidadOpcional.IdLicencia = _userContext.IdLicencia;
                        }
                    }

                    if (entity is IEntityBaseWithCampania entidadConCampania && _userContext.IdCampaña.HasValue)
                        entidadConCampania.IdCampania = _userContext.IdCampaña.Value;
                }

                await _repository.AddRangeAsync(entityList);
                int result = await _unitOfWork.SaveAsync();

                if (result > 0)
                    return OperationResult<List<T>>.SuccessResult(entityList);

                return OperationResult<List<T>>.Failure("No se pudieron insertar los registros.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al insertar {Count} registros", entityList.Count);
                return OperationResult<List<T>>.Failure($"No se pudieron insertar los registros.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult<T>> UpdateAsync(T entity)
        {
            try
            {
                // Cargar la entidad real (tracked y ya filtrada por licencia).
                var original = await _repository.Query().FirstOrDefaultAsync(x => x.Id == entity.Id);
                if (original == null)
                    return OperationResult<T>.Failure("El registro que intenta actualizar no existe.", "NOT_FOUND");

                // Un usuario de licencia no puede modificar registros globales.
                if (original is IOptionalLicenciaEntity opcional
                    && opcional.IdLicencia == null
                    && !_userContext.IsSuperAdmin)
                {
                    return OperationResult<T>.Failure("El registro que intenta actualizar no existe.", "NOT_FOUND");
                }

                // Copiar solo campos mutables: nunca Id, IdLicencia, auditoría ni
                // campos marcados [NonUpdatable]. Esto elimina el mass assignment.
                // IdCampania tampoco se toca: editar un registro histórico no debe
                // moverlo silenciosamente a la campaña activa.
                CopiarPropiedadesMutables(original, entity);

                var validationResult = await ValidateAsync(original);
                if (!validationResult.Success)
                    return OperationResult<T>.Failure(validationResult.ErrorMessage, "VALIDATION_ERROR");

                int result = await _unitOfWork.SaveAsync();

                if (result > 0)
                    return OperationResult<T>.SuccessResult(original);

                return OperationResult<T>.Failure("No se pudo actualizar el registro en la base de datos.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar el registro con ID {Id}", entity.Id);
                return OperationResult<T>.Failure($"No se pudo actualizar el registro.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult<List<T>>> UpdateRangeAsync(List<T> entityList)
        {
            if (entityList == null)
                return OperationResult<List<T>>.Failure("La lista de registros es obligatoria.", "VALIDATION_ERROR");
            if (entityList.Count == 0)
                return OperationResult<List<T>>.Failure("La lista de registros no puede estar vacía.", "VALIDATION_ERROR");

            try
            {
                var ids = entityList.Select(e => e.Id).Distinct().ToList();

                // Cargar los originales ya filtrados por licencia y copiar solo
                // campos mutables. Nunca se actualiza una entidad detached con
                // los valores del cliente (mass assignment / cross-license).
                var originales = await _repository.Query()
                    .Where(e => ids.Contains(e.Id))
                    .ToListAsync();

                if (originales.Count != ids.Count)
                {
                    return OperationResult<List<T>>.Failure(
                        "Uno o más registros no existen o no pertenecen a su licencia.",
                        "NOT_FOUND");
                }

                foreach (var entity in entityList)
                {
                    var original = originales.First(o => o.Id == entity.Id);

                    if (original is IOptionalLicenciaEntity opcional
                        && opcional.IdLicencia == null
                        && !_userContext.IsSuperAdmin)
                    {
                        return OperationResult<List<T>>.Failure(
                            "Uno o más registros no existen o no pertenecen a su licencia.",
                            "NOT_FOUND");
                    }

                    CopiarPropiedadesMutables(original, entity);
                }

                await _repository.UpdateRangeAsync(originales);
                int result = await _unitOfWork.SaveAsync();

                if (result > 0)
                    return OperationResult<List<T>>.SuccessResult(originales);

                return OperationResult<List<T>>.Failure("No se pudieron actualizar los registros.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar {Count} registros", entityList.Count);
                return OperationResult<List<T>>.Failure($"No se pudieron actualizar los registros.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult> DeleteAsync(int id)
        {
            try
            {
                // El query filter global restringe a la licencia activa.
                var entity = await _repository.Query().FirstOrDefaultAsync(x => x.Id == id);

                if (entity == null)
                    return OperationResult.Failure("El registro que intenta eliminar no existe.", "NOT_FOUND");

                // Un usuario de licencia no puede borrar registros globales.
                if (entity is IOptionalLicenciaEntity opcional
                    && opcional.IdLicencia == null
                    && !_userContext.IsSuperAdmin)
                {
                    return OperationResult.Failure("El registro que intenta eliminar no existe.", "NOT_FOUND");
                }

                await _repository.DeleteAsync(entity);
                int result = await _unitOfWork.SaveAsync();

                return result > 0 ? OperationResult.SuccessResult() : OperationResult.Failure("No se pudo eliminar el registro de la base de datos.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el registro con ID {Id}", id);
                return OperationResult.Failure($"No se pudo eliminar el registro.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<OperationResult> DeleteRangeAsync(List<int> ids)
        {
            if (ids == null)
                return OperationResult.Failure("La lista de identificadores es obligatoria.", "VALIDATION_ERROR");
            if (ids.Count == 0)
                return OperationResult.Failure("La lista de identificadores no puede estar vacía.", "VALIDATION_ERROR");

            try
            {
                var entities = await _repository.Query()
                    .Where(x => ids.Contains(x.Id))
                    .ToListAsync();
                await _repository.DeleteRangeAsync(entities);
                int result = await _unitOfWork.SaveAsync();

                return result > 0 ? OperationResult.SuccessResult() : OperationResult.Failure("No se pudieron eliminar los registros.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar los registros");
                return OperationResult.Failure($"No se pudieron eliminar los registros.", "DATABASE_ERROR");
            }
        }

        public virtual async Task<bool> ExistsAsync(int id)
        {
            return await GetQuery().AnyAsync(x => x.Id == id);
        }

        public virtual async Task<OperationResult> ValidateAsync(T entity)
        {
            return await Task.FromResult(OperationResult.SuccessResult());
        }

        public virtual IQueryable<T> GetQuery()
        {
            // El query filter global "TenantFilter" ya restringe por licencia.
            return _repository.Query();
        }

        /// <summary>
        /// Verifica que una referencia (campo, lote, campaña, cultivo) exista
        /// dentro de la licencia activa. El query filter del repositorio hace
        /// que una fila de otra licencia se comporte como inexistente.
        /// </summary>
        protected async Task<bool> ExisteEnLicenciaAsync<TReferencia>(int id)
            where TReferencia : EntityBase
        {
            if (id <= 0)
                return false;

            return await _unitOfWork.Repository<TReferencia>()
                .GetAsync(e => e.Id == id) != null;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, System.Reflection.PropertyInfo[]> MutablePropertiesCache = new();

        /// <summary>
        /// Copia únicamente propiedades mutables, excluyendo claves, tenant,
        /// auditoría y cualquier propiedad marcada [NonUpdatable].
        /// </summary>
        private static void CopiarPropiedadesMutables(T destino, T origen)
        {
            var propiedades = MutablePropertiesCache.GetOrAdd(typeof(T), tipo =>
                tipo.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                    .Where(p => p.CanRead && p.CanWrite)
                    .Where(p => !p.IsDefined(typeof(NonUpdatableAttribute), inherit: true))
                    // Solo escalares: nunca navegaciones ni colecciones.
                    .Where(p => p.PropertyType.IsValueType
                             || p.PropertyType == typeof(string)
                             || p.PropertyType == typeof(byte[]))
                    .Where(p => p.Name != nameof(EntityBase.Id)
                             && p.Name != "IdLicencia"
                             && p.Name != "IdCampania")
                    .ToArray());

            foreach (var propiedad in propiedades)
            {
                propiedad.SetValue(destino, propiedad.GetValue(origen));
            }
        }
    }

    public abstract class ClaimBase
    {
    }
        

    public class OperationResult<T>
    {
        public bool Success { get; set; }
        public T Data { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
        public string ErrorCode { get; set; } = string.Empty;

        public static OperationResult<T> SuccessResult(T data) => new() { Success = true, Data = data };
        public static OperationResult<T> Failure(string errorMessage, string errorCode = "") => new() { Success = false, ErrorMessage = errorMessage, ErrorCode = errorCode };

        public override string ToString()
        {
            var result = $"OperationResult<{typeof(T).Name}>: Success={Success}";
            
            if (!string.IsNullOrEmpty(ErrorMessage))
                result += $", ErrorMessage=\"{ErrorMessage}\"";
            
            if (!string.IsNullOrEmpty(ErrorCode))
                result += $", ErrorCode=\"{ErrorCode}\"";
            
            if (Success && Data != null)
                result += $", Data={Data}";
            
            return result;
        }
    }

    public class OperationResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
        public string ErrorCode { get; set; } = string.Empty;

        public static OperationResult SuccessResult() => new() { Success = true };
        public static OperationResult Failure(string errorMessage, string errorCode = "") => new() { Success = false, ErrorMessage = errorMessage, ErrorCode = errorCode };

        public override string ToString()
        {
            var result = $"OperationResult: Success={Success}";
            
            if (!string.IsNullOrEmpty(ErrorMessage))
                result += $", ErrorMessage=\"{ErrorMessage}\"";
            
            if (!string.IsNullOrEmpty(ErrorCode))
                result += $", ErrorCode=\"{ErrorCode}\"";
            
            return result;
        }
    }
}