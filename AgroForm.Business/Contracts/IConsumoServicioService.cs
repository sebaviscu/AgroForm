using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IConsumoServicioService : IServiceBase<ConsumoServicio>
    {
        Task<OperationResult<ConsumoResumenDto>> ObtenerConsumoAsync(string servicio, DateTime? fecha = null);
        Task<OperationResult<EstadoConsumoPresupuestoDto>> ObtenerEstadoPresupuestoAsync(
            string servicio,
            DateTime? fecha = null,
            CancellationToken cancellationToken = default);
        Task<OperationResult<ConsumoServicio>> RegistrarAsync(
            string servicio,
            int cantidad,
            long tokensEntrada = 0,
            long tokensSalida = 0,
            decimal costoEstimadoUsd = 0,
            DateTime? fecha = null);
    }
}
