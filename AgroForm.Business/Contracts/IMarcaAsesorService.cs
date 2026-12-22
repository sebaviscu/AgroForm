using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IMarcaAsesorService : IServiceBase<MarcaAsesor>
    {
        Task<OperationResult<MarcaAsesorDto>> ObtenerMarcaAsync();
        Task<OperationResult<MarcaAsesorDto>> GuardarAsync(MarcaAsesorDto? dto);
        Task<OperationResult<MarcaAsesorDto>> GuardarLogoAsync(byte[]? contenido, string? contentType, string? nombreArchivo);
        Task<OperationResult<MarcaAsesorDto>> EliminarLogoAsync();
        Task<OperationResult<MarcaAsesorLogoDto>> ObtenerLogoAsync();
    }
}
