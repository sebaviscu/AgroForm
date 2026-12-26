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
    }
}
