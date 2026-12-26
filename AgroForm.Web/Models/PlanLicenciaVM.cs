namespace AgroForm.Web.Models
{
    public class PlanLicenciaVM
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public decimal PrecioMensual { get; set; }
        public int PeriodicidadMeses { get; set; } = 1;
        public int DiasPrueba { get; set; }
        public int? MaxCampos { get; set; }
        public decimal? MaxHectareas { get; set; }
        public int? MaxLotes { get; set; }
        public int? MaxUsuarios { get; set; }
        public int? MaxCampanias { get; set; }
        public int? MaxPdfPorCampania { get; set; }
        public bool PermiteMarcaAsesor { get; set; }
        public bool PermiteSatelite { get; set; }
        public bool PermiteIA { get; set; }
        public bool PermiteWhatsApp { get; set; }
        public int? CupoWhatsAppMes { get; set; }
        public int? CupoIAMes { get; set; }
        public bool Activo { get; set; } = true;
        public int Orden { get; set; }
        public string? MercadoPagoPreapprovalPlanId { get; set; }
    }

    public class CambiarPlanLicenciaVM
    {
        public int IdLicencia { get; set; }
        public int IdPlan { get; set; }
    }
}
