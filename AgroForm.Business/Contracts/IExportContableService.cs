using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface IExportContableService
    {
        /// <summary>
        /// Genera el paquete contable CSV de una campaña (opcionalmente acotado
        /// a un campo o lote). Las consultas salen del scope de licencia activo.
        /// </summary>
        Task<OperationResult<ExportContableArchivoDto>> GenerarCsvAsync(
            int idCampania,
            int? idCampo = null,
            int? idLote = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Genera el mismo paquete contable en XLSX (hojas separadas por sección)
        /// desde el dataset interno compartido con el CSV.
        /// </summary>
        Task<OperationResult<ExportContableArchivoDto>> GenerarXlsxAsync(
            int idCampania,
            int? idCampo = null,
            int? idLote = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Genera un resumen PDF de la exportación contable (mismos totales y
        /// criterio de alcance que CSV/XLSX).
        /// </summary>
        Task<OperationResult<ExportContableArchivoDto>> GenerarPdfAsync(
            int idCampania,
            int? idCampo = null,
            int? idLote = null,
            CancellationToken cancellationToken = default);
    }
}
