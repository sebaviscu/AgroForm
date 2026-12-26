using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface IAsistenteIAService
    {
        bool Habilitado { get; }
        int TimeoutSeconds { get; }
        Task<OperationResult<RespuestaAsistenteDto>> ConsultarAsync(
            ConsultaAsistenteRequest request,
            CancellationToken cancellationToken = default);
    }
}
