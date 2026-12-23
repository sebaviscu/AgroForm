using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Actividades;

namespace AgroForm.Business.Contracts
{
    public interface IStockService : IServiceBase<MovimientoStock>
    {
        Task<OperationResult<List<StockProductoDeposito>>> GetStockAsync(int? idProducto = null, int? idDeposito = null);

        Task<OperationResult<List<MovimientoStock>>> BuscarAsync(
            int? idProducto = null,
            int? idDeposito = null,
            int? idCampania = null,
            TipoMovimientoStockEnum? tipo = null);

        Task<OperationResult<MovimientoStock>> RegistrarAjusteAsync(
            int idProducto,
            int? idDeposito,
            decimal cantidad,
            string? observacion);

        Task<OperationResult<List<MovimientoStock>>> RegistrarTransferenciaAsync(
            int idProducto,
            int idDepositoOrigen,
            int idDepositoDestino,
            decimal cantidad,
            string? observacion);

        Task<OperationResult<MovimientoStock>> RegistrarEntradaCompraAsync(
            CompraProducto compra,
            CompraProductoDetalle detalle);

        Task<OperationResult<MovimientoStock>> RegistrarReversionCompraAsync(
            CompraProducto compra,
            CompraProductoDetalle detalle,
            DateOnly fecha);

        Task<OperationResult> ValidarConsumoLaborAsync(ILabor labor);

        Task<OperationResult> SincronizarConsumoLaborAsync(ILabor labor);

        Task<OperationResult> RevertirConsumoLaborAsync(int idLabor, int idTipoActividad);
    }
}
