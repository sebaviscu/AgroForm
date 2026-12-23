namespace AgroForm.Model
{
    /// <summary>
    /// Pago recurrente (authorized_payment) o pago asociado a una suscripción
    /// de Mercado Pago. Se conserva el importe bruto, neto y comisión cuando MP
    /// los informa, para conciliación y reportes de ingresos.
    /// </summary>
    public class PagoSuscripcion : EntityBaseWithLicencia
    {
        public int? IdSuscripcion { get; set; }
        public SuscripcionMercadoPago? Suscripcion { get; set; }
        public string? PreapprovalId { get; set; }
        public string MpPaymentId { get; set; } = string.Empty;
        public string? ExternalReference { get; set; }
        public string Estado { get; set; } = "pending";
        public decimal Importe { get; set; }
        public decimal? Neto { get; set; }
        public decimal? Comision { get; set; }
        public string Moneda { get; set; } = "ARS";
        public DateTime? FechaPago { get; set; }
        public DateTime? FechaAcreditacion { get; set; }
        public DateTime? PeriodoDesde { get; set; }
        public DateTime? PeriodoHasta { get; set; }
        public string? Motivo { get; set; }
    }
}
