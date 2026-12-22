namespace AgroForm.Web.Models
{
    public class MarcaAsesorVM
    {
        public string NombreComercial { get; set; } = string.Empty;
        public string? EmailContacto { get; set; }
        public string? TelefonoContacto { get; set; }
        public bool TieneLogo { get; set; }
        public string? LogoVersion { get; set; }
    }
}
