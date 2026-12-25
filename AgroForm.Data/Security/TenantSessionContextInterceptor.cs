using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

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
    ///
    /// Dentro de un scope de sistema la conexión también cambia al login de
    /// sistema. La cadena original se restaura al terminar el scope de sistema
    /// raíz: inmediatamente si la conexión está cerrada, o al cerrarse/antes de
    /// la próxima apertura si sigue abierta (cambiar ConnectionString con la
    /// conexión abierta no está permitido). Si la conexión sigue abierta al
    /// finalizar el scope, se restablece SESSION_CONTEXT antes de cualquier
    /// consulta posterior.
    /// </summary>
    public sealed class TenantSessionContextInterceptor : DbConnectionInterceptor
    {
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly string? _systemConnectionString;
        private readonly ILogger<TenantSessionContextInterceptor>? _logger;
        private readonly object _sync = new();
        private readonly ConditionalWeakTable<DbConnection, TrackedConnectionState> _connections = new();

        public TenantSessionContextInterceptor(
            ITenantScopeAccessor tenantAccessor,
            string? systemConnectionString = null,
            ILogger<TenantSessionContextInterceptor>? logger = null)
        {
            _tenantAccessor = tenantAccessor ?? throw new ArgumentNullException(nameof(tenantAccessor));
            _systemConnectionString = systemConnectionString;
            _logger = logger;
            _tenantAccessor.SystemScopeEnded += OnSystemScopeEnded;
        }

        public override InterceptionResult ConnectionOpening(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result)
        {
            PrepararConexionAntesDeAbrir(connection, eventData?.Context);
            return base.ConnectionOpening(connection, eventData, result);
        }

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection,
            ConnectionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            PrepararConexionAntesDeAbrir(connection, eventData?.Context);
            return base.ConnectionOpeningAsync(connection, eventData, result, cancellationToken);
        }

        private void PrepararConexionAntesDeAbrir(DbConnection connection, DbContext? context)
        {
            // La cadena original se captura antes de la primera apertura: una
            // vez abierta, SqlConnection deja de exponer la contraseña.
            AsegurarCadenaOriginal(connection);

            var scope = _tenantAccessor.Current;
            if (scope?.EsScopeSistema == true && !string.IsNullOrWhiteSpace(_systemConnectionString))
            {
                AplicarConexionDeSistema(connection, context);
                return;
            }

            // Fuera de system scope (o sin cadena de sistema configurada) no
            // debe quedar una cadena de sistema pendiente de un scope anterior.
            RestaurarConexionPendiente(connection);
        }

        private void AsegurarCadenaOriginal(DbConnection connection)
        {
            lock (_sync)
            {
                var state = _connections.GetOrCreateValue(connection);
                if (string.IsNullOrEmpty(state.CadenaOriginal))
                    state.CadenaOriginal = connection.ConnectionString;
            }
        }

        private void AplicarConexionDeSistema(DbConnection connection, DbContext? context)
        {
            if (connection.State != ConnectionState.Closed)
                return;

            TrackedConnectionState state;
            lock (_sync)
            {
                state = _connections.GetOrCreateValue(connection);
            }

            if (!state.UsandoConexionSistema)
            {
                // SqlConnection.ConnectionString deja de exponer la contraseña
                // después de abrirse (PersistSecurityInfo=false). Conservar la
                // primera cadena original evita restaurar una conexión sin
                // credenciales en el segundo ciclo app→sistema→app.
                if (string.IsNullOrEmpty(state.CadenaOriginal))
                    state.CadenaOriginal = connection.ConnectionString;
                state.UsandoConexionSistema = true;
            }

            state.Contexto = context ?? state.Contexto;
            state.ScopeSistemaId = _tenantAccessor.CurrentSystemScopeId;
            state.PendienteRestaurar = false;

            if (!string.Equals(connection.ConnectionString, _systemConnectionString, StringComparison.Ordinal))
            {
                // DbConnection permite cambiar la cadena antes de abrir. El
                // login de sistema es el único miembro de agroform_system_role.
                connection.ConnectionString = _systemConnectionString;
            }
        }

        private void RestaurarConexionPendiente(DbConnection connection)
        {
            TrackedConnectionState? state;
            lock (_sync)
            {
                if (!_connections.TryGetValue(connection, out state))
                    return;
            }

            if (connection.State != ConnectionState.Closed)
                return;

            try
            {
                RestaurarCadenaOriginal(connection, state);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo restaurar la cadena de conexión original antes de abrir la conexión.");
                throw new InvalidOperationException(
                    "No se pudo restaurar la cadena de conexión de aplicación; se aborta la apertura para no usar el login de sistema fuera del scope.",
                    ex);
            }
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            var transaction = ObtenerTransaccionActual(eventData?.Context);
            AplicarSessionContext(connection, transaction);
            base.ConnectionOpened(connection, eventData);
        }

        public override Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            var transaction = ObtenerTransaccionActual(eventData?.Context);
            AplicarSessionContext(connection, transaction);
            return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
        }

        public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData)
        {
            RestaurarAlCerrar(connection);
            base.ConnectionClosed(connection, eventData);
        }

        public override Task ConnectionClosedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData)
        {
            RestaurarAlCerrar(connection);
            return base.ConnectionClosedAsync(connection, eventData);
        }

        public override void ConnectionDisposed(DbConnection connection, ConnectionEndEventData eventData)
        {
            QuitarEstado(connection);
            base.ConnectionDisposed(connection, eventData);
        }

        public override Task ConnectionDisposedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData)
        {
            QuitarEstado(connection);
            return base.ConnectionDisposedAsync(connection, eventData);
        }

        private void RestaurarAlCerrar(DbConnection connection)
        {
            TrackedConnectionState? state;
            lock (_sync)
            {
                if (!_connections.TryGetValue(connection, out state))
                    return;
            }

            // Mientras el scope de sistema siga activo la conexión puede volver
            // a abrirse con el mismo login; se restaura cuando el scope termina.
            if (!state.PendienteRestaurar)
                return;

            if (connection.State != ConnectionState.Closed)
                return;

            try
            {
                RestaurarCadenaOriginal(connection, state);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo restaurar la cadena de conexión original al cerrar la conexión.");
                throw new InvalidOperationException(
                    "No se pudo restaurar la cadena de conexión de aplicación al cerrar la conexión.",
                    ex);
            }
        }

        private void OnSystemScopeEnded(object? sender, TenantSystemScopeEndedEventArgs e)
        {
            _logger?.LogInformation(
                "Finalizó el scope de sistema {ScopeId} (motivo: {Motivo}).",
                e.ScopeId,
                string.IsNullOrWhiteSpace(e.Motivo) ? "(sin motivo)" : e.Motivo);

            var pendientes = new List<KeyValuePair<DbConnection, TrackedConnectionState>>();
            lock (_sync)
            {
                foreach (var par in _connections)
                {
                    if (par.Value.ScopeSistemaId != e.ScopeId)
                        continue;

                    par.Value.PendienteRestaurar = true;
                    par.Value.ScopeSistemaId = null;
                    pendientes.Add(par);
                }
            }

            foreach (var par in pendientes)
            {
                var connection = par.Key;
                var state = par.Value;

                if (connection.State == ConnectionState.Closed)
                {
                    try
                    {
                        RestaurarCadenaOriginal(connection, state);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(
                            ex,
                            "No se pudo restaurar la cadena de conexión original al finalizar el scope de sistema {ScopeId}.",
                            e.ScopeId);
                    }
                }
                else if (connection.State == ConnectionState.Open)
                {
                    // No se puede cambiar ConnectionString con la conexión
                    // abierta; se restaura al cerrarse. Sí se restablece el
                    // SESSION_CONTEXT para que la conexión no conserve el
                    // bypass de sistema mientras siga abierta.
                    try
                    {
                        AplicarSessionContext(connection, ObtenerTransaccionActual(state.Contexto));
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(
                            ex,
                            "No se pudo restablecer SESSION_CONTEXT al finalizar el scope de sistema {ScopeId}; se cierra la conexión para no continuar con sesión de sistema.",
                            e.ScopeId);

                        // La conexión quedó abierta con login de sistema y
                        // SESSION_CONTEXT de sistema: se descarta cerrándola.
                        // El estado pendiente hace que la próxima apertura
                        // restaure la cadena original (o falle cerrado).
                        try
                        {
                            connection.Close();
                        }
                        catch (Exception closeEx)
                        {
                            _logger?.LogWarning(
                                closeEx,
                                "No se pudo cerrar la conexión insegura al finalizar el scope de sistema {ScopeId}.",
                                e.ScopeId);
                        }
                    }
                }
            }
        }

        private static void RestaurarCadenaOriginal(DbConnection connection, TrackedConnectionState state)
        {
            if (state.CadenaOriginal != null &&
                connection.State == ConnectionState.Closed &&
                !string.Equals(connection.ConnectionString, state.CadenaOriginal, StringComparison.Ordinal))
            {
                connection.ConnectionString = state.CadenaOriginal;
            }

            state.UsandoConexionSistema = false;
            state.PendienteRestaurar = false;
            state.ScopeSistemaId = null;
        }

        private void QuitarEstado(DbConnection connection, TrackedConnectionState? expected = null)
        {
            lock (_sync)
            {
                if (expected != null &&
                    _connections.TryGetValue(connection, out var current) &&
                    !ReferenceEquals(current, expected))
                {
                    return;
                }

                _connections.Remove(connection);
            }
        }

        private static DbTransaction? ObtenerTransaccionActual(DbContext? context)
        {
            if (context == null)
                return null;

            try
            {
                return context.Database.CurrentTransaction?.GetDbTransaction();
            }
            catch
            {
                // El contexto pudo haberse liberado; la conexión se restaura
                // igualmente al cerrarse o en la próxima apertura.
                return null;
            }
        }

        private void AplicarSessionContext(DbConnection connection, DbTransaction? transaction = null)
        {
            var scope = _tenantAccessor.Current;

            using var command = connection.CreateCommand();
            command.CommandText = @"
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = @EsSistema, @read_only = 0;";

            if (transaction != null)
                command.Transaction = transaction;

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

        private sealed class TrackedConnectionState
        {
            public string? CadenaOriginal { get; set; }
            public bool UsandoConexionSistema { get; set; }
            public bool PendienteRestaurar { get; set; }
            public long? ScopeSistemaId { get; set; }
            public DbContext? Contexto { get; set; }
        }
    }
}
