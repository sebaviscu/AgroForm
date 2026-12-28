using AgroForm.Model.Configuracion;

namespace AgroForm.Model
{
    /// <summary>
    /// Adjunto binario de una orden de trabajo (croquis, remito, foto u otro).
    /// Es una entidad estricta de licencia; el contenido se valida por magic
    /// bytes y tamaño en el servicio antes de persistir.
    /// </summary>
    public class AdjuntoOrdenTrabajo : EntityBaseWithLicencia
    {
        [NonUpdatable]
        public int IdOrdenTrabajo { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string NombreArchivo { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public int TamanoBytes { get; set; }
        public byte[] Contenido { get; set; } = System.Array.Empty<byte>();
        public OrdenTrabajo? OrdenTrabajo { get; set; }
    }

    public static class TiposAdjuntoOrdenTrabajo
    {
        public const string Croquis = "croquis";
        public const string Remito = "remito";
        public const string Foto = "foto";
        public const string Otro = "otro";

        public static readonly string[] Todos = { Croquis, Remito, Foto, Otro };

        public static bool EsValido(string? tipo)
            => !string.IsNullOrWhiteSpace(tipo)
               && Todos.Contains(tipo.Trim().ToLowerInvariant(), System.StringComparer.Ordinal);
    }
}
