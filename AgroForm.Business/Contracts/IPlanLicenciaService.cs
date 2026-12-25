using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IPlanLicenciaService
    {
        Task<OperationResult> ValidarCreacionCampoAsync(Campo campo);
        Task<OperationResult> ValidarCreacionCamposAsync(IReadOnlyCollection<Campo> campos);
        Task<OperationResult> ValidarActualizacionCampoAsync(Campo campo);
        Task<OperationResult> ValidarActualizacionCamposAsync(IReadOnlyCollection<Campo> campos);
        Task<OperationResult> ValidarCreacionLoteAsync(Lote lote);
        Task<OperationResult> ValidarCreacionLotesAsync(IReadOnlyCollection<Lote> lotes);
        Task<OperationResult> ValidarActualizacionLoteAsync(Lote lote);
        Task<OperationResult> ValidarActualizacionLotesAsync(IReadOnlyCollection<Lote> lotes);
        Task<OperationResult> ValidarCamposDeLotesAsync(IReadOnlyCollection<Lote> lotes);
        Task<OperationResult> ValidarCreacionUsuarioAsync(Usuario usuario);
        Task<OperationResult> ValidarCreacionUsuariosAsync(IReadOnlyCollection<Usuario> usuarios);
        Task<OperationResult> ValidarCreacionCampaniaAsync(Campania campania);
        Task<OperationResult> ValidarCreacionCampaniasAsync(IReadOnlyCollection<Campania> campanias);
        Task<OperationResult> ValidarPdfCierreCampaniaAsync(int idCampania);
        Task<OperationResult<PlanLicenciaDto>> ObtenerInfoPlanAsync();

        // Catálogo de planes y gestión SuperAdmin.
        Task<OperationResult<List<PlanLicencia>>> GetAllPlanesAsync();
        Task<OperationResult<PlanLicencia>> GetPlanByIdAsync(int id);
        Task<OperationResult<PlanLicencia>> CreatePlanAsync(PlanLicencia plan);
        Task<OperationResult<PlanLicencia>> UpdatePlanAsync(PlanLicencia plan);
        Task<OperationResult> DeactivatePlanAsync(int id);
        Task<OperationResult> CambiarPlanLicenciaAsync(int idLicencia, int idPlan);
        Task<OperationResult<PlanLicencia>> ObtenerPlanLicenciaAsync(int idLicencia);
        Task<OperationResult<bool>> PermiteSateliteAsync(int idLicencia);
    }
}
