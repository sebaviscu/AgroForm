namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Archivo CSV generado para el contador/ARCA. Incluye BOM UTF-8 y usa
    /// separador ';' con cultura es-AR (coma decimal).
    /// </summary>
    public class ExportContableArchivoDto
    {
        public byte[] Contenido { get; set; } = Array.Empty<byte>();
        public string NombreArchivo { get; set; } = string.Empty;
        public string ContentType { get; set; } = "text/csv; charset=utf-8";
    }

    public class ExportContableOpcionDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    public class ExportContableCampoDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    public class ExportContableLoteDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public int IdCampo { get; set; }
        public int IdCampania { get; set; }
    }

    public class ExportContableIndexDto
    {
        public List<ExportContableOpcionDto> Campanias { get; set; } = new();
        public List<ExportContableCampoDto> Campos { get; set; } = new();
        public List<ExportContableLoteDto> Lotes { get; set; } = new();
    }
}
