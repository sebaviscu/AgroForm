using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface ISuscripcionPushService : IServiceBase<SuscripcionPush>
    {
        Task<OperationResult<string>> ObtenerVapidPublicKeyAsync(CancellationToken cancellationToken = default);
        Task<OperationResult<SuscripcionPushDto>> SuscribirAsync(SuscribirPushRequest? request, string? userAgent = null, CancellationToken cancellationToken = default);
        Task<OperationResult> DesuscribirAsync(DesuscribirPushRequest? request, CancellationToken cancellationToken = default);
        Task<OperationResult<List<SuscripcionPushDto>>> ListarAsync(CancellationToken cancellationToken = default);
    }
}
