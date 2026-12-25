using System;

namespace AgroForm.Business.Contracts
{
    public class AdjuntoOperacionDto
    {
        public int Id { get; set; }
        public string TipoEntidad { get; set; } = string.Empty;
        public int IdEntidad { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public int TamanoBytes { get; set; }
    }

    public class AdjuntoOperacionDescargaDto
    {
        public int Id { get; set; }
        public string TipoEntidad { get; set; } = string.Empty;
        public int IdEntidad { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public int TamanoBytes { get; set; }
        public byte[] Contenido { get; set; } = Array.Empty<byte>();
    }
}
