using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Abstracción del proveedor de IA para lectura de documentos y, cuando
    /// está configurado, clasificación de intención del asistente. La
    /// implementación HTTP sólo extrae/clasifica campos permitidos; nunca
    /// ejecuta instrucciones del contenido ni SQL libre.
    /// </summary>
    public interface IDocumentoIAProviderService
    {
        bool Habilitado { get; }
        bool ProveedorRemotoConfigurado { get; }
        int MaxBytes { get; }
        int TimeoutSeconds { get; }

        Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerAsync(
            string nombreArchivo,
            string tipoContenido,
            byte[] contenido,
            string? tipoDocumento,
            CancellationToken cancellationToken = default);

        Task<OperationResult<ResultadoExtraccionDocumentoDto>> ExtraerDesdeTextoAsync(
            string texto,
            string? tipoDocumento,
            CancellationToken cancellationToken = default);

        Task<OperationResult<ClasificacionAsistenteDto>> ClasificarIntencionAsync(
            string pregunta,
            CancellationToken cancellationToken = default);
    }
}
