using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Abstracción mínima para el canal WhatsApp de alertas. La implementación
    /// real vive en la integración de WhatsApp (Ola 1); si no está registrada,
    /// el canal WhatsApp se registra como Omitido con motivo.
    /// </summary>
    public interface IAlertaWhatsAppSender
    {
        Task<OperationResult> EnviarAsync(string telefono, string mensaje, CancellationToken cancellationToken = default);
    }
}
