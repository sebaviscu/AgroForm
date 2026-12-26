namespace AgroForm.Model
{
    public enum EstadoDocumentoExtraido
    {
        Pendiente = 1,
        Procesado = 2,
        Confirmado = 3,
        Cancelado = 4,
        Error = 5
    }

    /// <summary>
    /// Documento (PDF/foto) subido para extracción asistida con IA y
    /// confirmación posterior del usuario.
    /// </summary>
    public class DocumentoExtraido : EntityBaseWithLicencia
    {
        public int IdUsuario { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string TipoContenido { get; set; } = string.Empty;
        public long TamanoBytes { get; set; }
        public string TipoDocumento { get; set; } = string.Empty;
        public EstadoDocumentoExtraido Estado { get; set; }
        public string? TextoExtraido { get; set; }
        public string? BorradorJson { get; set; }
        public int? IdEntidadResultado { get; set; }
        public string? Error { get; set; }
    }
}
