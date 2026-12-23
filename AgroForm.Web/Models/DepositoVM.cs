namespace AgroForm.Web.Models
{
    public class DepositoVM : EntityBaseWithLicenciaVM
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Direccion { get; set; }
        public string? Observacion { get; set; }
        public bool Activo { get; set; } = true;
        public bool EsPredeterminado { get; set; }
    }
}
