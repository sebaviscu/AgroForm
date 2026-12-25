using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Resultado de la validación de aislamiento SQL/RLS. El mensaje es apto
    /// para health check y arranque: nunca incluye connection strings, claves
    /// ni nombres de login.
    /// </summary>
    public sealed record SqlTenantIsolationGuardResult(
        bool Success,
        string Message,
        string? ErrorCode = null)
    {
        public static SqlTenantIsolationGuardResult SuccessResult(string message)
            => new(true, message, null);

        public static SqlTenantIsolationGuardResult Failure(string errorCode, string message)
            => new(false, message, errorCode);
    }

    /// <summary>
    /// Datos normalizados que devuelve el probe SQL para que la evaluación de
    /// las reglas de aislamiento quede separada de la ejecución contra SQL.
    /// </summary>
    public sealed record SqlTenantIsolationProbeSnapshot
    {
        public bool AppRoleMember { get; init; }
        public bool AppDbOwnerMember { get; init; }
        public bool AppSystemRoleMember { get; init; }
        public bool AppSysadmin { get; init; }
        public bool AppDatabaseOwner { get; init; }
        public bool TenantPolicyExists { get; init; }
        public bool TenantPolicyEnabled { get; init; }
        public bool PolicyMetadataVisible { get; init; }
        public bool RlsFilteringActive { get; init; }
        public bool SystemRoleMember { get; init; }
    }

    /// <summary>
    /// Ejecuta las consultas de sólo lectura contra SQL Server. Se separa de la
    /// guardia para poder testear la evaluación con resultados simulados.
    /// </summary>
    public interface ISqlTenantIsolationProbe
    {
        Task<SqlTenantIsolationProbeSnapshot> InspectAsync(
            string appConnectionString,
            string systemConnectionString,
            string appRole,
            string systemRole,
            CancellationToken cancellationToken);
    }

    /// <summary>
    /// Probe SQL directo, sin EF ni reintentos, con timeouts acotados y sin
    /// pooling para no dejar conexiones con credenciales en el pool.
    /// </summary>
    public sealed class SqlClientTenantIsolationProbe : ISqlTenantIsolationProbe
    {
        public const int ConnectTimeoutSeconds = 3;
        public const int CommandTimeoutSeconds = 3;
        public const int OverallTimeoutSeconds = 5;

        public async Task<SqlTenantIsolationProbeSnapshot> InspectAsync(
            string appConnectionString,
            string systemConnectionString,
            string appRole,
            string systemRole,
            CancellationToken cancellationToken)
        {
            using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            overallCts.CancelAfter(TimeSpan.FromSeconds(OverallTimeoutSeconds));
            var token = overallCts.Token;

            var app = await InspeccionarAppAsync(appConnectionString, appRole, systemRole, token)
                .ConfigureAwait(false);
            var system = await InspeccionarSistemaAsync(systemConnectionString, systemRole, token)
                .ConfigureAwait(false);

            // Fallback conductual (política anterior sin VIEW DEFINITION para el
            // rol de aplicación): RLS se considera verificada sólo si el login
            // de aplicación no ve filas de dbo.Campos sin contexto Y el login de
            // sistema confirma que la tabla tiene filas. Si la tabla está vacía
            // no se puede comprobar el filtrado: no se aprueba (fail-closed).
            var rlsFilteringActive = app.CamposVisiblesApp == 0 && system.CamposConFilas;

            return new SqlTenantIsolationProbeSnapshot
            {
                AppRoleMember = app.AppRoleMember,
                AppDbOwnerMember = app.AppDbOwnerMember,
                AppSystemRoleMember = app.AppSystemRoleMember,
                AppSysadmin = app.AppSysadmin,
                AppDatabaseOwner = app.AppDatabaseOwner,
                TenantPolicyExists = app.TenantPolicyExists,
                TenantPolicyEnabled = app.TenantPolicyEnabled,
                PolicyMetadataVisible = app.PolicyMetadataVisible,
                RlsFilteringActive = rlsFilteringActive,
                SystemRoleMember = system.SystemRoleMember
            };
        }

        private static async Task<AppSnapshot> InspeccionarAppAsync(
            string connectionString,
            string appRole,
            string systemRole,
            CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(
                PrepararCadena(connectionString, "AgroForm.TenantGuard.App"));
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using var command = connection.CreateCommand();
            command.CommandText = """
SELECT
    CAST(CASE WHEN COALESCE(IS_ROLEMEMBER(@AppRole), 0) = 1 THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN COALESCE(IS_ROLEMEMBER(N'db_owner'), 0) = 1 THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN COALESCE(IS_ROLEMEMBER(@SystemRole), 0) = 1 THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN COALESCE(IS_SRVROLEMEMBER(N'sysadmin'), 0) = 1 THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN EXISTS (
        SELECT 1
        FROM sys.databases
        WHERE name = DB_NAME()
          AND (
              owner_sid = SUSER_SID()
              OR SUSER_SNAME(owner_sid) = USER_NAME()
              OR SUSER_SNAME(owner_sid) = ORIGINAL_LOGIN()
              OR USER_NAME() = N'dbo'
          )
    ) THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN EXISTS (
        SELECT 1 FROM sys.security_policies WHERE name = N'TenantPolicy'
    ) THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN EXISTS (
        SELECT 1 FROM sys.security_policies WHERE name = N'TenantPolicy' AND is_enabled = 1
    ) THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'VIEW DEFINITION') = 1
                   OR HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'ALTER ANY SECURITY POLICY') = 1
                   OR COALESCE(IS_ROLEMEMBER(N'db_owner'), 0) = 1
                   OR COALESCE(IS_SRVROLEMEMBER(N'sysadmin'), 0) = 1
              THEN 1 ELSE 0 END AS BIT),
    (SELECT COUNT(*) FROM dbo.Campos);
""";
            command.CommandTimeout = CommandTimeoutSeconds;
            command.Parameters.AddWithValue("@AppRole", appRole);
            command.Parameters.AddWithValue("@SystemRole", systemRole);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("La verificación de aislamiento SQL no devolvió resultados.");

            return new AppSnapshot(
                AppRoleMember: Convert.ToBoolean(reader.GetValue(0)),
                AppDbOwnerMember: Convert.ToBoolean(reader.GetValue(1)),
                AppSystemRoleMember: Convert.ToBoolean(reader.GetValue(2)),
                AppSysadmin: Convert.ToBoolean(reader.GetValue(3)),
                AppDatabaseOwner: Convert.ToBoolean(reader.GetValue(4)),
                TenantPolicyExists: Convert.ToBoolean(reader.GetValue(5)),
                TenantPolicyEnabled: Convert.ToBoolean(reader.GetValue(6)),
                PolicyMetadataVisible: Convert.ToBoolean(reader.GetValue(7)),
                CamposVisiblesApp: Convert.ToInt32(reader.GetValue(8)));
        }

        private static async Task<SystemSnapshot> InspeccionarSistemaAsync(
            string connectionString,
            string systemRole,
            CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(
                PrepararCadena(connectionString, "AgroForm.TenantGuard.System"));
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            // Contexto de sistema en la conexión efímera del probe (Pooling=false)
            // para saber si dbo.Campos tiene filas más allá de RLS. No escribe ni
            // modifica datos.
            await using (var contexto = connection.CreateCommand())
            {
                contexto.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
""";
                contexto.CommandTimeout = CommandTimeoutSeconds;
                await contexto.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = """
SELECT
    CAST(CASE WHEN COALESCE(IS_ROLEMEMBER(@SystemRole), 0) = 1 THEN 1 ELSE 0 END AS BIT),
    CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.Campos) THEN 1 ELSE 0 END AS BIT);
""";
            command.CommandTimeout = CommandTimeoutSeconds;
            command.Parameters.AddWithValue("@SystemRole", systemRole);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("La verificación de sistema no devolvió resultados.");

            return new SystemSnapshot(
                SystemRoleMember: !reader.IsDBNull(0) && reader.GetBoolean(0),
                CamposConFilas: !reader.IsDBNull(1) && reader.GetBoolean(1));
        }

        private static string PrepararCadena(string connectionString, string applicationName)
        {
            var builder = new SqlConnectionStringBuilder(connectionString)
            {
                ConnectTimeout = ConnectTimeoutSeconds,
                Pooling = false,
                ApplicationName = applicationName
            };
            return builder.ConnectionString;
        }

        private sealed record AppSnapshot(
            bool AppRoleMember,
            bool AppDbOwnerMember,
            bool AppSystemRoleMember,
            bool AppSysadmin,
            bool AppDatabaseOwner,
            bool TenantPolicyExists,
            bool TenantPolicyEnabled,
            bool PolicyMetadataVisible,
            int CamposVisiblesApp);

        private sealed record SystemSnapshot(
            bool SystemRoleMember,
            bool CamposConFilas);
    }

    /// <summary>
    /// Guardia runtime de aislamiento SQL/RLS. Verifica que el login de
    /// ConnectionStrings:SQL use el rol de aplicación sin privilegios que
    /// evadan RLS, que dbo.TenantPolicy exista habilitada y que
    /// ConnectionStrings:SQLSystem sea distinta y use el rol de sistema.
    /// Fail-closed: cualquier error se traduce en un fallo con motivo seguro.
    /// </summary>
    public sealed class SqlTenantIsolationGuard
    {
        public const string DefaultAppRole = "agroform_app_role";
        public const string DefaultSystemRole = "agroform_system_role";
        public const string AppRoleConfigKey = "Tenancy:AppRole";
        public const string SystemRoleConfigKey = "Tenancy:SystemRole";
        public const int OverallTimeoutSeconds = SqlClientTenantIsolationProbe.OverallTimeoutSeconds;

        private readonly IConfiguration _configuration;
        private readonly ISqlTenantIsolationProbe _probe;
        private readonly ILogger<SqlTenantIsolationGuard>? _logger;

        public SqlTenantIsolationGuard(
            IConfiguration configuration,
            ISqlTenantIsolationProbe probe,
            ILogger<SqlTenantIsolationGuard>? logger = null)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
            _logger = logger;
        }

        public async Task<SqlTenantIsolationGuardResult> CheckAsync(CancellationToken cancellationToken = default)
        {
            var appRole = ObtenerRol(_configuration, AppRoleConfigKey, DefaultAppRole);
            var systemRole = ObtenerRol(_configuration, SystemRoleConfigKey, DefaultSystemRole);

            var sql = _configuration.GetConnectionString("SQL");
            if (string.IsNullOrWhiteSpace(sql))
                return Fallo("SQL_NOT_CONFIGURED", "ConnectionStrings:SQL no está configurada.");

            if (!TryParseConnectionString(sql, out var appBuilder))
                return Fallo("SQL_CONNECTION_INVALID", "ConnectionStrings:SQL no es una cadena de conexión SQL válida.");

            var sqlSystem = _configuration.GetConnectionString("SQLSystem");
            if (string.IsNullOrWhiteSpace(sqlSystem))
                return Fallo("SQLSYSTEM_NOT_CONFIGURED", "ConnectionStrings:SQLSystem no está configurada.");

            if (!TryParseConnectionString(sqlSystem, out var systemBuilder))
                return Fallo("SQLSYSTEM_CONNECTION_INVALID", "ConnectionStrings:SQLSystem no es una cadena de conexión SQL válida.");

            if (SonEquivalentes(sql.Trim(), sqlSystem.Trim(), appBuilder, systemBuilder))
                return Fallo("SYSTEM_SAME_AS_APP", "ConnectionStrings:SQLSystem debe ser distinta de ConnectionStrings:SQL.");

            using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            overallCts.CancelAfter(TimeSpan.FromSeconds(OverallTimeoutSeconds));

            try
            {
                var snapshot = await _probe
                    .InspectAsync(sql, sqlSystem, appRole, systemRole, overallCts.Token)
                    .ConfigureAwait(false);

                var result = Evaluate(snapshot, appRole, systemRole);
                if (!result.Success)
                    _logger?.LogWarning("Validación de aislamiento SQL/RLS falló: {ErrorCode}", result.ErrorCode);

                return result;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Fallo("TIMEOUT", "La verificación de aislamiento SQL/RLS excedió el tiempo máximo.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // No se registra ni devuelve el mensaje de la excepción: puede
                // contener servidor, login o detalles de la cadena de conexión.
                return Fallo("GUARD_ERROR", "No se pudo verificar el aislamiento SQL/RLS por un error de conexión o configuración.");
            }
        }

        public static SqlTenantIsolationGuardResult Evaluate(
            SqlTenantIsolationProbeSnapshot snapshot,
            string appRole,
            string systemRole)
        {
            ArgumentNullException.ThrowIfNull(snapshot);

            if (snapshot.AppDbOwnerMember)
                return SqlTenantIsolationGuardResult.Failure(
                    "APP_DB_OWNER",
                    "El login de aplicación es miembro de db_owner y evita RLS.");

            if (snapshot.AppSystemRoleMember)
                return SqlTenantIsolationGuardResult.Failure(
                    "APP_SYSTEM_ROLE",
                    $"El login de aplicación pertenece al rol de sistema {systemRole} y evita RLS.");

            if (snapshot.AppDatabaseOwner)
                return SqlTenantIsolationGuardResult.Failure(
                    "APP_DATABASE_OWNER",
                    "El login de aplicación es owner de la base y evita RLS.");

            if (snapshot.AppSysadmin)
                return SqlTenantIsolationGuardResult.Failure(
                    "APP_SYSADMIN",
                    "El login de aplicación es sysadmin y evita RLS.");

            if (!snapshot.AppRoleMember)
                return SqlTenantIsolationGuardResult.Failure(
                    "APP_ROLE_MISSING",
                    $"El login de aplicación no pertenece al rol {appRole}.");

            if (snapshot.PolicyMetadataVisible)
            {
                if (!snapshot.TenantPolicyExists)
                    return SqlTenantIsolationGuardResult.Failure(
                        "TENANT_POLICY_MISSING",
                        "La política de seguridad dbo.TenantPolicy no existe.");

                if (!snapshot.TenantPolicyEnabled)
                    return SqlTenantIsolationGuardResult.Failure(
                        "TENANT_POLICY_DISABLED",
                        "La política de seguridad dbo.TenantPolicy está deshabilitada.");
            }
            else if (!snapshot.RlsFilteringActive)
            {
                // El login de aplicación no tiene VIEW DEFINITION sobre
                // sys.security_policies (metadata oculta) y la verificación
                // conductual sobre dbo.Campos no pudo confirmar el filtrado:
                // o devolvió filas sin SESSION_CONTEXT (RLS no filtra) o la
                // tabla está vacía y no hay evidencia de RLS activa. Fail-closed.
                return SqlTenantIsolationGuardResult.Failure(
                    "TENANT_POLICY_DISABLED",
                    "La política de seguridad dbo.TenantPolicy no está activa, está deshabilitada o no se pudo verificar.");
            }

            if (!snapshot.SystemRoleMember)
                return SqlTenantIsolationGuardResult.Failure(
                    "SYSTEM_ROLE_MISSING",
                    $"El login de sistema no pertenece al rol {systemRole}.");

            return SqlTenantIsolationGuardResult.SuccessResult(
                "Aislamiento SQL/RLS verificado: rol de aplicación mínimo y TenantPolicy habilitada.");
        }

        private SqlTenantIsolationGuardResult Fallo(string errorCode, string message)
        {
            _logger?.LogWarning("Validación de aislamiento SQL/RLS falló: {ErrorCode}", errorCode);
            return SqlTenantIsolationGuardResult.Failure(errorCode, message);
        }

        private static string ObtenerRol(IConfiguration configuration, string key, string defaultValue)
        {
            var configured = configuration[key];
            return string.IsNullOrWhiteSpace(configured) ? defaultValue : configured.Trim();
        }

        private static bool TryParseConnectionString(string connectionString, out SqlConnectionStringBuilder builder)
        {
            try
            {
                builder = new SqlConnectionStringBuilder(connectionString);
                return true;
            }
            catch (Exception)
            {
                builder = null!;
                return false;
            }
        }

        private static bool SonEquivalentes(
            string appConnectionString,
            string systemConnectionString,
            SqlConnectionStringBuilder appBuilder,
            SqlConnectionStringBuilder systemBuilder)
        {
            if (string.Equals(appConnectionString, systemConnectionString, StringComparison.Ordinal))
                return true;

            return string.Equals(appBuilder.DataSource, systemBuilder.DataSource, StringComparison.OrdinalIgnoreCase)
                && string.Equals(appBuilder.InitialCatalog, systemBuilder.InitialCatalog, StringComparison.OrdinalIgnoreCase)
                && appBuilder.IntegratedSecurity == systemBuilder.IntegratedSecurity
                && string.Equals(appBuilder.UserID, systemBuilder.UserID, StringComparison.OrdinalIgnoreCase);
        }
    }
}
