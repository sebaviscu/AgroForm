using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Foto opcional por operación de campo (labor o gasto), aislada por
    /// licencia. Una única foto por operación; un nuevo envío reemplaza la
    /// existente.
    /// </summary>
    public interface IAdjuntoOperacionService : IServiceBase<AdjuntoOperacion>
    {
        Task<OperationResult<AdjuntoOperacionDto>> SubirAsync(
            string tipo,
            int idEntidad,
            string nombreArchivo,
            string contentType,
            Stream contenido,
            long tamanoBytes,
            CancellationToken ct = default);

        Task<OperationResult<AdjuntoOperacionDto?>> ObtenerPorOperacionAsync(
            string tipo,
            int idEntidad,
            CancellationToken ct = default);

        Task<OperationResult<AdjuntoOperacionDescargaDto>> DescargarAsync(
            int id,
            CancellationToken ct = default);

        Task<OperationResult> EliminarAsync(int id, CancellationToken ct = default);
    }
}
