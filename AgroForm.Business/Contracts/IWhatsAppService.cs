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

        /// <summary>
        /// Valida y encola los mensajes del webhook en la cola persistente para
        /// responder rápido al proveedor. El procesamiento lo hace el job.
        /// </summary>
        Task<OperationResult<ResultadoWebhookDto>> EncolarWebhookAsync(
            string payloadJson,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Procesa los mensajes pendientes/reintentables de la cola persistente.
        /// </summary>
        Task<OperationResult<ResultadoWebhookDto>> ProcesarPendientesAsync(
            int maxMensajes = 20,
            CancellationToken cancellationToken = default);

        Task<OperationResult<CapturaEntranteDto>> ReintentarExtraccionAsync(int idCaptura);
    }
}
