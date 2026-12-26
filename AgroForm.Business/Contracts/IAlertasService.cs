using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IAlertasService : IServiceBase<ReglaAlerta>
    {
        Task<OperationResult<List<ReglaAlertaDto>>> ListarReglasAsync(CancellationToken cancellationToken = default);
        Task<OperationResult<ReglaAlertaDto>> ObtenerReglaAsync(int id, CancellationToken cancellationToken = default);
        Task<OperationResult<ReglaAlertaDto>> CrearReglaAsync(ReglaAlertaRequest? request, CancellationToken cancellationToken = default);
        Task<OperationResult<ReglaAlertaDto>> ActualizarReglaAsync(int id, ReglaAlertaRequest? request, CancellationToken cancellationToken = default);
        Task<OperationResult> EliminarReglaAsync(int id, CancellationToken cancellationToken = default);

        Task<OperationResult<List<PreferenciaAlertaDto>>> ListarPreferenciasAsync(CancellationToken cancellationToken = default);
        Task<OperationResult<PreferenciaAlertaDto>> GuardarPreferenciaAsync(PreferenciaAlertaRequest? request, CancellationToken cancellationToken = default);

        Task<OperationResult<List<AlertaEnviadaDto>>> ListarHistorialAsync(int? idRegla = null, int take = 100, CancellationToken cancellationToken = default);
        Task<OperationResult<OpcionesAlertasDto>> ObtenerOpcionesAsync(CancellationToken cancellationToken = default);

        Task<OperationResult<ResultadoEvaluacionAlertasDto>> EvaluarLicenciaAsync(int idLicencia, DateTime? fecha = null, CancellationToken cancellationToken = default);
        Task<OperationResult<ResultadoEvaluacionAlertasDto>> EvaluarAsync(int idLicencia, DateTime? fecha = null, CancellationToken cancellationToken = default);
        Task<OperationResult<ResultadoEvaluacionAlertasDto>> EvaluarMiLicenciaAsync(CancellationToken cancellationToken = default);
        Task<OperationResult<List<int>>> ListarLicenciasActivasAsync(CancellationToken cancellationToken = default);
    }
}
