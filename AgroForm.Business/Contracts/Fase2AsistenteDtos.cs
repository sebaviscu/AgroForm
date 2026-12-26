namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Intenciones soportadas por el asistente acotado. Cualquier consulta que
    /// no caiga en esta whitelist se responde de forma controlada y sin
    /// ejecutar acciones ni SQL libre.
    /// </summary>
    public enum IntencionAsistente
    {
        Desconocida = 0,
        GastoPorLote = 1,
        ResumenCampania = 2,
        QueFaltaCargar = 3,
        StockBajo = 4,
        VentasMargen = 5,
        Ambigua = 6
    }

    public class ConsultaAsistenteRequest
    {
        public string? Pregunta { get; set; }
    }

    public class EnlaceAsistenteDto
    {
        public string Titulo { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
    }

    public class RespuestaAsistenteDto
    {
        public string Intencion { get; set; } = IntencionAsistente.Desconocida.ToString();
        public string Respuesta { get; set; } = string.Empty;
        public List<EnlaceAsistenteDto> Enlaces { get; set; } = new();
        public List<string> Sugerencias { get; set; } = new();
        public int? CupoUsado { get; set; }
        public int? CupoLimite { get; set; }
    }

    public class AsistenteIAIndexDto
    {
        public bool Habilitado { get; set; }
        public int TimeoutSeconds { get; set; }
        public List<string> PreguntasEjemplo { get; set; } = new();
    }

    public class ClasificacionAsistenteDto
    {
        public string Intencion { get; set; } = string.Empty;
        public string? LoteReferencia { get; set; }
    }

    public class DocumentoExtraidoDto
    {
        public int Id { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string TipoContenido { get; set; } = string.Empty;
        public long TamanoBytes { get; set; }
        public string TipoDocumento { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public string? TextoExtraido { get; set; }
        public string? BorradorJson { get; set; }
        public DocumentoBorradorDto? Borrador { get; set; }
        public int? IdEntidadResultado { get; set; }
        public string? Error { get; set; }
        public DateTime? FechaCreacion { get; set; }
    }

    /// <summary>
    /// Borrador editable generado por la extracción. Es el único formato que
    /// se acepta al confirmar un documento; los campos fuera de esta whitelist
    /// se descartan.
    /// </summary>
    public record DocumentoBorradorDto
    {
        public string TipoDocumento { get; set; } = string.Empty;
        public DateOnly? Fecha { get; set; }

        // Análisis de suelo
        public int? IdLote { get; set; }
        public string? LoteNombre { get; set; }
        public decimal? PH { get; set; }
        public decimal? MateriaOrganica { get; set; }
        public decimal? Nitrogeno { get; set; }
        public decimal? Fosforo { get; set; }
        public decimal? Potasio { get; set; }
        public decimal? ConductividadElectrica { get; set; }
        public decimal? CIC { get; set; }
        public string? Textura { get; set; }
        public string? Laboratorio { get; set; }
        public decimal? ProfundidadCm { get; set; }
        public string? Observacion { get; set; }

        // Remito / compra
        public string? Proveedor { get; set; }
        public string? NumeroRemito { get; set; }
        public string? NumeroComprobante { get; set; }
        public string? ProductoTexto { get; set; }
        public int? IdProducto { get; set; }
        public decimal? Cantidad { get; set; }
        public decimal? PrecioUnitario { get; set; }
        public decimal? Total { get; set; }
        public string? Moneda { get; set; }
        public int? IdDeposito { get; set; }

        // Metadatos de extracción
        public decimal? Confianza { get; set; }
        public List<string> Advertencias { get; set; } = new();
    }

    public class DocumentoConfirmacionDto
    {
        public int IdDocumento { get; set; }
        public string TipoDocumento { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public int? IdEntidadResultado { get; set; }
        public int? IdGasto { get; set; }
    }

    public class DocumentoIAIndexDto
    {
        public bool Habilitado { get; set; }
        public int MaxBytes { get; set; }
        public string TamanoMaximoTexto { get; set; } = string.Empty;
        public string AcceptArchivo { get; set; } = string.Empty;
        public bool PuedeConfirmar { get; set; }
    }

    public class ResultadoExtraccionDocumentoDto
    {
        public string TipoDocumento { get; set; } = string.Empty;
        public string TextoExtraido { get; set; } = string.Empty;
        public DocumentoBorradorDto Borrador { get; set; } = new();
    }

    public static class Fase2DocumentoTipos
    {
        public const string AnalisisSuelo = "AnalisisSuelo";
        public const string Remito = "Remito";

        public static string NormalizarTexto(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return string.Empty;

            var descompuesto = valor.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            var builder = new System.Text.StringBuilder(descompuesto.Length);
            foreach (var c in descompuesto)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                    != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(c);
                }
            }
            return System.Text.RegularExpressions.Regex.Replace(builder.ToString(), @"\s+", " ").Trim();
        }

        public static bool TryNormalizarTipoDocumento(string? valor, bool permitirVacio, out string? tipo)
        {
            tipo = null;
            var normalizado = NormalizarTexto(valor);
            if (string.IsNullOrEmpty(normalizado) || normalizado == "auto")
            {
                if (permitirVacio)
                    return true;
                return false;
            }

            if (normalizado is "analisissuelo" or "analisisdesuelo" or "analisis" or "suelo")
            {
                tipo = AnalisisSuelo;
                return true;
            }

            if (normalizado is "remito" or "remitos" or "factura")
            {
                tipo = Remito;
                return true;
            }

            return false;
        }

        public static bool TieneDatosMinimos(DocumentoBorradorDto? borrador)
        {
            if (borrador == null)
                return false;

            if (string.Equals(borrador.TipoDocumento, AnalisisSuelo, StringComparison.OrdinalIgnoreCase))
            {
                return borrador.PH.HasValue
                    || borrador.MateriaOrganica.HasValue
                    || borrador.Nitrogeno.HasValue
                    || borrador.Fosforo.HasValue
                    || borrador.Potasio.HasValue
                    || borrador.ConductividadElectrica.HasValue
                    || borrador.CIC.HasValue
                    || !string.IsNullOrWhiteSpace(borrador.Textura);
            }

            if (string.Equals(borrador.TipoDocumento, Remito, StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(borrador.Proveedor)
                    || !string.IsNullOrWhiteSpace(borrador.NumeroRemito)
                    || !string.IsNullOrWhiteSpace(borrador.ProductoTexto)
                    || borrador.Cantidad.HasValue
                    || borrador.PrecioUnitario.HasValue
                    || borrador.Total.HasValue;
            }

            return false;
        }
    }
}
