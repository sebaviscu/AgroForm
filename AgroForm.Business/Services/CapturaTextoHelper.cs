using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Helpers de normalización de texto y números compartidos por la
    /// extracción por reglas y la validación de borradores.
    /// </summary>
    public static class CapturaTextoHelper
    {
        public static string Normalizar(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return string.Empty;

            var descompuesto = valor.Trim().Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(descompuesto.Length);
            foreach (var c in descompuesto)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                    continue;
                builder.Append(char.ToLowerInvariant(c));
            }

            var sinAcentos = builder.ToString().Normalize(NormalizationForm.FormC);
            return Regex.Replace(sinAcentos, @"\s+", " ").Trim();
        }

        public static string? Truncar(string? valor, int maximo)
        {
            if (valor == null)
                return null;
            if (valor.Length <= maximo)
                return valor;
            return valor[..maximo];
        }

        public static decimal? ParsearDecimal(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return null;

            var limpio = texto.Trim().Replace(" ", string.Empty);
            if (limpio.Contains(',') && limpio.Contains('.'))
            {
                // es-AR: punto como separador de miles y coma decimal.
                limpio = limpio.Replace(".", string.Empty).Replace(',', '.');
            }
            else if (limpio.Contains(','))
            {
                limpio = limpio.Replace(',', '.');
            }

            return decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var numero)
                ? numero
                : null;
        }

        public static string QuitarPrefijoLote(string normalizado)
        {
            if (normalizado.StartsWith("lote ", StringComparison.Ordinal))
                return normalizado[5..].Trim();
            return normalizado;
        }
    }
}
