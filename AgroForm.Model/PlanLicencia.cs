using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;

namespace AgroForm.Model
{
    /// <summary>
    /// Catálogo global de planes comerciales de RindeCampo. Los límites null
    /// significan "sin límite" y los precios son configurables desde SuperAdmin.
    /// </summary>
    public class PlanLicencia : EntityBase, IGlobalEntity
    {
        public const string CodigoGratuito = "Gratuito";
        public const string CodigoPremium = "Premium";
        public const string CodigoAsesorEmpresa = "AsesorEmpresa";

        [NonUpdatable]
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
        // null = sin límite; 0 = sin cupo.
        public int? CupoWhatsAppMes { get; set; }
        public int? CupoIAMes { get; set; }
        public bool Activo { get; set; } = true;
        public int Orden { get; set; }
        public string? MercadoPagoPreapprovalPlanId { get; set; }
    }
}
