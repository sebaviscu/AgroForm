using System;
using System.Collections.Generic;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Model
{
    public enum EstadoOrdenTrabajo
    {
        Borrador = 1,
        Enviada = 2,
        Confirmada = 3,
        Cancelada = 4,
        Vencida = 5
    }

    /// <summary>
    /// Orden de trabajo técnico para un contratista/aplicador, con detalle de
    /// productos/insumos y link público seguro opcional.
    /// </summary>
    public class OrdenTrabajo : EntityBaseWithLicencia, IEntityBaseWithCampania
    {
        public int IdCampania { get; set; }
        public int IdCampo { get; set; }
        public int? IdLote { get; set; }
        public TipoActividadEnum TipoLabor { get; set; }
        public DateOnly FechaPlanificada { get; set; }
        public EstadoOrdenTrabajo Estado { get; set; }
        public string? Observaciones { get; set; }
        public int IdUsuarioResponsable { get; set; }
        public string? CondicionesTecnicas { get; set; }
        public DateTime? FechaConfirmacion { get; set; }
        public string? ObservacionesConfirmacion { get; set; }
        public int? IdLaborGenerada { get; set; }
        public Campo? Campo { get; set; }
        public Campania? Campania { get; set; }
        public Lote? Lote { get; set; }
        public ICollection<OrdenTrabajoDetalle> Detalles { get; set; } = new List<OrdenTrabajoDetalle>();
    }

    public class OrdenTrabajoDetalle : EntityBaseWithLicencia
    {
        public int IdOrdenTrabajo { get; set; }
        public int? IdProducto { get; set; }
        public string? ProductoTexto { get; set; }
        public decimal? Dosis { get; set; }
        public string? Unidad { get; set; }
        public int? IdDeposito { get; set; }
        public string? Observacion { get; set; }
        public OrdenTrabajo? OrdenTrabajo { get; set; }
    }

    /// <summary>
    /// Link público seguro (token hasheado) para consultar/confirmar una
    /// orden de trabajo sin usuario del contratista/aplicador.
    /// </summary>
    public class EnlaceOrdenTrabajo : EntityBaseWithLicencia
    {
        public int IdOrdenTrabajo { get; set; }
        public string TokenHash { get; set; } = string.Empty;
        public bool PermiteConfirmar { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public bool Revocado { get; set; }
        public DateTime? UltimoAcceso { get; set; }
        public OrdenTrabajo? OrdenTrabajo { get; set; }
    }
}
