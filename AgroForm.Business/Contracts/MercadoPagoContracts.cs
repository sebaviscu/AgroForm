using System;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Error tipado de la integración con Mercado Pago. El mensaje está pensado
    /// para diagnóstico interno y nunca incluye tokens ni secretos; los services
    /// lo traducen a OperationResult con un mensaje funcional para el usuario.
    /// </summary>
    public class MercadoPagoException : Exception
    {
        public MercadoPagoException(
            string message,
            string errorCode = "MERCADO_PAGO_ERROR",
            int? statusCode = null,
            Exception? innerException = null)
            : base(message, innerException)
        {
            ErrorCode = errorCode;
            StatusCode = statusCode;
        }

        public string ErrorCode { get; }
        public int? StatusCode { get; }
    }

    public class MercadoPagoPreapprovalRequest
    {
        public string Reason { get; set; } = string.Empty;
        public string ExternalReference { get; set; } = string.Empty;
        public string BackUrl { get; set; } = string.Empty;
        public string? PayerEmail { get; set; }
        public string Status { get; set; } = "pending";
        public decimal Monto { get; set; }
        public string Moneda { get; set; } = "ARS";
        public int FrecuenciaMeses { get; set; } = 1;
        public string FrequencyType { get; set; } = "months";
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaFin { get; set; }
        public string? PreapprovalPlanId { get; set; }
    }

    public class MercadoPagoPreapprovalUpdateRequest
    {
        public string? Status { get; set; }
        public string? Reason { get; set; }
        public decimal? Monto { get; set; }
        public string? Moneda { get; set; }
    }

    public class MercadoPagoPreapprovalDto
    {
        public string Id { get; set; } = string.Empty;
        public string Estado { get; set; } = "pending";
        public string? Reason { get; set; }
        public string? ExternalReference { get; set; }
        public string? PreapprovalPlanId { get; set; }
        public string? PayerEmail { get; set; }
        public string? InitPoint { get; set; }
        public string? SandboxInitPoint { get; set; }
        public string? BackUrl { get; set; }
        public decimal Monto { get; set; }
        public string Moneda { get; set; } = "ARS";
        public int FrecuenciaMeses { get; set; } = 1;
        public DateTime? FechaInicio { get; set; }
        public DateTime? FechaProximoPago { get; set; }
        public DateTime? FechaFin { get; set; }
        public DateTime? FechaCreacion { get; set; }
        public string? StatusDetail { get; set; }
    }

    public class MercadoPagoPreapprovalPlanRequest
    {
        public string Reason { get; set; } = string.Empty;
        public string BackUrl { get; set; } = string.Empty;
        public decimal Monto { get; set; }
        public string Moneda { get; set; } = "ARS";
        public int FrecuenciaMeses { get; set; } = 1;
        public string FrequencyType { get; set; } = "months";
        public int? Repetitions { get; set; }
        public int? FreeTrialDias { get; set; }
    }

    public class MercadoPagoPreapprovalPlanDto
    {
        public string Id { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public string? InitPoint { get; set; }
        public string? BackUrl { get; set; }
        public string? Reason { get; set; }
        public decimal Monto { get; set; }
        public string Moneda { get; set; } = "ARS";
        public int FrecuenciaMeses { get; set; } = 1;
        public int? Repetitions { get; set; }
        public int? FreeTrialDias { get; set; }
        public DateTime? FechaCreacion { get; set; }
    }

    /// <summary>
    /// Pago recurrente mapeado desde <c>authorized_payments</c> o desde
    /// <c>v1/payments</c>. <see cref="Id"/> es el identificador de pago que se
    /// usa como clave idempotente (<c>MpPaymentId</c>).
    /// </summary>
    public class MercadoPagoPagoDto
    {
        public string Id { get; set; } = string.Empty;
        public string? AuthorizedPaymentId { get; set; }
        public string? PreapprovalId { get; set; }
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
        public DateTime? ProximoPago { get; set; }
    }
}
