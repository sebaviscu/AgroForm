using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface IDocumentoExtraidoService
    {
        bool Habilitado { get; }
        int MaxBytes { get; }
        string AcceptArchivo { get; }

        Task<OperationResult<DocumentoExtraidoDto>> SubirYProcesarAsync(
            string nombreArchivo,
            string? contentType,
            byte[] contenido,
            string? tipoDocumento,
            CancellationToken cancellationToken = default);

        Task<OperationResult<List<DocumentoExtraidoDto>>> ListarAsync(
            CancellationToken cancellationToken = default);

        Task<OperationResult<DocumentoExtraidoDto>> ObtenerAsync(
            int id,
            CancellationToken cancellationToken = default);

        Task<OperationResult<DocumentoExtraidoDto>> ProcesarAsync(
            int id,
            CancellationToken cancellationToken = default);

        Task<OperationResult<DocumentoExtraidoDto>> ReintentarAsync(
            int id,
            CancellationToken cancellationToken = default);

        Task<OperationResult<DocumentoConfirmacionDto>> ConfirmarAsync(
            int id,
            DocumentoBorradorDto borradorEditado,
            CancellationToken cancellationToken = default);

        Task<OperationResult<DocumentoExtraidoDto>> CancelarAsync(
            int id,
            CancellationToken cancellationToken = default);
    }
}
