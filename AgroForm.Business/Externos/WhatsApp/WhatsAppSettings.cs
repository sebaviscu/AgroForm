using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace AgroForm.Business.Externos.WhatsApp
{
    /// <summary>
    /// Configuración tipada de la integración con WhatsApp Business Cloud API.
    /// Se lee de <c>WhatsApp:*</c> y nunca se expone al navegador.
    /// </summary>
    public sealed class WhatsAppSettings
    {
        public const string BaseUrlPorDefecto = "https://graph.facebook.com/v20.0/";

        public string BaseUrl { get; init; } = BaseUrlPorDefecto;
        public string PhoneNumberId { get; init; } = string.Empty;
        public string AccessToken { get; init; } = string.Empty;
        public string AppSecret { get; init; } = string.Empty;
        public string VerifyToken { get; init; } = string.Empty;
        public bool Habilitado { get; init; }
        public int TimeoutSeconds { get; init; } = 15;
        public long MaxAudioBytes { get; init; } = 5 * 1024 * 1024;
        public long MaxImagenBytes { get; init; } = 5 * 1024 * 1024;
        public int MaxMensajesPorMinuto { get; init; } = 60;
        public int CodigoExpiracionMinutos { get; init; } = 10;
        public int ExpiracionCapturaHoras { get; init; } = 24;

        public bool Configurado =>
            Habilitado
            && !string.IsNullOrWhiteSpace(PhoneNumberId)
            && !string.IsNullOrWhiteSpace(AccessToken);

        public static WhatsAppSettings From(IConfiguration? configuration)
        {
            if (configuration == null)
                return new WhatsAppSettings();

            return new WhatsAppSettings
            {
                BaseUrl = LeerTexto(configuration["WhatsApp:BaseUrl"], BaseUrlPorDefecto),
                PhoneNumberId = configuration["WhatsApp:PhoneNumberId"]?.Trim() ?? string.Empty,
                AccessToken = configuration["WhatsApp:AccessToken"]?.Trim() ?? string.Empty,
                AppSecret = configuration["WhatsApp:AppSecret"]?.Trim() ?? string.Empty,
                VerifyToken = configuration["WhatsApp:VerifyToken"]?.Trim() ?? string.Empty,
                Habilitado = LeerBool(configuration["WhatsApp:Habilitado"]),
                TimeoutSeconds = LeerEnteroPositivo(configuration["WhatsApp:TimeoutSeconds"], 15),
                MaxAudioBytes = LeerLongPositivo(configuration["WhatsApp:MaxAudioBytes"], 5 * 1024 * 1024),
                MaxImagenBytes = LeerLongPositivo(configuration["WhatsApp:MaxImagenBytes"], 5 * 1024 * 1024),
                MaxMensajesPorMinuto = LeerEnteroPositivo(configuration["WhatsApp:MaxMensajesPorMinuto"], 60),
                CodigoExpiracionMinutos = LeerEnteroPositivo(configuration["WhatsApp:CodigoExpiracionMinutos"], 10),
                ExpiracionCapturaHoras = LeerEnteroPositivo(configuration["WhatsApp:ExpiracionCapturaHoras"], 24)
            };
        }

        public static string CombinarUrl(string baseUrl, string path)
        {
            var limpia = string.IsNullOrWhiteSpace(baseUrl) ? BaseUrlPorDefecto : baseUrl.Trim();
            return limpia.TrimEnd('/') + "/" + path.TrimStart('/');
        }

        private static string LeerTexto(string? valor, string porDefecto)
            => string.IsNullOrWhiteSpace(valor) ? porDefecto : valor.Trim();

        private static bool LeerBool(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return false;
            var texto = valor.Trim();
            return bool.TryParse(texto, out var resultado)
                ? resultado
                : texto == "1";
        }

        private static int LeerEnteroPositivo(string? valor, int porDefecto)
            => int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero) && numero > 0
                ? numero
                : porDefecto;

        private static long LeerLongPositivo(string? valor, long porDefecto)
            => long.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero) && numero > 0
                ? numero
                : porDefecto;
    }
}
