using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Integration;

/// <summary>
/// Verifica contra SQL real que las escrituras SuperAdmin de Licencias usan el
/// login de sistema (la app sólo tiene SELECT sobre dbo.Licencias por T2.4).
/// </summary>
[Collection("SqlServer")]
public sealed class LicenciaServiceIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public LicenciaServiceIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearSuperAdmin()
    {
        var user = new Mock<IUserContext>();
        user.SetupGet(u => u.IsSuperAdmin).Returns(true);
        user.SetupGet(u => u.UserName).Returns("test-integracion");
        user.SetupGet(u => u.IdUsuario).Returns(1);
        user.SetupGet(u => u.IsAuthenticated).Returns(true);
        return user.Object;
    }

    private static async Task EliminarPorRazonSocialAsync(string connectionString, string razonSocial)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0; DELETE FROM dbo.Licencias WHERE RazonSocial = @Razon;";
        command.Parameters.AddWithValue("@Razon", razonSocial);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task LicenciaService_SuperAdmin_ConLoginAppRestringido_CreaActualizaYBorraConSystemScope()
    {
        var razon = "IT Licencia " + Guid.NewGuid().ToString("N")[..8];
        var accessor = new TenantScopeAccessor();

        try
        {
            await using var context = CrearContexto(accessor);
            var service = new LicenciaService(
                new UnitOfWork(context),
                NullLogger<ServiceBase<Licencia>>.Instance,
                CrearSuperAdmin(),
                accessor);

            var creada = await service.CreateAsync(new Licencia { RazonSocial = razon, Activo = true });
            Assert.True(creada.Success, creada.ErrorMessage);
            var id = creada.Data!.Id;
            Assert.True(id > 0);

            var actualizada = await service.UpdateAsync(new Licencia
            {
                Id = id,
                RazonSocial = razon + " actualizada",
                Activo = true
            });
            Assert.True(actualizada.Success, actualizada.ErrorMessage);
            Assert.Equal(razon + " actualizada", actualizada.Data!.RazonSocial);

            var eliminada = await service.DeleteAsync(id);
            Assert.True(eliminada.Success, eliminada.ErrorMessage);
        }
        finally
        {
            await EliminarPorRazonSocialAsync(_fixture.AdminConnectionString, razon);
            await EliminarPorRazonSocialAsync(_fixture.AdminConnectionString, razon + " actualizada");
        }
    }
}
