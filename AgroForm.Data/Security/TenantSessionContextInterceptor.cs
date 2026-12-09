using System.Data.Common;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AgroForm.Data.Security
{
    /// <summary>
    /// Propaga el tenant activo a SQL Server mediante SESSION_CONTEXT para que
    /// las políticas de Row-Level Security (ver Script SQL/rls_multitenancy.sql)
    /// puedan aplicarse como segunda capa de aislamiento.
    ///
    /// El contexto se reescribe en cada apertura de conexión porque el pool de
    /// conexiones reutiliza sesiones entre requests. Sin scope activo se deja
    /// el contexto en NULL, de modo que RLS no devuelve filas (fail-closed).
    /// </summary>
    public sealed class TenantSessionContextInterceptor : DbConnectionInterceptor
    {
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly string? _systemConnectionString;

        public TenantSessionContextInterceptor(
            ITenantScopeAccessor tenantAccessor,
            string? systemConnectionString = null)
        {
            _tenantAccessor = tenantAccessor ?? throw new ArgumentNullException(nameof(tenantAccessor));
            _systemConnectionString = systemConnectionString;
        }

        public override InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result)
        {
            AplicarConexionDeSistema(connection);
            return base.ConnectionOpening(connection, eventData, result);
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            AplicarConexionDeSistema(connection);
            return base.ConnectionOpeningAsync(connection, eventData, result, cancellationToken);
        }

        private void AplicarConexionDeSistema(DbConnection connection)
        {
            if (string.IsNullOrWhiteSpace(_systemConnectionString))
                return;

            if (_tenantAccessor.Current?.EsScopeSistema != true)
                return;

            if (!string.Equals(connection.ConnectionString, _systemConnectionString, StringComparison.Ordinal))
            {
                // DbConnection permite cambiar la cadena antes de abrir. El
                // login de sistema es el único miembro de agroform_system_role.
                connection.ConnectionString = _systemConnectionString;
            }
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            AplicarSessionContext(connection);
            base.ConnectionOpened(connection, eventData);
        }

        public override Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            AplicarSessionContext(connection);
            return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
        }

        private void AplicarSessionContext(DbConnection connection)
        {
            var scope = _tenantAccessor.Current;

            using var command = connection.CreateCommand();
            command.CommandText = @"
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = @EsSistema, @read_only = 0;";

            var idLicencia = command.CreateParameter();
            idLicencia.ParameterName = "@IdLicencia";
            idLicencia.Value = (object?)scope?.IdLicencia ?? DBNull.Value;
            command.Parameters.Add(idLicencia);

            var esSistema = command.CreateParameter();
            esSistema.ParameterName = "@EsSistema";
            esSistema.Value = scope?.EsScopeSistema == true ? 1 : 0;
            command.Parameters.Add(esSistema);

            command.ExecuteNonQuery();
        }
    }
}
