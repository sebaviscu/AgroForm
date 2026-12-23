namespace AgroForm.Model
{
    /// <summary>
    /// Contrato mínimo para que una labor indique el producto de stock consumido.
    /// Todos los campos son opcionales: si no se informan, la labor no consume stock.
    /// </summary>
    public interface ILaborConConsumoStock
    {
        int? IdProductoStock { get; set; }
        decimal? CantidadProductoStock { get; set; }
        int? IdDepositoStock { get; set; }
    }

    public enum TipoProductoStockEnum
    {
        Agroquimico = 1,
        Fertilizante = 2,
        Semilla = 3,
        Combustible = 4,
        Otro = 99
    }

    public enum TipoMovimientoStockEnum
    {
        Compra = 1,
        Consumo = 2,
        Ajuste = 3,
        Transferencia = 4,
        Devolucion = 5
    }
}
