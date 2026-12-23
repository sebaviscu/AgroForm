using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Portal público de solo lectura con token opaco (256 bits, hash SHA-256 en
    /// base), expiración y revocación. El token plano se devuelve solo al crearlo.
    /// </summary>
    public interface IPortalPublicoService
    {
        Task<OperationResult<CrearEnlacePortalDto>> CrearAsync(
            int idCampania,
            int? idCampo,
            int? diasVigencia,
            string? urlBase = null);

        Task<OperationResult<List<EnlacePortalItemDto>>> ListarAsync(int? idCampania = null);

        Task<OperationResult> RevocarAsync(int id);

        Task<OperationResult<PortalPublicoDto>> ObtenerPublicoAsync(string? token);

        Task<OperationResult<byte[]>> ObtenerPdfAsync(string? token);
    }
}
