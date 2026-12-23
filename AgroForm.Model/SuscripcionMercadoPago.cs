namespace AgroForm.Model
{
    /// <summary>
    /// Suscripción de Mercado Pago (preapproval) asociada a una licencia.
    /// El estado es el estado técnico informado por Mercado Pago.
    /// </summary>
    public class SuscripcionMercadoPago : EntityBaseWithLicencia
    {
        public int? IdPlan { get; set; }
        public PlanLicencia? Plan { get; set; }
        public string PreapprovalId { get; set; } = string.Empty;
        public string? PreapprovalPlanId { get; set; }
        public string ExternalReference { get; set; } = string.Empty;
        public string Estado { get; set; } = "pending";
        public decimal Monto { get; set; }
        public string Moneda { get; set; } = "ARS";
        public int FrecuenciaMeses { get; set; } = 1;
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaFinPeriodo { get; set; }
        public DateTime? FechaProximoPago { get; set; }
        public DateTime? GraciaHasta { get; set; }
        public string? PayerEmail { get; set; }
        public string? Motivo { get; set; }
        public DateTime? FechaCancelacion { get; set; }
        public DateTime? FechaPausa { get; set; }
    }
}
