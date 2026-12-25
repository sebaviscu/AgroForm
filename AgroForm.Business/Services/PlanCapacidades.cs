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
        public static async Task<bool> PermiteIAAsync(IUnitOfWork unitOfWork, Licencia? licencia)
            => await PermiteCapacidadAsync(unitOfWork, licencia, plan => plan.PermiteIA);

        public static async Task<bool> PermiteMarcaAsesorAsync(IUnitOfWork unitOfWork, Licencia? licencia)
            => await PermiteCapacidadAsync(unitOfWork, licencia, plan => plan.PermiteMarcaAsesor);

        public static async Task<bool> PermiteSateliteAsync(IUnitOfWork unitOfWork, Licencia? licencia)
            => await PermiteCapacidadAsync(unitOfWork, licencia, plan => plan.PermiteSatelite);

        private static async Task<bool> PermiteCapacidadAsync(
            IUnitOfWork unitOfWork,
            Licencia? licencia,
            Func<PlanLicencia, bool> capacidadDelPlan)
        {
            if (licencia == null)
                return false;

            if (licencia.IdPlan.HasValue)
            {
                var idPlan = licencia.IdPlan.Value;
                var plan = await unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == idPlan);
                return plan != null && capacidadDelPlan(plan);
            }

            return !licencia.EsPlanGratuito;
        }
    }
}
