namespace AgroForm.Business.Contracts
{
    public class MarcaAsesorDto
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

    public class MarcaAsesorLogoDto
    {
        public byte[] Contenido { get; set; } = Array.Empty<byte>();
        public string ContentType { get; set; } = string.Empty;
    }
}
