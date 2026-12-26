namespace AgroForm.Model
{
    /// <summary>
    /// Cliente/productor de la cartera de un asesor o empresa dentro de la
    /// misma licencia (el aislamiento entre licencias lo garantiza RLS).
    /// </summary>
    public class ClienteAsesor : EntityBaseWithLicencia
    {
        public string Nombre { get; set; } = string.Empty;
        public string? CUIT { get; set; }
        public string? Contacto { get; set; }
        public string? Email { get; set; }
        public string? Telefono { get; set; }
        public bool Activo { get; set; } = true;
        public string? Observacion { get; set; }
    }
}
