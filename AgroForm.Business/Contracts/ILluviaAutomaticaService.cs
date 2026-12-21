using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface ILluviaAutomaticaService
    {
        Task<OperationResult<ResumenLluviaAutomaticaDto>> ProcesarDiaAsync(
            DateTime fecha,
            int? idLicencia = null,
            bool notificar = true,
            CancellationToken cancellationToken = default);

        Task<OperationResult<ResumenLluviaAutomaticaDto>> ProcesarRangoAsync(
            DateTime desde,
            DateTime hasta,
            int? idLicencia = null,
            bool notificar = false,
            CancellationToken cancellationToken = default);
    }
}
