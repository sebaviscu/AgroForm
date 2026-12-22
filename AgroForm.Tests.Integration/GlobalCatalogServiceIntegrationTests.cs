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
/// Monedas y TiposActividad son tablas globales sin RLS: el rol de app sólo
/// tiene SELECT (T2.4) y las escrituras SuperAdmin deben funcionar contra SQL
/// real mediante el login de sistema del interceptor.
/// </summary>
[Collection("SqlServer")]
public sealed class GlobalCatalogServiceIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public GlobalCatalogServiceIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static async Task ExecuteAdminAsync(string connectionString, string sql, string parametro, string valor)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0; " + sql;
        command.Parameters.AddWithValue(parametro, valor);
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task MonedaService_SuperAdmin_ConLoginAppRestringido_CreaActualizaYBorraConSystemScope()
    {
        var nombre = "IT Moneda " + Guid.NewGuid().ToString("N")[..8];
        var accessor = new TenantScopeAccessor();
        try
        {
            await using var context = CrearContexto(accessor);
            var service = new MonedaService(
                new UnitOfWork(context),
                NullLogger<ServiceBase<Moneda>>.Instance,
                CrearSuperAdmin(),
                accessor);

            var creada = await service.CreateAsync(new Moneda { Nombre = nombre, Codigo = "IT", Simbolo = "IT$" });
            Assert.True(creada.Success, creada.ErrorMessage);
            var id = creada.Data!.Id;

            var actualizada = await service.UpdateAsync(new Moneda
            {
                Id = id,
                Nombre = nombre,
                Codigo = "IT",
                Simbolo = "IT$2",
                TipoCambioReferencia = 123.45m
            });
            Assert.True(actualizada.Success, actualizada.ErrorMessage);
            Assert.Equal(123.45m, actualizada.Data!.TipoCambioReferencia);

            var eliminada = await service.DeleteAsync(id);
            Assert.True(eliminada.Success, eliminada.ErrorMessage);
        }
        finally
        {
            await ExecuteAdminAsync(
                _fixture.AdminConnectionString,
                "DELETE FROM dbo.Monedas WHERE Nombre = @Valor;",
                "@Valor",
                nombre);
        }
    }

    [Fact]
    public async Task TipoActividadService_SuperAdmin_ConLoginAppRestringido_CreaActualizaYBorraConSystemScope()
    {
        var nombre = "IT Tipo " + Guid.NewGuid().ToString("N")[..8];
        var accessor = new TenantScopeAccessor();
        try
        {
            await using var context = CrearContexto(accessor);
            var service = new TipoActividadService(
                new UnitOfWork(context),
                NullLogger<ServiceBase<TipoActividad>>.Instance,
                CrearSuperAdmin(),
                accessor);

            var creada = await service.CreateAsync(new TipoActividad
            {
                Nombre = nombre,
                Icono = "test",
                ColorIcono = "#123456"
            });
            Assert.True(creada.Success, creada.ErrorMessage);
            var id = creada.Data!.Id;

            var actualizada = await service.UpdateAsync(new TipoActividad
            {
                Id = id,
                Nombre = nombre,
                Icono = "test2",
                ColorIcono = "#654321"
            });
            Assert.True(actualizada.Success, actualizada.ErrorMessage);
            Assert.Equal("test2", actualizada.Data!.Icono);

            var eliminada = await service.DeleteAsync(id);
            Assert.True(eliminada.Success, eliminada.ErrorMessage);
        }
        finally
        {
            await ExecuteAdminAsync(
                _fixture.AdminConnectionString,
                "DELETE FROM dbo.TiposActividad WHERE Nombre = @Valor;",
                "@Valor",
                nombre);
        }
    }
}
