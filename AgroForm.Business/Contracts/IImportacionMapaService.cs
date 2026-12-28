using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface IImportacionMapaService
    {
        int MaxBytes { get; }
        int MaxFilas { get; }

        /// <summary>
        /// Procesa un CSV de rindes por lote y guarda la importación y sus
        /// resúmenes en la campaña activa del usuario.
        /// </summary>
        Task<OperationResult<ImportacionMapaResumenDto>> ProcesarCsvAsync(
            string nombreArchivo,
            byte[] contenido,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Procesa un mapa de rindes detectando el formato por extensión y
        /// magic bytes: CSV, ISOXML/XML o ZIP con Shapefile (.shp + .dbf) o
        /// TASKDATA.XML. Guarda la importación y sus resúmenes en la campaña
        /// activa del usuario en una única transacción.
        /// </summary>
        Task<OperationResult<ImportacionMapaResumenDto>> ProcesarAsync(
            string nombreArchivo,
            byte[] contenido,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Lista las importaciones de mapas de la licencia activa. Si no se
        /// indica campaña, usa la campaña activa cuando existe.
        /// </summary>
        Task<OperationResult<List<ImportacionMapaDto>>> ListarAsync(
            int? idCampania = null,
            CancellationToken cancellationToken = default);

        Task<OperationResult<ImportacionMapaDto>> ObtenerAsync(
            int id,
            CancellationToken cancellationToken = default);
    }
}
