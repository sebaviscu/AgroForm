using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Model.Configuracion;

namespace AgroForm.Model
{
    public class Campo : EntityBaseWithLicencia
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Ubicacion { get; set; }
        public decimal? SuperficieHectareas { get; set; }
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
        public string? CoordenadasPoligono { get; set; } // JSON con las coordenadas
        // Asignado por ClienteAsesorService; la edición normal de Campo no debe pisarlo.
        [NonUpdatable]
        public int? IdClienteAsesor { get; set; }


        public List<Lote> Lotes { get; set; } = new List<Lote>();
        public List<RegistroClima> RegistrosClima { get; set; } = new List<RegistroClima>();
    }
}
