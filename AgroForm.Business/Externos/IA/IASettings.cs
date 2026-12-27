using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace AgroForm.Business.Externos.IA
{
    /// <summary>
    /// Configuración tipada del proveedor de IA (transcripción y extracción)
    /// compatible con APIs tipo OpenAI. Si no está habilitada o faltan
    /// credenciales, la extracción cae a reglas determinísticas.
    /// </summary>
    public sealed class IASettings
    {
        public string Proveedor { get; init; } = "Reglas";
        public string BaseUrl { get; init; } = string.Empty;
        public string ApiKey { get; init; } = string.Empty;
        public string Modelo { get; init; } = string.Empty;
        public string TranscripcionModelo { get; init; } = string.Empty;
        public int TimeoutSeconds { get; init; } = 30;
        public int MaxTokens { get; init; } = 500;
        public bool Habilitado { get; init; }
        public IAPreciosSettings Precios { get; init; } = new();

        public decimal PresupuestoMensualUsdGlobal => Precios.PresupuestoMensualUsdGlobal;
        public decimal PresupuestoMensualUsdPorLicencia => Precios.PresupuestoMensualUsdPorLicencia;

        public bool Configurado =>
            Habilitado
            && !string.IsNullOrWhiteSpace(BaseUrl)
            && !string.IsNullOrWhiteSpace(ApiKey);

        public bool ExtraccionConfigurada => Configurado && !string.IsNullOrWhiteSpace(Modelo);

        public bool TranscripcionConfigurada => Configurado && !string.IsNullOrWhiteSpace(TranscripcionModelo);

        public static IASettings From(IConfiguration? configuration)
        {
            if (configuration == null)
                return new IASettings();

            return new IASettings
            {
                Proveedor = configuration["IA:Proveedor"]?.Trim() ?? "Reglas",
                BaseUrl = configuration["IA:BaseUrl"]?.Trim() ?? string.Empty,
                ApiKey = configuration["IA:ApiKey"]?.Trim() ?? string.Empty,
                Modelo = configuration["IA:Modelo"]?.Trim() ?? string.Empty,
                TranscripcionModelo = configuration["IA:TranscripcionModelo"]?.Trim() ?? string.Empty,
                TimeoutSeconds = LeerEnteroPositivo(configuration["IA:TimeoutSeconds"], 30),
                MaxTokens = LeerEnteroPositivo(configuration["IA:MaxTokens"], 500),
                Habilitado = LeerBool(configuration["IA:Habilitado"]),
                Precios = IAPreciosSettings.From(configuration)
            };
        }

        public static string CombinarUrl(string baseUrl, string path)
            => baseUrl.Trim().TrimEnd('/') + "/" + path.TrimStart('/');

        private static bool LeerBool(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return false;
            var texto = valor.Trim();
            return bool.TryParse(texto, out var resultado) ? resultado : texto == "1";
        }

        private static int LeerEnteroPositivo(string? valor, int porDefecto)
            => int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero) && numero > 0
                ? numero
                : porDefecto;
    }
}
