using AgroForm.Model.Tenancy;

namespace AgroForm.Model
{
    /// <summary>
    /// Registro global de eventos de webhook de Mercado Pago para idempotencia
    /// y trazabilidad. No guarda datos de tarjeta ni secretos.
    /// </summary>
    public class EventoWebhookMercadoPago : EntityBase, IGlobalEntity
    {
        public string EventKey { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty;
        public string? ResourceId { get; set; }
        public string? Payload { get; set; }
        public bool Procesado { get; set; }
        public string? Error { get; set; }
        public DateTime FechaRecepcion { get; set; }
        public DateTime? FechaProcesamiento { get; set; }
    }
}
