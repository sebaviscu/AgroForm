using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Verifica la conexi�n a SQL Server con una conexi�n directa y acotada.
    /// No usa el DbContext ni su estrategia de reintentos: el health check debe
    /// responder r�pido incluso si la base est� ca�da y no debe disparar la
    /// construcci�n inicial del modelo de EF Core en el primer sondeo.
    /// </summary>
    public sealed class SqlConnectivityHealthCheck : IHealthCheck
    {
        public const int ConnectTimeoutSeconds = 3;
        public const int CommandTimeoutSeconds = 3;
        public const int OverallTimeoutSeconds = 5;

        private readonly IConfiguration _configuration;
        private readonly int _connectTimeoutSeconds;

        public SqlConnectivityHealthCheck(IConfiguration configuration)
            : this(configuration, ConnectTimeoutSeconds)
        {
        }

        public SqlConnectivityHealthCheck(IConfiguration configuration, int connectTimeoutSeconds)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _connectTimeoutSeconds = Math.Clamp(connectTimeoutSeconds, 1, ConnectTimeoutSeconds);
        }

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default)
        {
            var connectionString = _configuration.GetConnectionString("SQL");
            if (string.IsNullOrWhiteSpace(connectionString))
                return HealthCheckResult.Unhealthy("ConnectionStrings:SQL no est� configurada.");

            try
            {
                var builder = new SqlConnectionStringBuilder(connectionString)
                {
                    ConnectTimeout = _connectTimeoutSeconds,
                    // Cada sondeo abre su propia conexi�n para no dejar una
                    // conexi�n rota o con credenciales viejas en el pool.
                    Pooling = false,
                    ApplicationName = "AgroForm.HealthCheck"
                };

                using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                overallCts.CancelAfter(TimeSpan.FromSeconds(OverallTimeoutSeconds));

                await using var connection = new SqlConnection(builder.ConnectionString);
                await connection.OpenAsync(overallCts.Token);

                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT 1";
                command.CommandTimeout = CommandTimeoutSeconds;

                await command.ExecuteScalarAsync(overallCts.Token);
                return HealthCheckResult.Healthy("Base de datos accesible.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // El endpoint s�lo devuelve Healthy/Unhealthy; no exponer
                // detalles de conexi�n ni credenciales en la descripci�n.
                return HealthCheckResult.Unhealthy("No se pudo conectar con la base de datos.", ex);
            }
        }
    }
}
