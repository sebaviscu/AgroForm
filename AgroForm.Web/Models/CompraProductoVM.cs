namespace AgroForm.Web.Models
{
    public class CompraProductoVM : EntityBaseWithLicenciaVM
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
        public bool EsDolar { get; set; }
        public int IdMoneda { get; set; }
        public string MonedaCodigo => EsDolar || IdMoneda == 2 ? "USD" : "ARS";
        public int IdDeposito { get; set; }
        public string? DepositoNombre { get; set; }
        public string? CampaniaNombre { get; set; }
        public int? IdGasto { get; set; }
        public List<CompraProductoDetalleVM> Detalles { get; set; } = new();
    }

    public class CompraProductoDetalleVM : EntityBaseVM
    {
        public int IdProducto { get; set; }
        public string? ProductoNombre { get; set; }
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal Subtotal { get; set; }
    }
}
