using AgroForm.Model;

namespace AgroForm.Web.Models
{
    public class MovimientoStockVM : EntityBaseWithLicenciaVM
    {
        public int IdProducto { get; set; }
        public string? ProductoNombre { get; set; }
        public int IdDeposito { get; set; }
        public string? DepositoNombre { get; set; }
        public TipoMovimientoStockEnum Tipo { get; set; }
        public decimal Cantidad { get; set; }
        public decimal? CostoUnitario { get; set; }
        public decimal? CostoTotal { get; set; }
        public int IdMoneda { get; set; }
        public int IdCampania { get; set; }
        public string? CampaniaNombre { get; set; }
        public int? IdLabor { get; set; }
        public int? IdTipoActividad { get; set; }
        public int? IdCompraProducto { get; set; }
        public int? IdCompraProductoDetalle { get; set; }
        public string? Observacion { get; set; }
        public DateOnly Fecha { get; set; }
    }
}
