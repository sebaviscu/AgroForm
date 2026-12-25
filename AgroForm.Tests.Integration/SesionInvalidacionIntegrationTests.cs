using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Data.Security;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Integration;

/// <summary>
/// Verifica contra SQL real (login de aplicación + RLS) que la invalidación
/// por licencia resuelve los usuarios en un scope de sistema acotado y sólo
/// remueve las claves de cache de esa licencia.
/// </summary>
[Collection("SqlServer")]
public sealed class SesionInvalidacionIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public SesionInvalidacionIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    [Fact]
    public async Task InvalidarLicenciaAsync_ConRlsApp_ResuelveUsuariosEnSystemScopeYSoloInvalidaEsaLicencia()
    {
        var accessor = new TenantScopeAccessor();
        await using var context = CrearContexto(accessor);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new SesionInvalidacionService(
            new UnitOfWork(context),
            accessor,
            cache,
            NullLogger<SesionInvalidacionService>.Instance);

        // Seed del fixture: usuario 1 (licencia 1), usuario 2 (licencia 2),
        // usuario 3 (SuperAdmin global).
        cache.Set(UtilidadService.ObtenerClaveCacheSesion(1), "a");
        cache.Set(UtilidadService.ObtenerClaveCacheSesion(2), "b");
        cache.Set(UtilidadService.ObtenerClaveCacheSesion(3), "c");

        await service.InvalidarLicenciaAsync(1);

        Assert.False(cache.TryGetValue(UtilidadService.ObtenerClaveCacheSesion(1), out _));
        Assert.True(cache.TryGetValue(UtilidadService.ObtenerClaveCacheSesion(2), out _));
        Assert.True(cache.TryGetValue(UtilidadService.ObtenerClaveCacheSesion(3), out _));
        Assert.Null(accessor.Current);
    }
}
