using AgroForm.Model.Configuracion;

namespace AgroForm.Model
{
    /// <summary>
    /// Marca blanca opcional por cliente de la cartera de un asesor/empresa
    /// dentro de la misma licencia. Hay como máximo una fila por cliente y
    /// licencia; si no existe, el cliente usa la marca de la licencia.
    /// </summary>
    public class MarcaClienteAsesor : EntityBaseWithLicencia
    {
        [NonUpdatable]
        public int IdClienteAsesor { get; set; }
        public string NombreComercial { get; set; } = string.Empty;
        public string? EmailContacto { get; set; }
        public string? TelefonoContacto { get; set; }
        public string? ColorPrimario { get; set; }
        public string? ColorSecundario { get; set; }
        public string? TextoPie { get; set; }
        public byte[]? LogoContenido { get; set; }
        public string? LogoContentType { get; set; }
        public string? LogoVersion { get; set; }
        public ClienteAsesor? ClienteAsesor { get; set; }
    }
}
