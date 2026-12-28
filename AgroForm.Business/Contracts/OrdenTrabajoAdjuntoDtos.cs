namespace AgroForm.Business.Contracts
{
    public class OrdenTrabajoAdjuntoDto
    {
        public int Id { get; set; }
        public int IdOrdenTrabajo { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string NombreArchivo { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public int TamanoBytes { get; set; }
        public DateTime? FechaCreacion { get; set; }
        public string? CreadoPor { get; set; }
    }

    public class OrdenTrabajoAdjuntoDescargaDto
    {
        public int Id { get; set; }
        public int IdOrdenTrabajo { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string NombreArchivo { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public int TamanoBytes { get; set; }
        public byte[] Contenido { get; set; } = Array.Empty<byte>();
    }
}
