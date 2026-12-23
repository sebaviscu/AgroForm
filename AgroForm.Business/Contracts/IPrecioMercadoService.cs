using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Precios de referencia de granos.ar con caché SQL (pizarra) y en memoria
    /// (histórico, dólar, FAS), atribución visible, fecha del dato y fallback al
    /// último valor cacheado ante caídas o rate limit. Nunca se llama desde el
    /// navegador: el backend centraliza las consultas.
    /// </summary>
    public interface IPrecioMercadoService
    {
        Task<OperationResult<GranosArPizarraDto>> ObtenerPizarraAsync(
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default);

        Task<OperationResult<GranosArPizarraDto>> ActualizarAsync(
            CancellationToken cancellationToken = default);

        Task<OperationResult<PrecioMercadoHistoricoDto>> ObtenerHistoricoAsync(
            int dias = 30,
            string? cultivo = null,
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default);

        Task<OperationResult<GranosArDolarDto>> ObtenerDolarAsync(
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default);

        Task<OperationResult<GranosArFasTeoricoDto>> ObtenerFasTeoricoAsync(
            bool forzarActualizacion = false,
            CancellationToken cancellationToken = default);

        Task<OperationResult<PrecioMercadoGranoItemDto>> ObtenerReferenciaAsync(
            string? cultivo,
            CancellationToken cancellationToken = default);
    }
}
