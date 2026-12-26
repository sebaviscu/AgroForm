using AgroForm.Business.Contracts;
using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface IWhatsAppService
    {
        Task<OperationResult<WhatsAppEstadoDto>> ObtenerEstadoAsync();

        Task<OperationResult<GenerarCodigoResultadoDto>> GenerarCodigoAsync(string? telefono);

        Task<OperationResult<VerificarCodigoResultadoDto>> VerificarCodigoAsync(string? telefono, string? codigo);

        Task<OperationResult> DesvincularAsync(int? id, string? telefono);

        Task<OperationResult<ResultadoWebhookDto>> ProcesarWebhookAsync(
            string payloadJson,
            CancellationToken cancellationToken = default);

        Task<OperationResult<CapturaEntranteDto>> ReintentarExtraccionAsync(int idCaptura);
    }
}
