using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Resuelve capacidades comerciales de una licencia desde el catálogo de
    /// planes, con fallback legacy (EsPlanGratuito) cuando la licencia no tiene
    /// IdPlan. Las licencias inexistentes fallan cerrado (sin capacidades).
    /// </summary>
    public static class PlanCapacidades
    {
        public static async Task<bool> PermiteMarcaAsesorAsync(IUnitOfWork unitOfWork, Licencia? licencia)
        {
            if (licencia == null)
                return false;

            if (licencia.IdPlan.HasValue)
            {
                var idPlan = licencia.IdPlan.Value;
                var plan = await unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == idPlan);
                return plan?.PermiteMarcaAsesor == true;
            }

            return !licencia.EsPlanGratuito;
        }
    }
}
