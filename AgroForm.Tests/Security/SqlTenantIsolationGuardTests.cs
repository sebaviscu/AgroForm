using System.Diagnostics;
using AgroForm.Web.Utilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class SqlTenantIsolationGuardTests
    {
        private const string AppLogin = "app_guard_test";
        private const string SystemLogin = "sys_guard_test";
        private const string AppPassword = "ClaveAppFalsa_123!";
        private const string SystemPassword = "ClaveSysFalsa_456!";

        private static string AppConnectionString =>
            $"Server=127.0.0.1,1433;Database=AgroFormTest;User Id={AppLogin};Password={AppPassword};TrustServerCertificate=True;Encrypt=False";

        private static string SystemConnectionString =>
            $"Server=127.0.0.1,1433;Database=AgroFormTest;User Id={SystemLogin};Password={SystemPassword};TrustServerCertificate=True;Encrypt=False";

        private static IConfiguration CrearConfig(
            string? sql = null,
            string? sqlSystem = null,
            string? appRole = null,
            string? systemRole = null,
            bool? skipSqlGuard = null,
            bool? enforceSqlGuard = null)
        {
            var valores = new Dictionary<string, string?>
            {
                ["ConnectionStrings:SQL"] = sql ?? AppConnectionString,
                ["ConnectionStrings:SQLSystem"] = sqlSystem ?? SystemConnectionString
            };

            if (appRole != null)
                valores["Tenancy:AppRole"] = appRole;
            if (systemRole != null)
                valores["Tenancy:SystemRole"] = systemRole;
            if (skipSqlGuard.HasValue)
                valores["Tenancy:SkipSqlGuard"] = skipSqlGuard.Value.ToString();
            if (enforceSqlGuard.HasValue)
                valores["Tenancy:EnforceSqlGuard"] = enforceSqlGuard.Value.ToString();

            return new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        }

        private static SqlTenantIsolationProbeSnapshot SnapshotValido() => new()
        {
            AppRoleMember = true,
            AppDbOwnerMember = false,
            AppSystemRoleMember = false,
            AppSysadmin = false,
            AppDatabaseOwner = false,
            TenantPolicyExists = true,
            TenantPolicyEnabled = true,
            PolicyMetadataVisible = true,
            RlsFilteringActive = true,
            SystemRoleMember = true
        };

        private static SqlTenantIsolationGuard CrearGuard(
            IConfiguration config,
            ISqlTenantIsolationProbe probe,
            ILogger<SqlTenantIsolationGuard>? logger = null)
            => new(config, probe, logger ?? NullLogger<SqlTenantIsolationGuard>.Instance);

        private static IHostEnvironment CrearEntorno(string environmentName)
        {
            var environment = new Mock<IHostEnvironment>();
            environment.SetupGet(e => e.EnvironmentName).Returns(environmentName);
            return environment.Object;
        }

        // ============================================================
        // Guardia de aislamiento SQL/RLS
        // ============================================================

        [Fact]
        public async Task CheckAsync_ConRolAppValidoYPolicyHabilitada_DevuelveSuccess()
        {
            var probe = new ProbeFalso(SnapshotValido());
            var guard = CrearGuard(CrearConfig(), probe);

            var result = await guard.CheckAsync();

            Assert.True(result.Success);
            Assert.Null(result.ErrorCode);
            Assert.Equal(SqlTenantIsolationGuard.DefaultAppRole, probe.UltimoAppRole);
            Assert.Equal(SqlTenantIsolationGuard.DefaultSystemRole, probe.UltimoSystemRole);
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemPassword, result.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task CheckAsync_UsaRolesConfiguradosEnTenancy()
        {
            var probe = new ProbeFalso(SnapshotValido());
            var guard = CrearGuard(
                CrearConfig(appRole: "rol_app_custom", systemRole: "rol_sys_custom"),
                probe);

            var result = await guard.CheckAsync();

            Assert.True(result.Success);
            Assert.Equal("rol_app_custom", probe.UltimoAppRole);
            Assert.Equal("rol_sys_custom", probe.UltimoSystemRole);
        }

        public static IEnumerable<object[]> CasosDePrivilegiosQueEvadenRls()
        {
            yield return new object[] { SnapshotValido() with { AppDbOwnerMember = true }, "APP_DB_OWNER" };
            yield return new object[] { SnapshotValido() with { AppSystemRoleMember = true }, "APP_SYSTEM_ROLE" };
            yield return new object[] { SnapshotValido() with { AppDatabaseOwner = true }, "APP_DATABASE_OWNER" };
            yield return new object[] { SnapshotValido() with { AppSysadmin = true }, "APP_SYSADMIN" };
        }

        [Theory]
        [MemberData(nameof(CasosDePrivilegiosQueEvadenRls))]
        public async Task CheckAsync_AppConPrivilegiosQueEvadenRls_DevuelveFallo(
            SqlTenantIsolationProbeSnapshot snapshot,
            string codigoEsperado)
        {
            var guard = CrearGuard(CrearConfig(), new ProbeFalso(snapshot));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal(codigoEsperado, result.ErrorCode);
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemPassword, result.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task CheckAsync_AppSinRolDeAplicacion_DevuelveFallo()
        {
            var guard = CrearGuard(
                CrearConfig(),
                new ProbeFalso(SnapshotValido() with { AppRoleMember = false }));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("APP_ROLE_MISSING", result.ErrorCode);
        }

        [Fact]
        public async Task CheckAsync_TenantPolicyAusente_DevuelveFallo()
        {
            var guard = CrearGuard(
                CrearConfig(),
                new ProbeFalso(SnapshotValido() with { TenantPolicyExists = false, TenantPolicyEnabled = false }));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("TENANT_POLICY_MISSING", result.ErrorCode);
        }

        [Fact]
        public async Task CheckAsync_TenantPolicyDeshabilitada_DevuelveFallo()
        {
            var guard = CrearGuard(
                CrearConfig(),
                new ProbeFalso(SnapshotValido() with { TenantPolicyEnabled = false }));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("TENANT_POLICY_DISABLED", result.ErrorCode);
        }

        [Fact]
        public async Task CheckAsync_MetadataOcultaYRlsFiltrando_DevuelveSuccess()
        {
            var snapshot = SnapshotValido() with
            {
                TenantPolicyExists = false,
                TenantPolicyEnabled = false,
                PolicyMetadataVisible = false,
                RlsFilteringActive = true
            };
            var guard = CrearGuard(CrearConfig(), new ProbeFalso(snapshot));

            var result = await guard.CheckAsync();

            Assert.True(result.Success);
        }

        [Fact]
        public async Task CheckAsync_MetadataOcultaYRlsSinFiltrar_DevuelveFallo()
        {
            var snapshot = SnapshotValido() with
            {
                TenantPolicyExists = false,
                TenantPolicyEnabled = false,
                PolicyMetadataVisible = false,
                RlsFilteringActive = false
            };
            var guard = CrearGuard(CrearConfig(), new ProbeFalso(snapshot));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("TENANT_POLICY_DISABLED", result.ErrorCode);
        }

        [Fact]
        public async Task CheckAsync_MetadataOcultaYTablaVaciaNoVerificable_DevuelveFallo()
        {
            // Metadata oculta (política anterior) y dbo.Campos vacía: el probe
            // no puede confirmar el filtrado, así que falla cerrado.
            var snapshot = SnapshotValido() with
            {
                TenantPolicyExists = false,
                TenantPolicyEnabled = false,
                PolicyMetadataVisible = false,
                RlsFilteringActive = false
            };
            var guard = CrearGuard(CrearConfig(), new ProbeFalso(snapshot));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("TENANT_POLICY_DISABLED", result.ErrorCode);
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task CheckAsync_SystemSinRolDeSistema_DevuelveFallo()
        {
            var guard = CrearGuard(
                CrearConfig(),
                new ProbeFalso(SnapshotValido() with { SystemRoleMember = false }));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("SYSTEM_ROLE_MISSING", result.ErrorCode);
        }

        [Fact]
        public async Task CheckAsync_SystemIgualAApp_DevuelveFalloYNoConsultaSql()
        {
            var probe = new ProbeFalso(SnapshotValido());
            var guard = CrearGuard(CrearConfig(sqlSystem: AppConnectionString), probe);

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("SYSTEM_SAME_AS_APP", result.ErrorCode);
            Assert.Equal(0, probe.Llamadas);
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task CheckAsync_SystemEquivalenteAAppConOtroOrden_DevuelveFallo()
        {
            var equivalente = $"Server=127.0.0.1,1433;Database=AgroFormTest;User Id={AppLogin};Password={AppPassword};Encrypt=False;TrustServerCertificate=True";
            var probe = new ProbeFalso(SnapshotValido());
            var guard = CrearGuard(CrearConfig(sqlSystem: equivalente), probe);

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("SYSTEM_SAME_AS_APP", result.ErrorCode);
            Assert.Equal(0, probe.Llamadas);
        }

        [Fact]
        public async Task CheckAsync_SinSQLSystem_DevuelveFallo()
        {
            var guard = CrearGuard(CrearConfig(sqlSystem: ""), new ProbeFalso(SnapshotValido()));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("SQLSYSTEM_NOT_CONFIGURED", result.ErrorCode);
        }

        [Fact]
        public async Task CheckAsync_ConnectionStringMalformada_DevuelveFalloControlado()
        {
            var probe = new ProbeFalso(SnapshotValido());
            var guard = CrearGuard(CrearConfig(sql: "esto-no-es-una-cadena"), probe);

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("SQL_CONNECTION_INVALID", result.ErrorCode);
            Assert.Equal(0, probe.Llamadas);
        }

        [Fact]
        public async Task CheckAsync_TimeoutDeProbe_DevuelveFalloControlado()
        {
            var guard = CrearGuard(
                CrearConfig(),
                new ProbeFalso(() => throw new OperationCanceledException("timeout simulado")));

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("TIMEOUT", result.ErrorCode);
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task CheckAsync_ErrorDeConexion_NoExponeCredencialesNiEnResultadoNiEnLogs()
        {
            var logger = new LoggerLista<SqlTenantIsolationGuard>();
            var probe = new ProbeFalso(() => throw new InvalidOperationException(
                $"fallo de conexión con {AppConnectionString} y {SystemConnectionString}"));
            var guard = CrearGuard(CrearConfig(), probe, logger);

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("GUARD_ERROR", result.ErrorCode);
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemPassword, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(AppLogin, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemLogin, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("127.0.0.1", result.Message, StringComparison.Ordinal);

            Assert.All(logger.Entradas, entrada =>
            {
                Assert.DoesNotContain(AppPassword, entrada.Mensaje, StringComparison.Ordinal);
                Assert.DoesNotContain(SystemPassword, entrada.Mensaje, StringComparison.Ordinal);
                Assert.Null(entrada.Excepcion);
            });
        }

        [Fact]
        public async Task CheckAsync_ProbeQueRespetaCancellationTokenPeroDemoraMasQueTimeout_DevuelveTimeoutAcotado()
        {
            var probe = new ProbeLento();
            var guard = CrearGuard(CrearConfig(), probe);
            var sw = Stopwatch.StartNew();

            var result = await guard.CheckAsync();

            sw.Stop();
            Assert.False(result.Success);
            Assert.Equal("TIMEOUT", result.ErrorCode);
            Assert.True(SqlTenantIsolationGuard.OverallTimeoutSeconds <= 5,
                "El timeout overall de la guardia no debe superar 5 segundos.");
            Assert.NotNull(probe.CanceladoDespuesDe);
            Assert.True(sw.Elapsed >= TimeSpan.FromSeconds(4),
                $"La guardia devolvió TIMEOUT demasiado rápido ({sw.Elapsed}); debe esperar el timeout configurado.");
            // Tope holgado para absorber carga de CPU/scheduler en CI: el probe
            // demora 30 s, así que superar 15 s delataría que no se respetó el
            // timeout overall de ~5 s.
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15),
                $"La guardia tardó {sw.Elapsed}; debe respetar el timeout overall de ~5 s.");
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemPassword, result.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task CheckAsync_ConexionInaccesibleConProbeReal_DevuelveFalloDentroDelTimeoutSinCredenciales()
        {
            var sql = $"Server=127.0.0.1,1;Database=master;User Id={AppLogin};Password={AppPassword};TrustServerCertificate=True;Encrypt=False;Connect Timeout=30";
            var sqlSystem = $"Server=127.0.0.1,2;Database=master;User Id={SystemLogin};Password={SystemPassword};TrustServerCertificate=True;Encrypt=False;Connect Timeout=30";
            var guard = new SqlTenantIsolationGuard(
                CrearConfig(sql: sql, sqlSystem: sqlSystem),
                new SqlClientTenantIsolationProbe());
            var sw = Stopwatch.StartNew();

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(6),
                $"La guardia tardó {sw.Elapsed}; debe respetar el timeout acotado.");
            Assert.DoesNotContain(AppPassword, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemPassword, result.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("127.0.0.1", result.Message, StringComparison.Ordinal);
        }

        // ============================================================
        // Health check
        // ============================================================

        [Fact]
        public async Task HealthCheck_GuardiaOk_DevuelveHealthySinCredenciales()
        {
            var guard = CrearGuard(CrearConfig(), new ProbeFalso(SnapshotValido()));
            var check = new SqlTenantSecurityHealthCheck(guard);

            var result = await check.CheckHealthAsync(new HealthCheckContext());

            Assert.Equal(HealthStatus.Healthy, result.Status);
            Assert.DoesNotContain(AppPassword, result.Description ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemPassword, result.Description ?? string.Empty, StringComparison.Ordinal);
        }

        [Fact]
        public async Task HealthCheck_GuardiaFallida_DevuelveUnhealthySinCredenciales()
        {
            var guard = CrearGuard(
                CrearConfig(),
                new ProbeFalso(SnapshotValido() with { TenantPolicyEnabled = false }));
            var check = new SqlTenantSecurityHealthCheck(guard);

            var result = await check.CheckHealthAsync(new HealthCheckContext());

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.Contains("TenantPolicy", result.Description ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(AppPassword, result.Description ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain(AppLogin, result.Description ?? string.Empty, StringComparison.Ordinal);
        }

        [Fact]
        public async Task HealthCheck_ErrorInesperado_DevuelveUnhealthySinExponerDetalle()
        {
            var guard = CrearGuard(
                CrearConfig(),
                new ProbeFalso(() => throw new InvalidOperationException($"boom {AppConnectionString}")));
            var check = new SqlTenantSecurityHealthCheck(guard);

            var result = await check.CheckHealthAsync(new HealthCheckContext());

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
            Assert.DoesNotContain(AppPassword, result.Description ?? string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain("127.0.0.1", result.Description ?? string.Empty, StringComparison.Ordinal);
        }

        [Fact]
        public async Task HealthCheck_SinSQLConfigurada_DevuelveUnhealthy()
        {
            var guard = CrearGuard(CrearConfig(sql: ""), new ProbeFalso(SnapshotValido()));
            var check = new SqlTenantSecurityHealthCheck(guard);

            var result = await check.CheckHealthAsync(new HealthCheckContext());

            Assert.Equal(HealthStatus.Unhealthy, result.Status);
        }

        // ============================================================
        // Política de arranque
        // ============================================================

        [Theory]
        [InlineData("Production")]
        [InlineData("Staging")]
        public async Task ValidarAsync_ProductionOStagingConGuardiaFallida_LanzaExcepcionSinCredenciales(string environmentName)
        {
            var logger = new LoggerLista<CategoriaPrueba>();
            var config = CrearConfig();
            var guard = CrearGuard(config, new ProbeFalso(SnapshotValido() with { AppDbOwnerMember = true }));

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SqlTenantIsolationStartupPolicy.ValidarAsync(
                    config, CrearEntorno(environmentName), guard, logger));

            Assert.DoesNotContain(AppPassword, ex.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemPassword, ex.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(AppLogin, ex.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(SystemLogin, ex.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("Production")]
        [InlineData("Staging")]
        public async Task ValidarAsync_ProductionOStagingConBypassExplicito_IgnoraBypassYFalla(string environmentName)
        {
            var logger = new LoggerLista<CategoriaPrueba>();
            var config = CrearConfig(skipSqlGuard: true);
            var guard = CrearGuard(config, new ProbeFalso(SnapshotValido() with { TenantPolicyEnabled = false }));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SqlTenantIsolationStartupPolicy.ValidarAsync(
                    config, CrearEntorno(environmentName), guard, logger));

            Assert.Contains(logger.Entradas, e =>
                e.Nivel == LogLevel.Critical
                && e.Mensaje.Contains("bypass", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task ValidarAsync_ProductionConEnforceSqlGuardFalse_IgnoraBypassYFalla()
        {
            var logger = new LoggerLista<CategoriaPrueba>();
            var config = CrearConfig(enforceSqlGuard: false);
            var guard = CrearGuard(config, new ProbeFalso(SnapshotValido() with { TenantPolicyEnabled = false }));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SqlTenantIsolationStartupPolicy.ValidarAsync(
                    config, CrearEntorno("Production"), guard, logger));

            Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Critical);
        }

        [Fact]
        public async Task ValidarAsync_ProductionConBypassYGuardiaOk_IgnoraBypassYEjecutaValidacion()
        {
            var logger = new LoggerLista<CategoriaPrueba>();
            var config = CrearConfig(skipSqlGuard: true);
            var probe = new ProbeFalso(SnapshotValido());
            var guard = CrearGuard(config, probe);

            await SqlTenantIsolationStartupPolicy.ValidarAsync(
                config, CrearEntorno("Production"), guard, logger);

            Assert.True(probe.Llamadas > 0);
            Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Critical);
        }

        [Theory]
        [InlineData("Development", true, null)]
        [InlineData("Testing", null, false)]
        public async Task ValidarAsync_DevelopmentOTestingConBypassExplicito_OmiteGuardiaYLogeaCritical(
            string environmentName,
            bool? skipSqlGuard,
            bool? enforceSqlGuard)
        {
            var logger = new LoggerLista<CategoriaPrueba>();
            var config = CrearConfig(skipSqlGuard: skipSqlGuard, enforceSqlGuard: enforceSqlGuard);
            var probe = new ProbeFalso(SnapshotValido() with { TenantPolicyEnabled = false });
            var guard = CrearGuard(config, probe);

            await SqlTenantIsolationStartupPolicy.ValidarAsync(
                config, CrearEntorno(environmentName), guard, logger);

            Assert.Equal(0, probe.Llamadas);
            Assert.Contains(logger.Entradas, e =>
                e.Nivel == LogLevel.Critical
                && e.Mensaje.Contains("omite", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task ValidarAsync_DevelopmentSinBypassYGuardiaFallida_LanzaExcepcion()
        {
            var logger = new LoggerLista<CategoriaPrueba>();
            var config = CrearConfig();
            var guard = CrearGuard(config, new ProbeFalso(SnapshotValido() with { AppSysadmin = true }));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                SqlTenantIsolationStartupPolicy.ValidarAsync(
                    config, CrearEntorno("Development"), guard, logger));
        }

        [Fact]
        public async Task ValidarAsync_GuardiaOk_NoLanza()
        {
            var logger = new LoggerLista<CategoriaPrueba>();
            var config = CrearConfig();
            var guard = CrearGuard(config, new ProbeFalso(SnapshotValido()));

            await SqlTenantIsolationStartupPolicy.ValidarAsync(
                config, CrearEntorno("Production"), guard, logger);

            Assert.Empty(logger.Entradas);
        }

        // ============================================================
        // Helpers
        // ============================================================

        private sealed class ProbeFalso : ISqlTenantIsolationProbe
        {
            private readonly Func<SqlTenantIsolationProbeSnapshot> _resultado;

            public int Llamadas { get; private set; }
            public string? UltimoAppRole { get; private set; }
            public string? UltimoSystemRole { get; private set; }

            public ProbeFalso(SqlTenantIsolationProbeSnapshot snapshot)
                : this(() => snapshot)
            {
            }

            public ProbeFalso(Func<SqlTenantIsolationProbeSnapshot> resultado)
            {
                _resultado = resultado;
            }

            public Task<SqlTenantIsolationProbeSnapshot> InspectAsync(
                string appConnectionString,
                string systemConnectionString,
                string appRole,
                string systemRole,
                CancellationToken cancellationToken)
            {
                Llamadas++;
                UltimoAppRole = appRole;
                UltimoSystemRole = systemRole;
                return Task.FromResult(_resultado());
            }
        }

        private sealed class ProbeLento : ISqlTenantIsolationProbe
        {
            public TimeSpan? CanceladoDespuesDe { get; private set; }

            public async Task<SqlTenantIsolationProbeSnapshot> InspectAsync(
                string appConnectionString,
                string systemConnectionString,
                string appRole,
                string systemRole,
                CancellationToken cancellationToken)
            {
                // Simula un servidor que no responde pero que respeta la
                // cancelación del token overall de la guardia.
                var sw = Stopwatch.StartNew();
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    sw.Stop();
                    CanceladoDespuesDe = sw.Elapsed;
                    throw;
                }
                return SnapshotValido();
            }
        }

        private sealed class CategoriaPrueba
        {
        }

        private sealed class LoggerLista<T> : ILogger<T>
        {
            public List<(LogLevel Nivel, string Mensaje, Exception? Excepcion)> Entradas { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
                => Entradas.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
