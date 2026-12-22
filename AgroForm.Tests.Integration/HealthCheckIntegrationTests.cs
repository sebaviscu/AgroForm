using System.Diagnostics;
using AgroForm.Web.Utilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class HealthCheckIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public HealthCheckIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task SqlConnectivityHealthCheck_ContraSqlReal_DevuelveHealthyRapido()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:SQL"] = _fixture.AppConnectionString
            })
            .Build();
        var check = new SqlConnectivityHealthCheck(configuration);
        var sw = Stopwatch.StartNew();

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.NotNull(result.Description);
        Assert.Contains("accesible", result.Description, StringComparison.OrdinalIgnoreCase);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3),
            $"El health check real tardó {sw.Elapsed}; debe ser rápido.");
    }
}
