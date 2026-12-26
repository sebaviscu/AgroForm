using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.WhatsApp;
using Microsoft.Extensions.Configuration;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Envío real de alertas por WhatsApp usando el cliente server-side de
    /// WhatsApp Business Cloud API. La validación de destinatarios (vínculo
    /// verificado y teléfono normalizado) y el consumo del cupo mensual los
    /// realiza AlertasService antes de llamar a este sender.
    /// </summary>
    public class AlertaWhatsAppSenderService : IAlertaWhatsAppSender
    {
        private readonly IWhatsAppCloudClient _client;
        private readonly WhatsAppSettings _settings;

        public AlertaWhatsAppSenderService(
            IWhatsAppCloudClient client,
            IConfiguration configuration)
        {
            _client = client;
            _settings = WhatsAppSettings.From(configuration);
        }

        public Task<OperationResult> EnviarAsync(
            string telefono,
            string mensaje,
            CancellationToken cancellationToken = default)
        {
            var telefonoNormalizado = NormalizarTelefono(telefono);
            if (telefonoNormalizado == null)
                return Task.FromResult(OperationResult.Failure(
                    "El teléfono del destinatario no es válido.", "VALIDATION_ERROR"));

            if (!_settings.Configurado)
                return Task.FromResult(OperationResult.Failure(
                    "WhatsApp no está configurado.", "WHATSAPP_NOT_CONFIGURED"));

            if (string.IsNullOrWhiteSpace(mensaje))
                return Task.FromResult(OperationResult.Failure(
                    "El mensaje de la alerta está vacío.", "VALIDATION_ERROR"));

            return _client.EnviarTextoAsync(telefonoNormalizado, mensaje.Trim(), cancellationToken);
        }

        internal static string? NormalizarTelefono(string? telefono)
        {
            if (string.IsNullOrWhiteSpace(telefono))
                return null;

            var digitos = new string(telefono.Where(char.IsDigit).ToArray());
            if (digitos.Length < 8 || digitos.Length > 15)
                return null;

            return "+" + digitos;
        }
    }
}
