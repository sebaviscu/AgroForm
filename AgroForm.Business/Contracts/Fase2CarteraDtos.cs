namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Cliente/productor de la cartera del asesor. Incluye el resumen de
    /// campos asignados (cantidad, superficie y listado) para el listado.
    /// No expone IdLicencia ni datos de auditoría.
    /// </summary>
    public class ClienteAsesorDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? CUIT { get; set; }
        public string? Contacto { get; set; }
        public string? Email { get; set; }
        public string? Telefono { get; set; }
        public bool Activo { get; set; } = true;
        public string? Observacion { get; set; }
        public int CantidadCampos { get; set; }
        public decimal? SuperficieTotalHectareas { get; set; }
        public List<CampoAsignadoDto> Campos { get; set; } = new();
    }

    public class CampoAsignadoDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal? SuperficieHectareas { get; set; }
    }

    public class AsignacionCampoDto
    {
        public int IdCliente { get; set; }
        public int IdCampo { get; set; }
    }
}
