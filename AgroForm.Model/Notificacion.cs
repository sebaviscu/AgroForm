using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Model.Configuracion;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Model
{
    public class Notificacion : EntityBaseWithLicencia
    {
        public int IdUsuario { get; set; }
        public Usuario Usuario { get; set; } = null!;
        public TipoNotificacion Tipo { get; set; }
        public DateTime FechaReferencia { get; set; }
        public string? Mensaje { get; set; }

        [NonUpdatable]
        public bool Leida { get; set; }

        [NonUpdatable]
        public DateTime? FechaLeida { get; set; }
    }
}
