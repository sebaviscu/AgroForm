namespace AgroForm.Web.Models
{
    public class CrearApiKeyLicenciaRequest
    {
        public int IdLicencia { get; set; }
        public string? Nombre { get; set; }
        public DateTime? FechaExpiracion { get; set; }
    }

    public class RevocarApiKeyLicenciaRequest
    {
        public int Id { get; set; }
        public string? Motivo { get; set; }
    }

    public class RotarApiKeyLicenciaRequest
    {
        public int Id { get; set; }
    }
}
