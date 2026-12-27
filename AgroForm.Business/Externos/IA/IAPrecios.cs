using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace AgroForm.Business.Externos.IA
{
    /// <summary>
    /// Precios por modelo/unidad para estimar el costo de las llamadas a
    /// proveedores de IA. Todos los valores se expresan en USD y se parsean
    /// siempre con cultura invariante; valores ausentes, inválidos o negativos
    /// equivalen a 0 (sin costo estimado).
    /// </summary>
    public sealed class IAPreciosModelo
    {
        public decimal EntradaUsdPor1K { get; init; }
        public decimal SalidaUsdPor1K { get; init; }
        public decimal AudioUsdPorMinuto { get; init; }

        public decimal CalcularCosto(long tokensEntrada, long tokensSalida, decimal segundosAudio = 0m)
        {
            var entrada = Math.Max(0, tokensEntrada);
            var salida = Math.Max(0, tokensSalida);
            var segundos = segundosAudio > 0m ? segundosAudio : 0m;

            var costo = (entrada / 1000m * EntradaUsdPor1K)
                + (salida / 1000m * SalidaUsdPor1K)
                + (segundos / 60m * AudioUsdPorMinuto);

            return costo > 0m ? Math.Round(costo, 6, MidpointRounding.AwayFromZero) : 0m;
        }
    }

    /// <summary>
    /// Configuración de precios y presupuestos de IA (sección IA:Precios y
    /// claves IA:PresupuestoMensualUsdGlobal / IA:PresupuestoMensualUsdPorLicencia).
    /// </summary>
    public sealed class IAPreciosSettings
    {
        public decimal EntradaUsdPor1K { get; init; }
        public decimal SalidaUsdPor1K { get; init; }
        public decimal AudioUsdPorMinuto { get; init; }
        public decimal PresupuestoMensualUsdGlobal { get; init; }
        public decimal PresupuestoMensualUsdPorLicencia { get; init; }
        public IReadOnlyDictionary<string, IAPreciosModelo> Modelos { get; init; }
            = new Dictionary<string, IAPreciosModelo>(StringComparer.OrdinalIgnoreCase);

        public IAPreciosModelo PorDefecto => new()
        {
            EntradaUsdPor1K = EntradaUsdPor1K,
            SalidaUsdPor1K = SalidaUsdPor1K,
            AudioUsdPorMinuto = AudioUsdPorMinuto
        };

        public IAPreciosModelo ParaModelo(string? modelo)
        {
            if (string.IsNullOrWhiteSpace(modelo))
                return PorDefecto;

            return Modelos.TryGetValue(modelo.Trim(), out var precios)
                ? precios
                : PorDefecto;
        }

        public static IAPreciosSettings From(IConfiguration? configuration)
        {
            if (configuration == null)
                return new IAPreciosSettings();

            var entrada = LeerDecimalNoNegativo(configuration["IA:Precios:EntradaUsdPor1K"]);
            var salida = LeerDecimalNoNegativo(configuration["IA:Precios:SalidaUsdPor1K"]);
            var audio = LeerDecimalNoNegativo(configuration["IA:Precios:AudioUsdPorMinuto"]);

            var modelos = new Dictionary<string, IAPreciosModelo>(StringComparer.OrdinalIgnoreCase);
            var seccionPrecios = configuration.GetSection("IA:Precios");
            foreach (var hijo in seccionPrecios.GetChildren())
            {
                var clave = (hijo.Key ?? string.Empty).Trim();
                if (clave.Length == 0)
                    continue;

                if (string.Equals(clave, "EntradaUsdPor1K", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(clave, "SalidaUsdPor1K", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(clave, "AudioUsdPorMinuto", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(clave, "Modelos", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                modelos[clave] = CrearModelo(hijo, entrada, salida, audio);
            }

            var seccionModelos = configuration.GetSection("IA:Precios:Modelos");
            foreach (var hijo in seccionModelos.GetChildren())
            {
                var clave = (hijo.Key ?? string.Empty).Trim();
                if (clave.Length == 0)
                    continue;
                modelos[clave] = CrearModelo(hijo, entrada, salida, audio);
            }

            return new IAPreciosSettings
            {
                EntradaUsdPor1K = entrada,
                SalidaUsdPor1K = salida,
                AudioUsdPorMinuto = audio,
                PresupuestoMensualUsdGlobal = LeerDecimalNoNegativo(configuration["IA:PresupuestoMensualUsdGlobal"]),
                PresupuestoMensualUsdPorLicencia = LeerDecimalNoNegativo(configuration["IA:PresupuestoMensualUsdPorLicencia"]),
                Modelos = modelos
            };
        }

        private static IAPreciosModelo CrearModelo(
            IConfigurationSection seccion,
            decimal entradaPorDefecto,
            decimal salidaPorDefecto,
            decimal audioPorDefecto)
        {
            var entrada = seccion["EntradaUsdPor1K"];
            var salida = seccion["SalidaUsdPor1K"];
            var audio = seccion["AudioUsdPorMinuto"];

            return new IAPreciosModelo
            {
                EntradaUsdPor1K = string.IsNullOrWhiteSpace(entrada)
                    ? entradaPorDefecto
                    : LeerDecimalNoNegativo(entrada),
                SalidaUsdPor1K = string.IsNullOrWhiteSpace(salida)
                    ? salidaPorDefecto
                    : LeerDecimalNoNegativo(salida),
                AudioUsdPorMinuto = string.IsNullOrWhiteSpace(audio)
                    ? audioPorDefecto
                    : LeerDecimalNoNegativo(audio)
            };
        }

        private static decimal LeerDecimalNoNegativo(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return 0m;

            return decimal.TryParse(
                valor.Trim(),
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint
                    | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                CultureInfo.InvariantCulture,
                out var numero) && numero >= 0m
                    ? numero
                    : 0m;
        }
    }
}
