using AgroForm.Model.Tenancy;

namespace AgroForm.Model
{
    /// <summary>
    /// Auditoría de acciones administrativas de SuperAdmin (soporte, cambios de
    /// plan/prueba, suspensión/reactivación, conciliaciones). Es global y se
    /// escribe dentro de un scope de sistema explícito.
    /// </summary>
    public class AuditoriaAdmin : EntityBase, IGlobalEntity
    {
        public int? IdLicenciaAfectada { get; set; }
        public string Accion { get; set; } = string.Empty;
        public string Detalle { get; set; } = string.Empty;
        public string Usuario { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
    }
}
