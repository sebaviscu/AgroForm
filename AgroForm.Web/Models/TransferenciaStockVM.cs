namespace AgroForm.Web.Models
{
    public class TransferenciaStockVM
    {
        public int IdProducto { get; set; }
        public int IdDepositoOrigen { get; set; }
        public int IdDepositoDestino { get; set; }
        public decimal Cantidad { get; set; }
        public string? Observacion { get; set; }
    }
}
