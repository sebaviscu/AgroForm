using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Regla de arranque de la guardia de aislamiento SQL/RLS. Falla cerrado en
    /// Production/Staging; el bypass sólo se acepta de forma explícita en
    /// Development/Testing (y siempre deja log Critical).
    /// </summary>
    public static class SqlTenantIsolationStartupPolicy
    {
        public const string SkipSqlGuardConfigKey = "Tenancy:SkipSqlGuard";
        public const string EnforceSqlGuardConfigKey = "Tenancy:EnforceSqlGuard";

        public static bool EsBypassSolicitado(IConfiguration configuration)
        {
            if (configuration.GetValue<bool?>(SkipSqlGuardConfigKey) == true)
                return true;

            return configuration.GetValue<bool?>(EnforceSqlGuardConfigKey) == false;
        }

        public static bool PermiteBypass(IHostEnvironment environment)
            => environment.IsDevelopment() || environment.IsEnvironment("Testing");

        public static async Task ValidarAsync(
            IConfiguration configuration,
            IHostEnvironment environment,
            SqlTenantIsolationGuard guard,
            ILogger logger,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            ArgumentNullException.ThrowIfNull(environment);
            ArgumentNullException.ThrowIfNull(guard);
            ArgumentNullException.ThrowIfNull(logger);

            var bypassSolicitado = EsBypassSolicitado(configuration);

            if (bypassSolicitado && PermiteBypass(environment))
            {
                logger.LogCritical(
                    "Se omite la validación de aislamiento SQL/RLS en el entorno {Environment} por configuración explícita (Tenancy:SkipSqlGuard o Tenancy:EnforceSqlGuard). No usar en producción.",
                    environment.EnvironmentName);
                return;
            }

            if (bypassSolicitado)
            {
                logger.LogCritical(
                    "Se solicitó omitir la validación de aislamiento SQL/RLS en el entorno {Environment}, pero el bypass sólo se permite en Development/Testing; se ejecuta la validación obligatoria.",
                    environment.EnvironmentName);
            }

            var resultado = await guard.CheckAsync(cancellationToken).ConfigureAwait(false);
            if (resultado.Success)
                return;

            throw new InvalidOperationException(
                $"La validación de aislamiento SQL/RLS falló ({resultado.ErrorCode}): {resultado.Message} " +
                "La aplicación no puede iniciar con una configuración que anule RLS. " +
                "En Development/Testing el bypass sólo puede habilitarse explícitamente con Tenancy:SkipSqlGuard=true.");
        }
    }
}
