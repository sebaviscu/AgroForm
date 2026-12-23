namespace AgroForm.Web.Models
{
    public class AjusteStockVM
    {
        public int IdProducto { get; set; }
        public int? IdDeposito { get; set; }
        public decimal Cantidad { get; set; }
        public string? Observacion { get; set; }
    }
}
