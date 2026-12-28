using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Adjuntos binarios (croquis, remito, foto u otro) de una orden de
    /// trabajo, aislados por licencia y validados por tamaño, formato y magic
    /// bytes antes de persistir.
    /// </summary>
    public interface IOrdenTrabajoAdjuntoService : IServiceBase<AdjuntoOrdenTrabajo>
    {
        Task<OperationResult<OrdenTrabajoAdjuntoDto>> SubirAsync(
            int idOrdenTrabajo,
            string tipo,
            string nombreArchivo,
            string contentType,
            Stream contenido,
            long tamanoBytes,
            CancellationToken ct = default);

        Task<OperationResult<List<OrdenTrabajoAdjuntoDto>>> ListarAsync(
            int idOrdenTrabajo,
            CancellationToken ct = default);

        Task<OperationResult<OrdenTrabajoAdjuntoDescargaDto>> DescargarAsync(
            int idAdjunto,
            CancellationToken ct = default);

        Task<OperationResult> EliminarAsync(
            int idAdjunto,
            CancellationToken ct = default);
    }
}
