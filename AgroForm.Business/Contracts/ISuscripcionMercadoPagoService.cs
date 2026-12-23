using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Suscripciones de Mercado Pago por licencia (checkout, estado, webhook,
    /// conciliación y cancelación/pausa). El IdLicencia siempre sale de
    /// IUserContext; nunca del cliente.
    /// </summary>
    public interface ISuscripcionMercadoPagoService
    {
        Task<OperationResult<CheckoutSuscripcionDto>> CrearCheckoutAsync(
            CrearCheckoutSuscripcionRequest request,
            CancellationToken cancellationToken = default);

        Task<OperationResult<EstadoSuscripcionDto>> ObtenerEstadoAsync(
            CancellationToken cancellationToken = default);

        Task<OperationResult<SuscripcionMercadoPagoDto>> CancelarAsync(
            int idSuscripcion,
            CancellationToken cancellationToken = default);

        Task<OperationResult<SuscripcionMercadoPagoDto>> PausarAsync(
            int idSuscripcion,
            CancellationToken cancellationToken = default);

        Task<OperationResult<List<SuscripcionMercadoPagoDto>>> ListarAsync(
            int? idLicencia,
            string? estado,
            string? texto,
            CancellationToken cancellationToken = default);

        Task<OperationResult<List<PagoSuscripcionDto>>> ListarPagosAsync(
            int? idLicencia,
            int? idSuscripcion,
            string? estado,
            string? texto,
            CancellationToken cancellationToken = default);

        Task<OperationResult<ReconciliarSuscripcionDto>> ReconciliarAsync(
            ReconciliarSuscripcionRequest request,
            CancellationToken cancellationToken = default);

        Task<OperationResult<WebhookProcesamientoDto>> ProcesarWebhookAsync(
            ProcesarWebhookRequest request,
            CancellationToken cancellationToken = default);
    }
}
