using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IMarcaAsesorService : IServiceBase<MarcaAsesor>
    {
        Task<OperationResult<MarcaAsesorDto>> ObtenerMarcaAsync(int? idClienteAsesor = null);
        Task<OperationResult<MarcaAsesorDto>> GuardarAsync(MarcaAsesorDto? dto, int? idClienteAsesor = null);
        Task<OperationResult<MarcaAsesorDto>> GuardarLogoAsync(byte[]? contenido, string? contentType, string? nombreArchivo, int? idClienteAsesor = null);
        Task<OperationResult<MarcaAsesorDto>> EliminarLogoAsync(int? idClienteAsesor = null);
        Task<OperationResult<MarcaAsesorLogoDto>> ObtenerLogoAsync(int? idClienteAsesor = null);
    }
}
