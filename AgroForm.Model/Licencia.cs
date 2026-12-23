using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Model
{
    public class Licencia : EntityBase, IGlobalEntity
    {
        public string? RazonSocial { get; set; }
        public string? NombreContacto { get; set; }
        public string? NumeroContacto { get; set; }
        public TipoLicenciaEnum TipoLicencia { get; set; }
        public bool Activo { get; set; }

        public bool EsPrueba { get; set; }
        public DateTime? FechaFinPrueba { get; set; }

        /// <summary>
        /// Marca las licencias autoservicio creadas desde el registro público,
        /// sujetas a los límites del Plan Gratuito "Campo Único". Las licencias
        /// creadas por administración quedan en false (sin límites de este plan).
        /// No se modifica desde altas/ediciones administrativas.
        /// </summary>
        [NonUpdatable]
        public bool EsPlanGratuito { get; set; }

        /// <summary>
        /// Plan comercial asignado. Null en licencias legacy creadas antes del
        /// catálogo de planes; en ese caso se usa EsPlanGratuito como fallback.
        /// Se modifica solo mediante el servicio de planes/SuperAdmin.
        /// </summary>
        [NonUpdatable]
        public int? IdPlan { get; set; }
        public PlanLicencia? Plan { get; set; }

        public ICollection<PagoLicencia>? PagoLicencias { get; set; }
    }

    public class PagoLicencia : EntityBaseWithLicencia
    {
        public Licencia? Licencia { get; set; }

        public TipoPagoLicenciaEnum TipoPagoLicencia { get; set; }
        public decimal Precio { get; set; }
        public DateTime Fecha {  get; set; }
    }
    
}
