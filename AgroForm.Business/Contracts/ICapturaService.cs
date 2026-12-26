using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface ICapturaService : IServiceBase<CapturaEntrante>
    {
        Task<OperationResult<List<CapturaEntranteDto>>> ListarAsync(
            EstadoCaptura? estado = null,
            TipoMensajeCaptura? tipoMensaje = null);

        Task<OperationResult<CapturaEntranteDto>> ObtenerDetalleAsync(int id);

        Task<OperationResult<int>> ConfirmarAsync(int id);

        Task<OperationResult<CapturaEntranteDto>> EditarAsync(int id, BorradorCapturaDto? borrador);

        Task<OperationResult> CancelarAsync(int id);
    }
}
