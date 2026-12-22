using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Administración de API keys por licencia y validación de las claves
    /// presentadas por integraciones externas.
    /// </summary>
    public interface IApiKeyService
    {
        Task<OperationResult<ApiKeyLicenciaCreadaDto>> CrearAsync(
            int idLicencia,
            string? nombre,
            DateTime? fechaExpiracion);

        Task<OperationResult<List<ApiKeyLicenciaDto>>> ListarAsync(int idLicencia);

        Task<OperationResult> RevocarAsync(int id, string? motivo);

        Task<OperationResult<ApiKeyLicenciaCreadaDto>> RotarAsync(int id);

        Task<OperationResult<ApiKeyValidadaDto>> ValidarAsync(string? apiKey);
    }
}
