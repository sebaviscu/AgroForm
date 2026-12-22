using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface IImportacionService
    {
        int MaxBytes { get; }
        int MaxFilas { get; }

        Task<OperationResult<ImportacionPreviewDto>> PrevisualizarAsync(
            string nombreArchivo,
            byte[] contenido,
            string? campoPorDefecto = null,
            CancellationToken cancellationToken = default);

        Task<OperationResult<ImportacionResumenDto>> ConfirmarAsync(
            string nombreArchivo,
            byte[] contenido,
            string? campoPorDefecto = null,
            CancellationToken cancellationToken = default);
    }
}
