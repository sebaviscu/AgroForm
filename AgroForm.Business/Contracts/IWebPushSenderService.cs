using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IWebPushSenderService
    {
        Task<WebPushResultDto> EnviarAsync(
            SuscripcionPush suscripcion,
            string titulo,
            string mensaje,
            string? url = null,
            CancellationToken cancellationToken = default);
    }
}
