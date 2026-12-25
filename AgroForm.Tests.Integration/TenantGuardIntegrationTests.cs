using System.Diagnostics;
using AgroForm.Web.Utilities;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class TenantGuardIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public TenantGuardIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private IConfiguration CrearConfiguracion(
        string? sql = null,
        string? sqlSystem = null,
        string? appRole = null,
        string? systemRole = null)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:SQL"] = sql ?? _fixture.AppConnectionString,
                ["ConnectionStrings:SQLSystem"] = sqlSystem ?? _fixture.SystemConnectionString,
                ["Tenancy:AppRole"] = appRole ?? _fixture.AppRoleName,
                ["Tenancy:SystemRole"] = systemRole ?? "agroform_system_role"
            })
            .Build();
    }

    private static SqlTenantIsolationGuard CrearGuardia(IConfiguration configuracion)
        => new(configuracion, new SqlClientTenantIsolationProbe());

    [Fact]
    public async Task Probe_ConScriptRlsActual_MetadataDeTenantPolicyVisible()
    {
        var probe = new SqlClientTenantIsolationProbe();

        var snapshot = await probe.InspectAsync(
            _fixture.AppConnectionString,
            _fixture.SystemConnectionString,
            _fixture.AppRoleName,
            "agroform_system_role",
            CancellationToken.None);

        Assert.True(snapshot.PolicyMetadataVisible);
        Assert.True(snapshot.TenantPolicyExists);
        Assert.True(snapshot.TenantPolicyEnabled);
        Assert.True(snapshot.RlsFilteringActive);
    }

    [Fact]
    public async Task Guardia_SinViewDefinition_UsaFallbackConductualYFallaSiPolicyDeshabilitada()
    {
        var guardia = CrearGuardia(CrearConfiguracion());
        try
        {
            await EjecutarAdminAsync($"REVOKE VIEW DEFINITION FROM [{_fixture.AppRoleName}];");

            // Política anterior / sin grant de metadata: Campos tiene filas y la
            // app no ve ninguna sin contexto, así que el fallback aprueba.
            var ok = await guardia.CheckAsync();
            Assert.True(ok.Success, ok.Message);

            await EjecutarAdminAsync("ALTER SECURITY POLICY dbo.TenantPolicy WITH (STATE = OFF);");
            var fallo = await guardia.CheckAsync();
            Assert.False(fallo.Success);
            Assert.Equal("TENANT_POLICY_DISABLED", fallo.ErrorCode);
            AssertSinCredenciales(fallo.Message);
        }
        finally
        {
            await EjecutarAdminAsync("ALTER SECURITY POLICY dbo.TenantPolicy WITH (STATE = ON);");
            await EjecutarAdminAsync($"GRANT VIEW DEFINITION TO [{_fixture.AppRoleName}];");
        }
    }

    [Fact]
    public async Task Guardia_ConLoginsDelFixture_DevuelveSuccessRapidoYSinCredenciales()
    {
        var guardia = CrearGuardia(CrearConfiguracion());
        var sw = Stopwatch.StartNew();

        var result = await guardia.CheckAsync();

        sw.Stop();
        Assert.True(result.Success, result.Message);
        Assert.True(sw.Elapsed <= TimeSpan.FromSeconds(5),
            $"La guardia tardó {sw.Elapsed}; debe respetar el timeout acotado.");
        AssertSinCredenciales(result.Message);
    }

    [Fact]
    public async Task Guardia_ConLoginAdmin_DevuelveFallo()
    {
        var guardia = CrearGuardia(CrearConfiguracion(sql: _fixture.AdminConnectionString));

        var result = await guardia.CheckAsync();

        Assert.False(result.Success);
        AssertSinCredenciales(result.Message);
    }

    [Fact]
    public async Task Guardia_ConLoginSistemaComoApp_DevuelveFallo()
    {
        var guardia = CrearGuardia(CrearConfiguracion(
            sql: _fixture.SystemConnectionString,
            sqlSystem: _fixture.AdminConnectionString));

        var result = await guardia.CheckAsync();

        Assert.False(result.Success);
        AssertSinCredenciales(result.Message);
    }

    [Fact]
    public async Task Guardia_ConTenantPolicyDeshabilitada_DevuelveFalloYRestauraPolitica()
    {
        var guardia = CrearGuardia(CrearConfiguracion());

        try
        {
            await EjecutarAdminAsync("ALTER SECURITY POLICY dbo.TenantPolicy WITH (STATE = OFF);");

            var result = await guardia.CheckAsync();

            Assert.False(result.Success);
            Assert.Equal("TENANT_POLICY_DISABLED", result.ErrorCode);
            AssertSinCredenciales(result.Message);
        }
        finally
        {
            await EjecutarAdminAsync("ALTER SECURITY POLICY dbo.TenantPolicy WITH (STATE = ON);");
        }

        await using var admin = new SqlConnection(_fixture.AdminConnectionString);
        await admin.OpenAsync();
        await using var check = admin.CreateCommand();
        check.CommandText = """
SELECT COUNT(*) FROM sys.security_policies WHERE name = N'TenantPolicy' AND is_enabled = 1;
""";
        Assert.Equal(1L, Convert.ToInt64(await check.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Guardia_ConSQLSystemIgualASQL_DevuelveFallo()
    {
        var guardia = CrearGuardia(CrearConfiguracion(sqlSystem: _fixture.AppConnectionString));

        var result = await guardia.CheckAsync();

        Assert.False(result.Success);
        Assert.Equal("SYSTEM_SAME_AS_APP", result.ErrorCode);
        AssertSinCredenciales(result.Message);
    }

    [Fact]
    public async Task Guardia_ConRolDeSistemaAusente_DevuelveFallo()
    {
        var rolInexistente = "rol_sistema_inexistente_" + Guid.NewGuid().ToString("N")[..8];
        var guardia = CrearGuardia(CrearConfiguracion(systemRole: rolInexistente));

        var result = await guardia.CheckAsync();

        Assert.False(result.Success);
        Assert.Equal("SYSTEM_ROLE_MISSING", result.ErrorCode);
        AssertSinCredenciales(result.Message);
    }

    [Fact]
    public async Task HealthCheck_ContraSqlReal_DevuelveHealthyRapidoYSinCredenciales()
    {
        var guardia = CrearGuardia(CrearConfiguracion());
        var check = new SqlTenantSecurityHealthCheck(guardia);
        var sw = Stopwatch.StartNew();

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        sw.Stop();
        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.True(sw.Elapsed <= TimeSpan.FromSeconds(5),
            $"El health check tardó {sw.Elapsed}; debe respetar el timeout acotado.");
        AssertSinCredenciales(result.Description);
    }

    private async Task EjecutarAdminAsync(string sql)
    {
        await using var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 30;
        await command.ExecuteNonQueryAsync();
    }

    private void AssertSinCredenciales(string? texto)
    {
        var mensaje = texto ?? string.Empty;

        foreach (var cadena in new[] { _fixture.AppConnectionString, _fixture.SystemConnectionString })
        {
            var builder = new SqlConnectionStringBuilder(cadena);

            Assert.DoesNotContain(cadena, mensaje, StringComparison.Ordinal);

            if (!string.IsNullOrWhiteSpace(builder.Password))
                Assert.DoesNotContain(builder.Password, mensaje, StringComparison.Ordinal);

            if (!string.IsNullOrWhiteSpace(builder.UserID))
                Assert.DoesNotContain(builder.UserID, mensaje, StringComparison.Ordinal);
        }
    }
}
