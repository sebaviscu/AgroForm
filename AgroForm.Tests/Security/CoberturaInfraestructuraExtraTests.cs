using AgroForm.Web.Utilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Moq;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class CoberturaInfraestructuraExtraTests
    {
        private const string AppConn =
            "Server=127.0.0.1,1433;Database=AgroFormTest;User Id=app_extra;Password=ClaveAppExtra_123!;TrustServerCertificate=True;Encrypt=False";

        private const string SysConn =
            "Server=127.0.0.1,1434;Database=AgroFormTest;User Id=sys_extra;Password=ClaveSysExtra_456!;TrustServerCertificate=True;Encrypt=False";

        private static IConfiguration CrearConfig(string? sql = null, string? sqlSystem = null)
        {
            var valores = new Dictionary<string, string?>
            {
                ["ConnectionStrings:SQL"] = sql ?? AppConn,
                ["ConnectionStrings:SQLSystem"] = sqlSystem ?? SysConn
            };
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

        [Fact]
        public async Task CheckAsync_SQLSystemMalformado_DevuelveFalloControladoSinConsultarProbe()
        {
            var probe = new Mock<ISqlTenantIsolationProbe>();
            var guard = new SqlTenantIsolationGuard(CrearConfig(sqlSystem: "cadena-invalida"), probe.Object);

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("SQLSYSTEM_CONNECTION_INVALID", result.ErrorCode);
            probe.Verify(p => p.InspectAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Never());
        }

        [Fact]
        public async Task CheckAsync_CancelacionExterna_PropagaOperationCanceledException()
        {
            using var cts = new CancellationTokenSource();
            var probe = new Mock<ISqlTenantIsolationProbe>();
            probe.Setup(p => p.InspectAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(async (string _, string _, string _, string _, CancellationToken ct) =>
                {
                    await Task.Delay(Timeout.Infinite, ct);
                    return SnapshotValido();
                });
            var guard = new SqlTenantIsolationGuard(CrearConfig(), probe.Object);
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => guard.CheckAsync(cts.Token));
        }

        [Fact]
        public async Task HealthCheckSeguridad_ConCancelacionExterna_PropagaCancelacion()
        {
            using var cts = new CancellationTokenSource();
            var probe = new Mock<ISqlTenantIsolationProbe>();
            probe.Setup(p => p.InspectAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(async (string _, string _, string _, string _, CancellationToken ct) =>
                {
                    await Task.Delay(Timeout.Infinite, ct);
                    return SnapshotValido();
                });
            var guard = new SqlTenantIsolationGuard(CrearConfig(), probe.Object);
            var healthCheck = new SqlTenantSecurityHealthCheck(guard);
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => healthCheck.CheckHealthAsync(new HealthCheckContext(), cts.Token));
        }

        [Fact]
        public async Task CheckAsync_ProbeConErrorNoCancelado_DevuelveGuardError()
        {
            var probe = new Mock<ISqlTenantIsolationProbe>();
            probe.Setup(p => p.InspectAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException($"fallo {AppConn}"));
            var guard = new SqlTenantIsolationGuard(CrearConfig(), probe.Object);

            var result = await guard.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("GUARD_ERROR", result.ErrorCode);
            Assert.DoesNotContain("ClaveAppExtra_123!", result.Message, StringComparison.Ordinal);
        }
    }
}
