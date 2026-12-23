namespace AgroForm.Model
{
    /// <summary>
    /// Libro histórico de movimientos de stock. La cantidad es firmada:
    /// positiva para compras/devoluciones/entradas y negativa para consumos/salidas.
    /// </summary>
    public class MovimientoStock : EntityBaseWithLicencia, IEntityBaseWithCampania, IEntityBaseWithMoneda
    {
        public int IdProducto { get; set; }
        public Producto? Producto { get; set; }
        public int IdDeposito { get; set; }
        public Deposito? Deposito { get; set; }
        public TipoMovimientoStockEnum Tipo { get; set; }
        public decimal Cantidad { get; set; }
        public decimal? CostoUnitario { get; set; }
        public decimal? CostoTotal { get; set; }
        public int IdMoneda { get; set; }
        public Moneda? Moneda { get; set; }
        public int IdCampania { get; set; }
        public Campania? Campania { get; set; }
        public int? IdLabor { get; set; }
        public int? IdTipoActividad { get; set; }
        public int? IdCompraProducto { get; set; }
        public int? IdCompraProductoDetalle { get; set; }
        public string? Observacion { get; set; }
        public DateOnly Fecha { get; set; }
    }
}
