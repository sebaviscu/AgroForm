using AgroForm.Model;

namespace AgroForm.Web.Models
{
    public class ProductoVM : EntityBaseWithLicenciaVM
    {
        public string Nombre { get; set; } = string.Empty;
        public TipoProductoStockEnum Tipo { get; set; } = TipoProductoStockEnum.Otro;
        public int? IdUnidadMedida { get; set; }
        public string? UnidadMedidaNombre { get; set; }
        public int? IdCatalogo { get; set; }
        public string? CatalogoNombre { get; set; }
        public decimal? StockMinimo { get; set; }
        public decimal? CostoReferencia { get; set; }
        public string? Observacion { get; set; }
        public string? RegistroSENASA { get; set; }
        public string? PrincipioActivo { get; set; }
        public int? CarenciaDias { get; set; }
        public int? PeriodoReingresoHoras { get; set; }
        public bool Activo { get; set; } = true;
    }
}
