namespace AgroForm.Model
{
    public enum EstadoMensajeWebhookWhatsApp
    {
        Pendiente = 1,
        Procesando = 2,
        Procesado = 3,
        Error = 4
    }

    /// <summary>
    /// Cola persistente y global de mensajes entrantes del webhook de WhatsApp.
    /// Guarda sólo lo mínimo necesario para reprocesar el mensaje cuando el
    /// webhook responde rápido; el acceso queda restringido a system scope por
    /// RLS (<c>fn_SystemOnlyPredicate</c>) porque aún no se resolvió la licencia.
    /// La deduplicación es por <see cref="ProveedorMessageId"/>.
    /// </summary>
    public class MensajeWebhookWhatsApp : EntityBase, Tenancy.IGlobalEntity
    {
        public string ProveedorMessageId { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public TipoMensajeCaptura TipoMensaje { get; set; }
        public string? Texto { get; set; }
        public string? MediaId { get; set; }
        public string? MimeType { get; set; }
        public EstadoMensajeWebhookWhatsApp Estado { get; set; } = EstadoMensajeWebhookWhatsApp.Pendiente;
        public int Intentos { get; set; }
        public DateTime? ProximoIntento { get; set; }
        public DateTime? FechaInicioProcesamiento { get; set; }
        public DateTime? FechaFinProcesamiento { get; set; }
        public string? Error { get; set; }
        public int? IdCapturaEntrante { get; set; }
    }
}
