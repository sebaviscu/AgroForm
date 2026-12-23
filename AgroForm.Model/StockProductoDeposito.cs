namespace AgroForm.Model
{
    /// <summary>
    /// Saldo actual de un producto en un depósito. Se permite cantidad negativa
    /// por decisión de producto; cada cambio queda respaldado por MovimientoStock.
    /// </summary>
    public class StockProductoDeposito : EntityBaseWithLicencia
    {
        public int IdProducto { get; set; }
        public Producto? Producto { get; set; }
        public int IdDeposito { get; set; }
        public Deposito? Deposito { get; set; }
        public decimal Cantidad { get; set; }
    }
}
