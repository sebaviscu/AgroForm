namespace AgroForm.Model
{
    /// <summary>
    /// Depósito físico o lógico de una licencia. El stock de productos se
    /// controla por producto + depósito; puede existir un depósito por defecto.
    /// </summary>
    public class Deposito : EntityBaseWithLicencia
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Direccion { get; set; }
        public string? Observacion { get; set; }
        public bool Activo { get; set; } = true;
        public bool EsPredeterminado { get; set; }
    }
}
