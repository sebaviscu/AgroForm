using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Devuelve el caché acotado de operaciones recientes (labores y gastos)
    /// de la licencia y campaña activas para editar/eliminar desde la PWA.
    /// </summary>
    public interface IOfflineRecentService
    {
        Task<OperationResult<List<OperacionRecienteOfflineDto>>> ObtenerRecientesAsync(
            int idCampania,
            CancellationToken ct = default);
    }
}
