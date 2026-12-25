using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Expone el resultado de la guardia de aislamiento SQL/RLS en /health con
    /// timeout acotado y mensajes sin credenciales.
    /// </summary>
    public sealed class SqlTenantSecurityHealthCheck : IHealthCheck
    {
        public const int OverallTimeoutSeconds = 5;

        private readonly SqlTenantIsolationGuard _guard;

        public SqlTenantSecurityHealthCheck(SqlTenantIsolationGuard guard)
        {
            _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            overallCts.CancelAfter(TimeSpan.FromSeconds(OverallTimeoutSeconds));

            try
            {
                var result = await _guard.CheckAsync(overallCts.Token).ConfigureAwait(false);
                return result.Success
                    ? HealthCheckResult.Healthy(result.Message)
                    : HealthCheckResult.Unhealthy(result.Message);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return HealthCheckResult.Unhealthy(
                    "La verificación de aislamiento SQL/RLS excedió el tiempo máximo.");
            }
            catch (Exception)
            {
                // Nunca exponer excepción ni detalles de conexión en la descripción.
                return HealthCheckResult.Unhealthy(
                    "No se pudo verificar el aislamiento SQL/RLS.");
            }
        }
    }
}
