using System.Threading;
using System.Threading.Tasks;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Evaluación en el tiempo del ciclo de vida de suscripciones (gracia, mora
    /// y vencimiento). Se ejecuta por job y también de forma perezosa al
    /// validar la sesión/login.
    /// </summary>
    public interface ISuscripcionVigenciaService
    {
        Task<int> EvaluarVencimientosAsync(CancellationToken cancellationToken = default);
        Task<bool> EvaluarLicenciaAsync(int idLicencia, CancellationToken cancellationToken = default);
    }
}
