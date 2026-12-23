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
        Task<OperationResult> ValidarPdfCierreCampaniaAsync(int idCampania);
        Task<OperationResult<PlanLicenciaDto>> ObtenerInfoPlanAsync();
    }
}
