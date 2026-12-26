namespace AgroForm.Model
{
    /// <summary>
    /// Compra de productos/insumos. Aumenta stock en el depósito destino y
    /// registra (o vincula) el gasto de la campaña para no duplicar costos.
    /// </summary>
    public class CompraProducto : EntityBaseWithLicencia, IEntityBaseWithCampania, IEntityBaseWithMoneda
    {
        public DateOnly Fecha { get; set; }
        public string? Proveedor { get; set; }
        public string? NumeroComprobante { get; set; }
        public string? NumeroRemito { get; set; }
        public DateOnly? FechaRemito { get; set; }
        public string? Observacion { get; set; }
        public decimal Total { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
        public int IdMoneda { get; set; }
        public Moneda? Moneda { get; set; }
        public int IdCampania { get; set; }
        public Campania? Campania { get; set; }
        public int IdDeposito { get; set; }
        public Deposito? Deposito { get; set; }
        public int? IdGasto { get; set; }
        public Gasto? Gasto { get; set; }
        public ICollection<CompraProductoDetalle> Detalles { get; set; } = new List<CompraProductoDetalle>();
    }

    public class CompraProductoDetalle : EntityBaseWithLicencia
    {
        public int IdCompraProducto { get; set; }
        public CompraProducto? CompraProducto { get; set; }
        public int IdProducto { get; set; }
        public Producto? Producto { get; set; }
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal Subtotal { get; set; }
    }
}
