using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Model.Unidades;

namespace AgroForm.Model.Actividades
{
    public class Pulverizacion : EntityBaseWithLicencia, ILabor, IEntityBaseWithCampania, IEntityBaseWithMoneda, ILaborConConsumoStock
    {

        public DateTime Fecha { get; set; }
        public string Observacion { get; set; } = string.Empty;
        public decimal? Costo { get; set; }
        public decimal? CostoARS { get; set; }
        public decimal? CostoUSD { get; set; }


        public decimal? Volumen { get; set; }
        public int? IdUnidadVolumen { get; set; }
        public UnidadMedida? UnidadVolumen { get; set; }
        public decimal? Dosis { get; set; }
        public int? IdUnidadDosis { get; set; }
        public UnidadMedida? UnidadDosis { get; set; }
        public string CondicionesClimaticas { get; set; } = string.Empty;

        public int? IdProductoAgroquimico { get; set; }
        public Catalogo ProductoAgroquimico { get; set; } = null!;

        public int IdMoneda { get; set; }
        public Moneda Moneda { get; set; } = null!;
        public bool EsDolar => Moneda != null && Moneda.Id == 2 ? true : false;

        public int IdLote { get; set; }
        public Lote Lote { get; set; } = null!;

        public int IdTipoActividad { get; set; }
        public TipoActividad TipoActividad { get; set; } = null!;

        public int? IdUsuario { get; set; }
        public Usuario Usuario { get; set; } = null!;

        public int IdCampania { get; set; }
        public Campania Campania { get; set; } = null!;

        public int IdCicloCultivo { get; set; }
        public CicloCultivo CicloCultivo { get; set; } = null!;

        public int? IdProductoStock { get; set; }
        public decimal? CantidadProductoStock { get; set; }
        public int? IdDepositoStock { get; set; }
    }

}
