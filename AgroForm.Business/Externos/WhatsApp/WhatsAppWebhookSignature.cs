using System.Security.Cryptography;
using System.Text;

namespace AgroForm.Business.Externos.WhatsApp
{
    /// <summary>
    /// Validación de la firma X-Hub-Signature-256 de WhatsApp Cloud API:
    /// HMAC SHA-256 del body crudo con el App Secret, comparado en tiempo
    /// constante.
    /// </summary>
    public static class WhatsAppWebhookSignature
    {
        private const string Prefijo = "sha256=";

        public static bool ValidarFirma(string? firmaHeader, byte[]? body, string? appSecret)
        {
            if (body == null
                || string.IsNullOrWhiteSpace(firmaHeader)
                || string.IsNullOrWhiteSpace(appSecret))
                return false;

            var firma = firmaHeader.Trim();
            if (!firma.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase))
                return false;

            var hex = firma[Prefijo.Length..].Trim();
            if (hex.Length != 64)
                return false;

            byte[] esperado;
            try
            {
                esperado = Convert.FromHexString(hex);
            }
            catch (FormatException)
            {
                return false;
            }

            var calculado = HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(appSecret),
                body);

            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }

        public static bool ValidarChallenge(string? modo, string? verifyTokenRecibido, string? verifyTokenConfigurado)
        {
            if (!string.Equals(modo, "subscribe", StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(verifyTokenRecibido)
                || string.IsNullOrWhiteSpace(verifyTokenConfigurado))
                return false;

            var a = Encoding.UTF8.GetBytes(verifyTokenRecibido);
            var b = Encoding.UTF8.GetBytes(verifyTokenConfigurado);
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }
    }
}
