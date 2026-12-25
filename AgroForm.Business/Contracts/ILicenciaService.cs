using AgroForm.Model;
using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public interface ILicenciaService : IServiceBase<Licencia>
    {
        Task<OperationResult> CreatePagarLicencia(PagoLicencia pagoLicencia);
        Task<OperationResult> DeletePagoLicencia(int idPagoLicencia);
        Task<OperationResult<Licencia>> CreateLicenseWithAdminAsync(Licencia licencia, string adminName, string adminEmail, string adminPassword);

        /// <summary>
        /// Lectura acotada para login y revalidación de sesión: no usa claims de
        /// IUserContext, exige un scope explícito de la licencia solicitada y
        /// nunca devuelve una licencia distinta.
        /// </summary>
        Task<OperationResult<Licencia>> ObtenerParaLoginAsync(int idLicencia);
    }
}
