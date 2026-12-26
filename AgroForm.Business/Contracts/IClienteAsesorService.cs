using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IClienteAsesorService : IServiceBase<ClienteAsesor>
    {
        Task<OperationResult<List<ClienteAsesorDto>>> ListarAsync(bool? activo = null);
        Task<OperationResult<ClienteAsesorDto>> ObtenerAsync(int id);
        Task<OperationResult<List<CampoAsignadoDto>>> ObtenerCamposDisponiblesAsync();
        Task<OperationResult<ClienteAsesorDto>> AsignarCampoAsync(int idCliente, int idCampo);
        Task<OperationResult<ClienteAsesorDto>> QuitarCampoAsync(int idCliente, int idCampo);
    }
}
