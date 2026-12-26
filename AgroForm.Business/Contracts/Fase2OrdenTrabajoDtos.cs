using AgroForm.Model;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Contracts
{
    public class OrdenTrabajoDetalleDto
    {
        public int Id { get; set; }
        public int? IdProducto { get; set; }
        public string? ProductoTexto { get; set; }
        public decimal? Dosis { get; set; }
        public string? Unidad { get; set; }
        public int? IdDeposito { get; set; }
        public string? Observacion { get; set; }
    }

    public class OrdenTrabajoInputDto
    {
        public int Id { get; set; }
        public int IdCampo { get; set; }
        public int? IdLote { get; set; }
        public TipoActividadEnum TipoLabor { get; set; }
        public DateOnly FechaPlanificada { get; set; }
        public string? Observaciones { get; set; }
        public string? CondicionesTecnicas { get; set; }
        public List<OrdenTrabajoDetalleDto> Detalles { get; set; } = new();
    }

    public class OrdenTrabajoDto
    {
        public int Id { get; set; }
        public int IdCampania { get; set; }
        public string? CampaniaNombre { get; set; }
        public int IdCampo { get; set; }
        public string? CampoNombre { get; set; }
        public int? IdLote { get; set; }
        public string? LoteNombre { get; set; }
        public TipoActividadEnum TipoLabor { get; set; }
        public string TipoLaborNombre { get; set; } = string.Empty;
        public DateOnly FechaPlanificada { get; set; }
        public EstadoOrdenTrabajo Estado { get; set; }
        public string EstadoNombre { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public int IdUsuarioResponsable { get; set; }
        public string? CondicionesTecnicas { get; set; }
        public DateTime? FechaConfirmacion { get; set; }
        public string? ObservacionesConfirmacion { get; set; }
        public int? IdLaborGenerada { get; set; }
        public List<OrdenTrabajoDetalleDto> Detalles { get; set; } = new();
    }

    public class OrdenTrabajoAccionRequest
    {
        public int Id { get; set; }
    }

    public class CrearEnlaceOrdenTrabajoRequest
    {
        public int IdOrdenTrabajo { get; set; }
        public bool PermiteConfirmar { get; set; } = true;
        public int? DiasVigencia { get; set; }
    }

    public class CrearEnlaceOrdenTrabajoDto
    {
        public int Id { get; set; }
        public int IdOrdenTrabajo { get; set; }
        public string Url { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public DateTime FechaExpiracion { get; set; }
        public int DiasVigencia { get; set; }
        public bool PermiteConfirmar { get; set; }
    }

    public class EnlaceOrdenTrabajoItemDto
    {
        public int Id { get; set; }
        public int IdOrdenTrabajo { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public bool Revocado { get; set; }
        public bool PermiteConfirmar { get; set; }
        public DateTime? UltimoAcceso { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string? CreadoPor { get; set; }
    }

    public class RevocarEnlaceOrdenTrabajoRequest
    {
        public int Id { get; set; }
    }

    public class OrdenTrabajoDetallePublicoDto
    {
        public string Producto { get; set; } = string.Empty;
        public decimal? Dosis { get; set; }
        public string? Unidad { get; set; }
        public string? Observacion { get; set; }
        public string? RegistroSENASA { get; set; }
        public string? PrincipioActivo { get; set; }
        public int? CarenciaDias { get; set; }
        public int? PeriodoReingresoHoras { get; set; }
    }

    public class OrdenTrabajoPublicoDto
    {
        public string Token { get; set; } = string.Empty;
        public int IdOrdenTrabajo { get; set; }
        public int IdCampania { get; set; }
        public string NombreCampania { get; set; } = string.Empty;
        public string NombreCampo { get; set; } = string.Empty;
        public string? NombreLote { get; set; }
        public TipoActividadEnum TipoLabor { get; set; }
        public string TipoLaborNombre { get; set; } = string.Empty;
        public DateOnly FechaPlanificada { get; set; }
        public EstadoOrdenTrabajo Estado { get; set; }
        public string EstadoNombre { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public string? CondicionesTecnicas { get; set; }
        public DateTime? FechaConfirmacion { get; set; }
        public string? ObservacionesConfirmacion { get; set; }
        public bool PermiteConfirmar { get; set; }
        public bool Confirmada { get; set; }
        public bool Cancelada { get; set; }
        public bool PuedeConfirmar { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public DateOnly FechaActual { get; set; }
        public MarcaAsesorPublicaDto Marca { get; set; } = new();
        public List<OrdenTrabajoDetallePublicoDto> Detalles { get; set; } = new();
    }

    public class ConfirmarOrdenTrabajoRequest
    {
        public DateOnly? FechaReal { get; set; }
        public string? Observaciones { get; set; }
    }

    public class ConfirmarOrdenTrabajoDto
    {
        public int IdOrdenTrabajo { get; set; }
        public EstadoOrdenTrabajo Estado { get; set; }
        public string EstadoNombre { get; set; } = string.Empty;
        public DateTime? FechaConfirmacion { get; set; }
        public string? ObservacionesConfirmacion { get; set; }
        public int? IdLaborGenerada { get; set; }
        public bool YaConfirmada { get; set; }
        public string Mensaje { get; set; } = string.Empty;
    }
}
