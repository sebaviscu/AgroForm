using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Cliente HTTP de Suscripciones de Mercado Pago (preapproval/preapproval_plan).
    /// No se llama "*Service" a propósito: la convención de AddApplicationServices
    /// registra scoped toda clase *Service y pisaría el typed HttpClient.
    /// </summary>
    public interface IMercadoPagoSuscripcionClient
    {
        Task<MercadoPagoPreapprovalDto> CrearPreapprovalAsync(
            MercadoPagoPreapprovalRequest request,
            CancellationToken cancellationToken = default);

        Task<MercadoPagoPreapprovalDto> ObtenerPreapprovalAsync(
            string preapprovalId,
            CancellationToken cancellationToken = default);

        Task<MercadoPagoPreapprovalDto> ActualizarPreapprovalAsync(
            string preapprovalId,
            MercadoPagoPreapprovalUpdateRequest request,
            CancellationToken cancellationToken = default);

        Task<List<MercadoPagoPreapprovalDto>> BuscarPreapprovalsAsync(
            string? externalReference = null,
            string? preapprovalPlanId = null,
            CancellationToken cancellationToken = default);

        Task<MercadoPagoPreapprovalPlanDto> CrearPreapprovalPlanAsync(
            MercadoPagoPreapprovalPlanRequest request,
            CancellationToken cancellationToken = default);

        Task<MercadoPagoPreapprovalPlanDto> ActualizarPreapprovalPlanAsync(
            string planId,
            MercadoPagoPreapprovalPlanRequest request,
            CancellationToken cancellationToken = default);

        Task<MercadoPagoPagoDto> ObtenerPagoAutorizadoAsync(
            string authorizedPaymentId,
            CancellationToken cancellationToken = default);

        Task<MercadoPagoPagoDto> ObtenerPagoAsync(
            string paymentId,
            CancellationToken cancellationToken = default);
    }
}
