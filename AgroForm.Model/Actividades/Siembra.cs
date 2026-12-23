using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Model.Unidades;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Model.Actividades
{
    public class Siembra : EntityBaseWithLicencia, ILabor, IEntityBaseWithCampania, IEntityBaseWithMoneda, ILaborConConsumoStock
    {

        public DateTime Fecha { get; set; }
        public string Observacion { get; set; } = string.Empty;
        public decimal? Superficie { get; set; }
        public int? IdUnidadSuperficie { get; set; }
        public UnidadMedida? UnidadSuperficie { get; set; }
        public decimal? SuperficieHa { get; set; }
        public decimal? Densidad { get; set; }
        public int? IdUnidadDensidad { get; set; }
        public UnidadMedida? UnidadDensidad { get; set; }
        public decimal? DensidadSemillaKgHa { get; set; }
        public EpocaSiembra? Epoca { get; set; }
        public decimal? Costo { get; set; }
        public decimal? CostoARS { get; set; }
        public decimal? CostoUSD { get; set; }


        public int IdMoneda { get; set; }
        public Moneda Moneda { get; set; } = null!;
        public bool EsDolar => Moneda != null && Moneda.Id == 2 ? true : false;

        public int IdCultivo { get; set; }
        public Cultivo Cultivo { get; set; } = null!;

        public int? IdMetodoSiembra { get; set; }
        public Catalogo MetodoSiembra { get; set; } = null!;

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
