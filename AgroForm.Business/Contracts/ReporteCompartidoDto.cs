using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public class CrearReporteCompartidoDto
    {
        public int Id { get; set; }
        public string Url { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public DateTime FechaExpiracion { get; set; }
        public int DiasVigencia { get; set; }
    }

    public class ReporteCompartidoItemDto
    {
        public int Id { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public bool Revocado { get; set; }
        public string Estado { get; set; } = string.Empty;
    }

    public class MarcaAsesorPublicaDto
    {
        public string? NombreComercial { get; set; }
        public string? EmailContacto { get; set; }
        public string? TelefonoContacto { get; set; }
        public string? LogoDataUri { get; set; }
        public string? ColorPrimario { get; set; }
        public string? ColorSecundario { get; set; }
        public string? TextoPie { get; set; }
    }

    /// <summary>
    /// Validación y normalización de la marca blanca del asesor antes de
    /// exponerla en vistas públicas o PDF. Los colores solo se aceptan en
    /// formato hexadecimal (#RGB o #RRGGBB) y con contraste suficiente sobre
    /// blanco; cualquier valor inválido se descarta para usar el fallback de
    /// RindeCampo.
    /// </summary>
    public static class MarcaAsesorBranding
    {
        public const int MaxTextoPie = 500;
        public const string ColorPrimarioRindeCampo = "#198754";
        public const string ColorSecundarioRindeCampo = "#20C997";
        private const double ContrasteMinimoSobreBlanco = 2.0;

        public static string? NormalizarColorHex(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return null;

            var texto = valor.Trim();
            if (texto.Length == 4 && texto[0] == '#' && EsHex(texto.AsSpan(1)))
            {
                var r = texto[1];
                var g = texto[2];
                var b = texto[3];
                return $"#{r}{r}{g}{g}{b}{b}".ToUpperInvariant();
            }

            if (texto.Length == 7 && texto[0] == '#' && EsHex(texto.AsSpan(1)))
                return texto.ToUpperInvariant();

            return null;
        }

        /// <summary>
        /// Normaliza un color para uso visual (texto/fondo en HTML y PDF).
        /// Descarta valores inválidos o demasiado claros para mantener legible
        /// el contenido sobre fondo blanco.
        /// </summary>
        public static string? NormalizarColorHexVisual(string? valor)
        {
            var hex = NormalizarColorHex(valor);
            if (hex == null)
                return null;

            return ContrasteConBlanco(hex) >= ContrasteMinimoSobreBlanco ? hex : null;
        }

        public static string? NormalizarTextoPie(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return null;

            var limpio = new string(valor.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            if (limpio.Length == 0)
                return null;

            return limpio.Length > MaxTextoPie ? limpio[..MaxTextoPie].TrimEnd() : limpio;
        }

        public static string ObtenerColorTextoContraste(string colorHex)
        {
            var hex = NormalizarColorHex(colorHex);
            if (hex == null)
                return "#FFFFFF";

            return ContrasteConBlanco(hex) >= 3.5 ? "#FFFFFF" : "#1F2933";
        }

        public static double ContrasteConBlanco(string colorHex)
        {
            var rgb = ParsearRgb(colorHex);
            if (rgb == null)
                return 0;

            var luminancia = 0.2126 * ALineal(rgb.Value.R / 255.0)
                + 0.7152 * ALineal(rgb.Value.G / 255.0)
                + 0.0722 * ALineal(rgb.Value.B / 255.0);
            return 1.05 / (luminancia + 0.05);
        }

        private static (int R, int G, int B)? ParsearRgb(string? colorHex)
        {
            var hex = NormalizarColorHex(colorHex);
            if (hex == null)
                return null;

            return (Convert.ToInt32(hex.Substring(1, 2), 16),
                Convert.ToInt32(hex.Substring(3, 2), 16),
                Convert.ToInt32(hex.Substring(5, 2), 16));
        }

        private static double ALineal(double componente)
            => componente <= 0.03928
                ? componente / 12.92
                : Math.Pow((componente + 0.055) / 1.055, 2.4);

        private static bool EsHex(ReadOnlySpan<char> valor)
        {
            if (valor.Length == 0)
                return false;

            foreach (var caracter in valor)
            {
                var esHex = (caracter >= '0' && caracter <= '9')
                    || (caracter >= 'a' && caracter <= 'f')
                    || (caracter >= 'A' && caracter <= 'F');
                if (!esHex)
                    return false;
            }

            return true;
        }
    }

    public class ReporteCompartidoPublicoDto
    {
        public string Token { get; set; } = string.Empty;
        public string NombreCampania { get; set; } = string.Empty;
        public DateTime FechaInicio { get; set; }
        public DateTime FechaFin { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public MarcaAsesorPublicaDto Marca { get; set; } = new();

        public decimal SuperficieTotalHa { get; set; }
        public decimal ToneladasProducidas { get; set; }
        public decimal RendimientoPromedioHa { get; set; }
        public decimal CostoTotalArs { get; set; }
        public decimal CostoTotalUsd { get; set; }
        public decimal CostoPorHaArs { get; set; }
        public decimal CostoPorHaUsd { get; set; }
        public decimal CostoPorToneladaArs { get; set; }
        public decimal CostoPorToneladaUsd { get; set; }
        public decimal? MargenBrutoARS { get; set; }
        public decimal? MargenBrutoUSD { get; set; }
        public decimal? RentabilidadProyectada { get; set; }
        public bool VentasDisponibles { get; set; }
        public decimal ToneladasVendidas { get; set; }
        public int CantidadVentas { get; set; }
        public decimal? IngresoRealARS { get; set; }
        public decimal? IngresoRealUSD { get; set; }
        public decimal? MargenRealARS { get; set; }
        public decimal? MargenRealUSD { get; set; }
        public decimal? RentabilidadReal { get; set; }
        public bool PrecioConfigurado { get; set; }
        public bool MargenDisponible { get; set; }
        public string? MensajeMargen { get; set; }

        public List<ResumenCultivo> Cultivos { get; set; } = new();
        public List<ResumenCampo> Campos { get; set; } = new();
    }
}
