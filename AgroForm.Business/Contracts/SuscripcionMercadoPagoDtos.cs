namespace AgroForm.Business.Contracts
{
    public class CrearCheckoutSuscripcionRequest
    {
        public int? IdPlan { get; set; }
        public string? CodigoPlan { get; set; }
    }

    public class CheckoutSuscripcionDto
    {
        public int IdSuscripcion { get; set; }
        public string PreapprovalId { get; set; } = string.Empty;
        public string ExternalReference { get; set; } = string.Empty;
        public string Estado { get; set; } = "pending";
        public int? IdPlan { get; set; }
        public string? PlanCodigo { get; set; }
        public string? PlanNombre { get; set; }
        public decimal Monto { get; set; }
        public string Moneda { get; set; } = "ARS";
        public int FrecuenciaMeses { get; set; }
        public DateTime? FechaInicio { get; set; }
        public string? InitPoint { get; set; }
        public string? SandboxInitPoint { get; set; }
        public string? UrlCheckout { get; set; }
    }

    public class PlanComercialDto
    {
        public int Id { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public decimal PrecioMensual { get; set; }
        public int PeriodicidadMeses { get; set; }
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
        public bool Activo { get; set; }
        public int Orden { get; set; }
        public string? MercadoPagoPreapprovalPlanId { get; set; }
    }

    public class SuscripcionMercadoPagoDto
    {
        public int Id { get; set; }
        public int? IdLicencia { get; set; }
        public int? IdPlan { get; set; }
        public string? PlanCodigo { get; set; }
        public string? PlanNombre { get; set; }
        public string PreapprovalId { get; set; } = string.Empty;
        public string? PreapprovalPlanId { get; set; }
        public string ExternalReference { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public decimal Monto { get; set; }
        public string Moneda { get; set; } = string.Empty;
        public int FrecuenciaMeses { get; set; }
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaFinPeriodo { get; set; }
        public DateTime? FechaProximoPago { get; set; }
        public DateTime? GraciaHasta { get; set; }
        public string? PayerEmail { get; set; }
        public string? Motivo { get; set; }
        public DateTime? FechaCancelacion { get; set; }
        public DateTime? FechaPausa { get; set; }
        public DateTime? FechaCreacion { get; set; }
    }

    public class PagoSuscripcionDto
    {
        public int Id { get; set; }
        public int? IdLicencia { get; set; }
        public int? IdSuscripcion { get; set; }
        public string? PreapprovalId { get; set; }
        public string MpPaymentId { get; set; } = string.Empty;
        public string? ExternalReference { get; set; }
        public string Estado { get; set; } = string.Empty;
        public decimal Importe { get; set; }
        public decimal? Neto { get; set; }
        public decimal? Comision { get; set; }
        public string Moneda { get; set; } = string.Empty;
        public DateTime? FechaPago { get; set; }
        public DateTime? FechaAcreditacion { get; set; }
        public DateTime? PeriodoDesde { get; set; }
        public DateTime? PeriodoHasta { get; set; }
        public string? Motivo { get; set; }
    }

    public class EstadoSuscripcionDto
    {
        public int? IdLicencia { get; set; }
        public bool LicenciaActiva { get; set; }
        public bool EsPlanGratuito { get; set; }
        public int? IdPlanActual { get; set; }
        public string? PlanActualCodigo { get; set; }
        public string? PlanActualNombre { get; set; }
        public decimal? PrecioMensual { get; set; }
        public int? PeriodicidadMeses { get; set; }
        public List<PlanComercialDto> PlanesDisponibles { get; set; } = new();
        public SuscripcionMercadoPagoDto? SuscripcionActual { get; set; }
        public PagoSuscripcionDto? UltimoPago { get; set; }
    }

    public class AccionSuscripcionRequest
    {
        public int IdSuscripcion { get; set; }
    }

    public class ReconciliarSuscripcionRequest
    {
        public int? IdSuscripcion { get; set; }
        public string? PreapprovalId { get; set; }
        public string? ExternalReference { get; set; }
        public string? MpPaymentId { get; set; }
    }

    public class ReconciliarSuscripcionDto
    {
        public SuscripcionMercadoPagoDto? Suscripcion { get; set; }
        public PagoSuscripcionDto? Pago { get; set; }
        public bool Procesado { get; set; }
        public bool Duplicado { get; set; }
    }

    public class ProcesarWebhookRequest
    {
        public string Tipo { get; set; } = string.Empty;
        public string? Accion { get; set; }
        public string? ResourceId { get; set; }
        public string? Payload { get; set; }
        public string? EventId { get; set; }
    }

    public class WebhookProcesamientoDto
    {
        public string EventKey { get; set; } = string.Empty;
        public bool Procesado { get; set; }
        public bool Duplicado { get; set; }
        public string? EstadoSuscripcion { get; set; }
        public int? IdSuscripcion { get; set; }
    }
}
