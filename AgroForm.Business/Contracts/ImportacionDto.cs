namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Fila de una importación de campos/lotes. Se usa tanto en la vista previa
    /// (Estado: Valida/Omitida/Error) como en el resultado de la confirmación
    /// (Estado: Creada/Omitida/Error).
    /// </summary>
    public class ImportacionFilaDto
    {
        public int NumeroFila { get; set; }
        public string? CampoNombre { get; set; }
        public string? LoteNombre { get; set; }
        public decimal? SuperficieHectareas { get; set; }
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
        public string? Ubicacion { get; set; }
        public bool TienePoligono { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string? Mensaje { get; set; }
        public int? CampoId { get; set; }
        public int? LoteId { get; set; }
    }

    public class ImportacionPreviewDto
    {
        public string Formato { get; set; } = string.Empty;
        public int TotalFilas { get; set; }
        public int FilasValidas { get; set; }
        public int FilasOmitidas { get; set; }
        public int FilasConError { get; set; }
        public List<ImportacionFilaDto> Filas { get; set; } = new();
    }

    public class ImportacionResumenDto
    {
        public string Formato { get; set; } = string.Empty;
        public int TotalFilas { get; set; }
        public int CamposCreados { get; set; }
        public int LotesCreados { get; set; }
        public int Omitidos { get; set; }
        public int Errores { get; set; }
        public List<ImportacionFilaDto> Filas { get; set; } = new();
    }
}
