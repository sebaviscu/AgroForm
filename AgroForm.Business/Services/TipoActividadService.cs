using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    public class TipoActividadService : ServiceBase<TipoActividad>, ITipoActividadService
    {
        private readonly ITenantScopeAccessor _tenantAccessor;

        public TipoActividadService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<TipoActividad>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor)
            : base(unitOfWork, logger, userContext)
        {
            _tenantAccessor = tenantAccessor;
        }

        // TipoActividad es global: las escrituras SuperAdmin usan el login de
        // sistema para que el rol de aplicación sólo tenga SELECT sobre la tabla.
        public override async Task<OperationResult<TipoActividad>> CreateAsync(TipoActividad entity)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("alta de tipo de actividad")
                : null;
            return await base.CreateAsync(entity);
        }

        public override async Task<OperationResult<List<TipoActividad>>> CreateRangeAsync(List<TipoActividad> entityList)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("alta de tipos de actividad")
                : null;
            return await base.CreateRangeAsync(entityList);
        }

        public override async Task<OperationResult<TipoActividad>> UpdateAsync(TipoActividad entity)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("actualización de tipo de actividad")
                : null;
            return await base.UpdateAsync(entity);
        }

        public override async Task<OperationResult<List<TipoActividad>>> UpdateRangeAsync(List<TipoActividad> entityList)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("actualización de tipos de actividad")
                : null;
            return await base.UpdateRangeAsync(entityList);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("baja de tipo de actividad")
                : null;
            return await base.DeleteAsync(id);
        }

        public override async Task<OperationResult> DeleteRangeAsync(List<int> ids)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("baja de tipos de actividad")
                : null;
            return await base.DeleteRangeAsync(ids);
        }
    }
}
