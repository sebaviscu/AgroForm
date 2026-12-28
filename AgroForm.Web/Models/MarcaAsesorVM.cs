namespace AgroForm.Web.Models
{
    public class MarcaAsesorVM
    {
        public int? IdClienteAsesor { get; set; }
        public string NombreComercial { get; set; } = string.Empty;
        public string? EmailContacto { get; set; }
        public string? TelefonoContacto { get; set; }
        public string? ColorPrimario { get; set; }
        public string? ColorSecundario { get; set; }
        public string? TextoPie { get; set; }
        public bool TieneLogo { get; set; }
        public string? LogoVersion { get; set; }
    }
}
