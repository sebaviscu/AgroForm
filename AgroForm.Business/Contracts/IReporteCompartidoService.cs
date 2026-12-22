using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IReporteCompartidoService : IServiceBase<ReporteCompartido>
    {
        Task<OperationResult<CrearReporteCompartidoDto>> CrearAsync(int idCampania, int? diasVigencia, string? urlBase);
        Task<OperationResult<List<ReporteCompartidoItemDto>>> ListarAsync(int idCampania);
        Task<OperationResult> RevocarAsync(int id);
        Task<OperationResult<ReporteCompartidoPublicoDto>> ObtenerParaVerAsync(string? token);
        Task<OperationResult<byte[]>> ObtenerPdfAsync(string? token);
    }
}
