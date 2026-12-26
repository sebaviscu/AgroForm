namespace AgroForm.Model
{
    /// <summary>
    /// Marca blanca del asesor para una licencia: nombre visible, datos de
    /// contacto opcionales y logo opcional (PNG/JPG/WebP) guardado en la base.
    /// Hay como máximo una fila por licencia.
    /// </summary>
    public class MarcaAsesor : EntityBaseWithLicencia
    {
        public string NombreComercial { get; set; } = string.Empty;
        public string? EmailContacto { get; set; }
        public string? TelefonoContacto { get; set; }
        public string? ColorPrimario { get; set; }
        public string? ColorSecundario { get; set; }
        public string? TextoPie { get; set; }
        public byte[]? LogoContenido { get; set; }
        public string? LogoContentType { get; set; }
        public string? LogoVersion { get; set; }
    }
}
