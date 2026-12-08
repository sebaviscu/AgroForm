namespace AgroForm.Data.Repository
{
    using AgroForm.Data.DBContext;
    using AgroForm.Model.Tenancy;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Storage;
    using System.Linq.Expressions;

    public class GenericRepository<TEntity> : IGenericRepository<TEntity> where TEntity : class
    {
        private readonly AppDbContext _context;

        public GenericRepository(AppDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<TEntity?> GetAsync(Expression<Func<TEntity, bool>> filtro)
        {
            return await _context.Set<TEntity>().AsNoTracking().FirstOrDefaultAsync(filtro);
        }

        public async Task<List<TEntity>> GetAllAsync(Expression<Func<TEntity, bool>>? filtro = null)
        {
            IQueryable<TEntity> query = _context.Set<TEntity>();
            if (filtro != null)
                query = query.Where(filtro);
            return await query.AsNoTracking().ToListAsync();
        }

        public async Task<TEntity> AddAsync(TEntity entidad)
        {
            await _context.Set<TEntity>().AddAsync(entidad);
            return entidad;
        }

        public async Task AddRangeAsync(IEnumerable<TEntity> entidades)
        {
            await _context.Set<TEntity>().AddRangeAsync(entidades);
        }

        public async Task<bool> UpdateRangeAsync(IEnumerable<TEntity> entidades)
        {
            var lista = entidades.ToList();

            // Una entidad detached llega con los valores del cliente, incluido
            // IdLicencia. Si se marca Modified sin verificar, el write guard
            // compararía contra esos valores y permitiría pisar otra licencia.
            // Se exige que cada fila exista en el scope activo antes de tocarla.
            // Una entidad detached llega con los valores del cliente, incluido
            // IdLicencia. Si se marca Modified sin verificar, el write guard
            // compararía contra esos valores y permitiría pisar otra licencia.
            // Se exige que cada fila exista en el scope activo y se conserva la
            // licencia real de la base (el payload no puede cambiarla).
            foreach (var entidad in lista)
            {
                if (_context.Entry(entidad).State == EntityState.Detached
                    && !await NormalizarEntidadDetachedAsync(entidad))
                {
                    return false;
                }
            }

            _context.UpdateRange(lista);
            return true;
        }

        public async Task<bool> DeleteRangeAsync(IEnumerable<TEntity> entidades)
        {
            var lista = entidades.ToList();

            foreach (var entidad in lista)
            {
                if (_context.Entry(entidad).State == EntityState.Detached
                    && !await NormalizarEntidadDetachedAsync(entidad))
                {
                    return false;
                }
            }

            _context.RemoveRange(lista);
            return true;
        }

        public async Task<bool> UpdateAsync(TEntity entidad)
        {
            if (_context.Entry(entidad).State == EntityState.Detached
                && !await NormalizarEntidadDetachedAsync(entidad))
            {
                return false;
            }

            _context.Update(entidad);
            return true;
        }

        public async Task<bool> DeleteAsync(TEntity entidad)
        {
            if (_context.Entry(entidad).State == EntityState.Detached
                && !await NormalizarEntidadDetachedAsync(entidad))
            {
                return false;
            }

            var entry = _context.Entry(entidad);
            if (entry.State == EntityState.Detached)
            {
                // Check if a different instance with the same key is already tracked
                // This avoids InvalidOperationException when InMemory has a tracked instance
                // with the same key value
                var existingEntry = _context.ChangeTracker.Entries<TEntity>()
                    .FirstOrDefault(e => e.State != EntityState.Detached
                        && e.Entity != entidad
                        && Equals(
                            e.Property("Id").CurrentValue,
                            entry.Property("Id").CurrentValue));

                if (existingEntry != null)
                {
                    _context.Remove(existingEntry.Entity);
                }
                else
                {
                    _context.Attach(entidad);
                    _context.Remove(entidad);
                }
            }
            else
            {
                _context.Remove(entidad);
            }
            return await Task.FromResult(true);
        }
        public async Task<TEntity?> GetByIdAsync(object id)
        {
            // FindAsync ignora los query filters; se consulta siempre con el
            // predicado por Id para respetar el aislamiento de licencia.
            return await Query().FirstOrDefaultAsync(ConstruirPredicadoPorId(id));
        }

        public async Task<bool> DeleteByIdAsync(object id)
        {
            var entidad = await GetByIdAsync(id);
            if (entidad == null)
                return false;

            _context.Remove(entidad);
            return true;
        }

        public IQueryable<TEntity> Query()
        {
            return _context.Set<TEntity>().AsQueryable();
        }

        /// <summary>
        /// Verifica que la fila exista dentro del scope de tenant activo y, si
        /// corresponde, restaura la licencia real de la base en la entidad
        /// detached para que el write guard no valide un valor del cliente.
        /// </summary>
        private async Task<bool> NormalizarEntidadDetachedAsync(TEntity entidad)
        {
            var id = _context.Entry(entidad).Property("Id").CurrentValue;

            if (id == null)
                return false;

            var existente = await Query().AsNoTracking()
                .FirstOrDefaultAsync(ConstruirPredicadoPorId(id));

            if (existente == null)
                return false;

            var entry = _context.Entry(entidad);
            var tenantProperty = entry.Metadata.FindProperty(nameof(ITenantEntity.IdLicencia));

            if (tenantProperty != null)
            {
                var licenciaReal = _context.Entry(existente).Property(tenantProperty.Name).CurrentValue;
                entry.Property(tenantProperty.Name).CurrentValue = licenciaReal;
            }

            return true;
        }

        private static Expression<Func<TEntity, bool>> ConstruirPredicadoPorId(object id)
        {
            var parametro = Expression.Parameter(typeof(TEntity), "e");
            var propiedadId = Expression.Property(parametro, "Id");
            var valor = Expression.Convert(Expression.Constant(id), propiedadId.Type);

            return Expression.Lambda<Func<TEntity, bool>>(
                Expression.Equal(propiedadId, valor),
                parametro);
        }
    }
}
