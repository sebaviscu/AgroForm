using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public class ReglaAlertaRequest
    {
        public int Id { get; set; }
        public int? IdCampo { get; set; }
        public int? IdLote { get; set; }
        public TipoAlerta Tipo { get; set; }
        public string? ParametrosJson { get; set; }
        public string? Canales { get; set; }
        public bool Activa { get; set; } = true;
        public string? Descripcion { get; set; }
    }

    public class ReglaAlertaDto
    {
        public int Id { get; set; }
        public int? IdCampo { get; set; }
        public int? IdLote { get; set; }
        public TipoAlerta Tipo { get; set; }
        public string? ParametrosJson { get; set; }
        public string Canales { get; set; } = string.Empty;
        public int IdUsuarioCreador { get; set; }
        public bool Activa { get; set; }
        public string? Descripcion { get; set; }
        public DateTime? FechaAlta { get; set; }
    }

    public class PreferenciaAlertaRequest
    {
        public string? Canal { get; set; }
        public bool Activo { get; set; } = true;
        public int? HoraSilencioDesde { get; set; }
        public int? HoraSilencioHasta { get; set; }
    }

    public class PreferenciaAlertaDto
    {
        public int Id { get; set; }
        public string Canal { get; set; } = string.Empty;
        public bool Activo { get; set; }
        public int? HoraSilencioDesde { get; set; }
        public int? HoraSilencioHasta { get; set; }
    }

    public class AlertaEnviadaDto
    {
        public int Id { get; set; }
        public int? IdRegla { get; set; }
        public TipoAlerta Tipo { get; set; }
        public string ClaveDedupe { get; set; } = string.Empty;
        public string Canal { get; set; } = string.Empty;
        public EstadoAlertaEnviada Estado { get; set; }
        public string? Mensaje { get; set; }
        public int? IdNotificacion { get; set; }
        public DateTime? FechaEvento { get; set; }
        public string? Error { get; set; }
        public DateTime? Fecha { get; set; }
    }

    public class ResultadoEvaluacionAlertasDto
    {
        public int? IdLicencia { get; set; }
        public int ReglasEvaluadas { get; set; }
        public int EventosDetectados { get; set; }
        public int AlertasEnviadas { get; set; }
        public int Omitidas { get; set; }
        public int Duplicadas { get; set; }
        public int OmitidasPorClima { get; set; }
        public List<string> Errores { get; set; } = new();
    }

    public class CampoOpcionAlerta
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
    }

    public class LoteOpcionAlerta
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public int IdCampo { get; set; }
    }

    public class ProductoOpcionAlerta
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal? StockMinimo { get; set; }
    }

    public class DepositoOpcionAlerta
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    public class OpcionesAlertasDto
    {
        public List<CampoOpcionAlerta> Campos { get; set; } = new();
        public List<LoteOpcionAlerta> Lotes { get; set; } = new();
        public List<ProductoOpcionAlerta> Productos { get; set; } = new();
        public List<DepositoOpcionAlerta> Depositos { get; set; } = new();
    }

    public class SuscribirPushRequest
    {
        public string? Endpoint { get; set; }
        public string? P256dh { get; set; }
        public string? Auth { get; set; }
    }

    public class DesuscribirPushRequest
    {
        public string? Endpoint { get; set; }
    }

    public class SuscripcionPushDto
    {
        public int Id { get; set; }
        public bool Activa { get; set; }
        public string? UserAgent { get; set; }
        public DateTime? FechaAlta { get; set; }
        public DateTime? FechaBaja { get; set; }
    }

    public class WebPushResultDto
    {
        public bool Exito { get; set; }
        public bool Omitido { get; set; }
        public bool SuscripcionExpirada { get; set; }
        public int? StatusCode { get; set; }
        public string? Error { get; set; }
    }
}
