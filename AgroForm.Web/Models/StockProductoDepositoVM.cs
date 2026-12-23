namespace AgroForm.Web.Models
{
    public class StockProductoDepositoVM : EntityBaseWithLicenciaVM
    {
        public int IdProducto { get; set; }
        public string? ProductoNombre { get; set; }
        public int IdDeposito { get; set; }
        public string? DepositoNombre { get; set; }
        public decimal Cantidad { get; set; }
        public decimal? StockMinimo { get; set; }
        public bool EsNegativo => Cantidad < 0;
    }
}
