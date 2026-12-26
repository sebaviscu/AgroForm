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

        public static async Task<bool> PermiteWhatsAppAsync(IUnitOfWork unitOfWork, Licencia? licencia)
            => await PermiteCapacidadAsync(unitOfWork, licencia, plan => plan.PermiteWhatsApp);

        public static async Task<int?> CupoWhatsAppMesAsync(IUnitOfWork unitOfWork, Licencia? licencia)
            => await CupoCapacidadAsync(unitOfWork, licencia, plan => plan.CupoWhatsAppMes);

        public static async Task<int?> CupoIAMesAsync(IUnitOfWork unitOfWork, Licencia? licencia)
            => await CupoCapacidadAsync(unitOfWork, licencia, plan => plan.CupoIAMes);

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

        private static async Task<int?> CupoCapacidadAsync(
            IUnitOfWork unitOfWork,
            Licencia? licencia,
            Func<PlanLicencia, int?> cupoDelPlan)
        {
            // Fail-closed: sin licencia no hay cupo disponible.
            if (licencia == null)
                return 0;

            if (licencia.IdPlan.HasValue)
            {
                var idPlan = licencia.IdPlan.Value;
                var plan = await unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == idPlan);
                return plan != null ? cupoDelPlan(plan) : 0;
            }

            // Fallback legacy: plan gratuito sin cupo; pago sin límite (null).
            return licencia.EsPlanGratuito ? 0 : null;
        }
    }
}
