using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IOrdenTrabajoService : IServiceBase<OrdenTrabajo>
    {
        Task<OperationResult<List<OrdenTrabajoDto>>> ListarAsync();
        Task<OperationResult<OrdenTrabajoDto>> ObtenerAsync(int id);
        Task<OperationResult<OrdenTrabajoDto>> CrearAsync(OrdenTrabajoInputDto dto);
        Task<OperationResult<OrdenTrabajoDto>> EditarAsync(OrdenTrabajoInputDto dto);
        Task<OperationResult<OrdenTrabajoDto>> EnviarAsync(int id);
        Task<OperationResult<OrdenTrabajoDto>> CancelarAsync(int id);
        Task<OperationResult<OrdenTrabajoDto>> VencerAsync(int id);

        Task<OperationResult<CrearEnlaceOrdenTrabajoDto>> CrearEnlaceAsync(
            int idOrden,
            bool permiteConfirmar,
            int? diasVigencia);
        Task<OperationResult<List<EnlaceOrdenTrabajoItemDto>>> ListarEnlacesAsync(int idOrden);
        Task<OperationResult> RevocarEnlaceAsync(int idEnlace);

        Task<OperationResult<OrdenTrabajoPublicoDto>> ObtenerPublicoAsync(string? token);
        Task<OperationResult<ConfirmarOrdenTrabajoDto>> ConfirmarAsync(
            string? token,
            ConfirmarOrdenTrabajoRequest? request);
        Task<OperationResult<string>> ExportarTrazabilidadCsvAsync();
        Task<OperationResult<byte[]>> GenerarPdfAsync(int id);
    }
}
