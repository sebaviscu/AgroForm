namespace AgroForm.Model
{
    /// <summary>
    /// Registro persistente de cada descarga de exportación contable
    /// (CSV/XLSX/PDF). Permite auditar quién descargó qué y con qué filtros.
    /// </summary>
    public class AuditoriaExportacion : EntityBaseWithLicencia
    {
        public int IdCampania { get; set; }
        public int? IdCampo { get; set; }
        public int? IdLote { get; set; }
        public string Formato { get; set; } = string.Empty;
        public string NombreArchivo { get; set; } = string.Empty;
        public string? FiltrosJson { get; set; }
        public int IdUsuario { get; set; }
    }
}
