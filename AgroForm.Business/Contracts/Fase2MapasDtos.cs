namespace AgroForm.Business.Contracts
{
    public class ImportacionMapaFilaDto
    {
        public int NumeroFila { get; set; }
        public string? Lote { get; set; }
        public int? IdLote { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string? Mensaje { get; set; }
    }

    public class MapaLoteResumenDto
    {
        public int Id { get; set; }
        public int IdImportacionMapa { get; set; }
        public int IdLote { get; set; }
        public string? Lote { get; set; }
        public decimal? RendimientoPorHa { get; set; }
        public decimal? Superficie { get; set; }
        public string? Cultivo { get; set; }
        public DateOnly? Fecha { get; set; }
        public string? Observacion { get; set; }
    }

    public class ImportacionMapaResumenDto
    {
        public int IdImportacionMapa { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string Formato { get; set; } = "CSV";
        public string Estado { get; set; } = string.Empty;
        public string? MensajeError { get; set; }
        public int FilasProcesadas { get; set; }
        public int Importadas { get; set; }
        public int Omitidas { get; set; }
        public int Errores { get; set; }
        public List<ImportacionMapaFilaDto> Filas { get; set; } = new();
        public List<MapaLoteResumenDto> Resumenes { get; set; } = new();
    }

    public class ImportacionMapaDto
    {
        public int Id { get; set; }
        public int IdCampania { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string Formato { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public string? MensajeError { get; set; }
        public int IdUsuario { get; set; }
        public int FilasProcesadas { get; set; }
        public DateTime? Fecha { get; set; }
        public List<MapaLoteResumenDto> Resumenes { get; set; } = new();
    }

    public class ImportacionMapaLoteOpcionDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public int IdCampo { get; set; }
        public int IdCampania { get; set; }
    }

    public class ImportacionMapaCampaniaOpcionDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    public class ImportacionMapaIndexDto
    {
        public int MaxBytes { get; set; }
        public int MaxFilas { get; set; }
        public string TamanoMaximoTexto { get; set; } = string.Empty;
        public List<ImportacionMapaCampaniaOpcionDto> Campanias { get; set; } = new();
        public List<ImportacionMapaLoteOpcionDto> Lotes { get; set; } = new();
        public List<ImportacionMapaDto> Importaciones { get; set; } = new();
    }
}
