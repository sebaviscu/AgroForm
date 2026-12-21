using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Model.Configuracion;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Model
{
    public class RegistroClima : EntityBaseWithLicencia
    {
        public DateTime Fecha { get; set; }
        public decimal Milimetros { get; set; }
        public TipoClima TipoClima { get; set; }
        public string? Observaciones { get; set; }

        public int IdCampo { get; set; }
        public Campo Campo { get; set; } = null!;

        [NonUpdatable]
        public int? IdCampania { get; set; }
        public Campania? Campania { get; set; }

        [NonUpdatable]
        public OrigenRegistroClima Origen { get; set; } = OrigenRegistroClima.Manual;
        [NonUpdatable]
        public string? Fuente { get; set; }
        [NonUpdatable]
        public string? ClaveExterna { get; set; }
        [NonUpdatable]
        public bool Confirmado { get; set; }
    }
}
