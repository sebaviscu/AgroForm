using System.Text;
using System.Text.RegularExpressions;
using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Datos de marca seguros para personalizar los emails transaccionales (B6).
    /// Solo contiene valores saneados (sin controles, colores hex validados,
    /// logo data URI de imagen raster) y nunca remitente, cabeceras ni HTML/CSS
    /// libre. Se resuelve en el servidor y se vuelve a escapar en la plantilla
    /// fija de <c>EmailService</c>.
    /// </summary>
    public class MarcaEmailDto
    {
        public string NombreComercial { get; set; } = string.Empty;
        public string? EmailContacto { get; set; }
        public string? TelefonoContacto { get; set; }
        public string? ColorPrimario { get; set; }
        public string? ColorSecundario { get; set; }
        public string? TextoPie { get; set; }
        public string? LogoDataUri { get; set; }
    }

    /// <summary>
    /// Construcción y saneamiento de <see cref="MarcaEmailDto"/> a partir de la
    /// marca del asesor (B5/B1). Si no hay nombre utilizable devuelve null para
    /// que el email use la plantilla y el remitente de RindeCampo.
    /// </summary>
    public static class EmailMarcaHelper
    {
        public const int MaxNombre = 150;
        public const int MaxEmailContacto = 256;
        public const int MaxTelefonoContacto = 50;
        public const int MaxLogoDataUri = 1_000_000;

        private static readonly Regex LogoDataUriRegex = new(
            @"^data:image/(png|jpeg|webp);base64,[A-Za-z0-9+/]+={0,2}$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static MarcaEmailDto? CrearDesdeMarca(MarcaAsesor? marca)
            => marca == null ? null : CrearDesdePublica(MarcaAsesorResolucion.MapearMarcaPublica(marca));

        public static MarcaEmailDto? CrearDesdePublica(MarcaAsesorPublicaDto? marca)
        {
            if (marca == null)
                return null;

            var nombre = SanitizarTexto(marca.NombreComercial, MaxNombre);
            if (string.IsNullOrWhiteSpace(nombre))
                return null;

            return new MarcaEmailDto
            {
                NombreComercial = nombre,
                EmailContacto = SanitizarContacto(marca.EmailContacto, MaxEmailContacto),
                TelefonoContacto = SanitizarContacto(marca.TelefonoContacto, MaxTelefonoContacto),
                ColorPrimario = MarcaAsesorBranding.NormalizarColorHexVisual(marca.ColorPrimario),
                ColorSecundario = MarcaAsesorBranding.NormalizarColorHexVisual(marca.ColorSecundario),
                TextoPie = MarcaAsesorBranding.NormalizarTextoPie(marca.TextoPie),
                LogoDataUri = SanitizarLogoDataUri(marca.LogoDataUri)
            };
        }

        /// <summary>
        /// Defensa en profundidad para el servicio de email: vuelve a sanear el
        /// DTO recibido y lo descarta si no tiene un nombre utilizable.
        /// </summary>
        public static MarcaEmailDto? Normalizar(MarcaEmailDto? marca)
        {
            if (marca == null)
                return null;

            var nombre = SanitizarTexto(marca.NombreComercial, MaxNombre);
            if (string.IsNullOrWhiteSpace(nombre))
                return null;

            return new MarcaEmailDto
            {
                NombreComercial = nombre,
                EmailContacto = SanitizarContacto(marca.EmailContacto, MaxEmailContacto),
                TelefonoContacto = SanitizarContacto(marca.TelefonoContacto, MaxTelefonoContacto),
                ColorPrimario = MarcaAsesorBranding.NormalizarColorHexVisual(marca.ColorPrimario),
                ColorSecundario = MarcaAsesorBranding.NormalizarColorHexVisual(marca.ColorSecundario),
                TextoPie = MarcaAsesorBranding.NormalizarTextoPie(marca.TextoPie),
                LogoDataUri = SanitizarLogoDataUri(marca.LogoDataUri)
            };
        }

        /// <summary>
        /// Nombre visible seguro para cabeceras (From display name): elimina CR/LF,
        /// controles y comillas, colapsa espacios y acota el largo.
        /// </summary>
        public static string SanitizarDisplayName(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return string.Empty;

            var builder = new StringBuilder(valor.Length);
            var ultimoEspacio = false;
            foreach (var caracter in valor)
            {
                if (caracter == '"')
                    continue;

                var esEspacio = char.IsControl(caracter) || char.IsWhiteSpace(caracter);
                if (esEspacio)
                {
                    if (!ultimoEspacio && builder.Length > 0)
                    {
                        builder.Append(' ');
                        ultimoEspacio = true;
                    }
                    continue;
                }

                if (builder.Length >= MaxNombre)
                    break;

                builder.Append(caracter);
                ultimoEspacio = false;
            }

            return builder.ToString().Trim();
        }

        /// <summary>
        /// Limpia controles (incluidos CR/LF), colapsa espacios, recorta y acota
        /// el largo. El resultado se escapa en HTML al renderizar la plantilla.
        /// </summary>
        public static string SanitizarTexto(string? valor, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return string.Empty;

            var tope = maxLength > 0 ? maxLength : int.MaxValue;
            var builder = new StringBuilder(valor.Length);
            var ultimoEspacio = false;
            foreach (var caracter in valor)
            {
                if (char.IsControl(caracter) || char.IsWhiteSpace(caracter))
                {
                    if (!ultimoEspacio && builder.Length > 0)
                    {
                        builder.Append(' ');
                        ultimoEspacio = true;
                    }
                    continue;
                }

                if (builder.Length >= tope)
                    break;

                builder.Append(caracter);
                ultimoEspacio = false;
            }

            return builder.ToString().Trim();
        }

        public static string? SanitizarLogoDataUri(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return null;

            var texto = valor.Trim();
            if (texto.Length > MaxLogoDataUri)
                return null;

            return LogoDataUriRegex.IsMatch(texto) ? texto : null;
        }

        private static string? SanitizarContacto(string? valor, int maxLength)
        {
            var limpio = SanitizarTexto(valor, maxLength);
            return string.IsNullOrWhiteSpace(limpio) ? null : limpio;
        }
    }
}
