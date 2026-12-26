using System;

namespace AgroForm.Model
{
    public enum TipoAlerta
    {
        Helada = 1,
        Lluvia = 2,
        VentanaAplicacion = 3,
        Recordatorio = 4,
        StockMinimo = 5
    }

    public enum EstadoAlertaEnviada
    {
        Enviada = 1,
        Error = 2,
        Omitida = 3
    }

    /// <summary>
    /// Regla configurable de alerta proactiva por campo/lote.
    /// </summary>
    public class ReglaAlerta : EntityBaseWithLicencia
    {
        public int? IdCampo { get; set; }
        public int? IdLote { get; set; }
        public TipoAlerta Tipo { get; set; }
        public string? ParametrosJson { get; set; }
        public string Canales { get; set; } = string.Empty;
        public int IdUsuarioCreador { get; set; }
        public bool Activa { get; set; } = true;
        public string? Descripcion { get; set; }
    }

    /// <summary>
    /// Preferencia de canal (opt-out y horario silencioso) por usuario.
    /// </summary>
    public class PreferenciaAlertaUsuario : EntityBaseWithLicencia
    {
        public int IdUsuario { get; set; }
        public string Canal { get; set; } = string.Empty;
        public bool Activo { get; set; } = true;
        public int? HoraSilencioDesde { get; set; }
        public int? HoraSilencioHasta { get; set; }
    }

    /// <summary>
    /// Registro de alertas enviadas con clave de deduplicación por
    /// licencia/evento/canal.
    /// </summary>
    public class AlertaEnviada : EntityBaseWithLicencia
    {
        public int? IdRegla { get; set; }
        public TipoAlerta Tipo { get; set; }
        public string ClaveDedupe { get; set; } = string.Empty;
        public string Canal { get; set; } = string.Empty;
        public EstadoAlertaEnviada Estado { get; set; }
        public string? Mensaje { get; set; }
        public int? IdNotificacion { get; set; }
        public DateTime? FechaEvento { get; set; }
        public string? Error { get; set; }
    }

    /// <summary>
    /// Suscripción Web Push (PWA) por usuario. El endpoint activo es único
    /// por licencia.
    /// </summary>
    public class SuscripcionPush : EntityBaseWithLicencia
    {
        public int IdUsuario { get; set; }
        public string Endpoint { get; set; } = string.Empty;
        public string EndpointHash { get; set; } = string.Empty;
        public string P256dh { get; set; } = string.Empty;
        public string Auth { get; set; } = string.Empty;
        public string? UserAgent { get; set; }
        public bool Activa { get; set; } = true;
        public DateTime? FechaBaja { get; set; }
    }
}
