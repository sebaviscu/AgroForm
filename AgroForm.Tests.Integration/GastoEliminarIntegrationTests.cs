using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class GastoEliminarIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public GastoEliminarIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
""";
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext()
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(1);
        mock.SetupGet(u => u.IdCampaña).Returns(1);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("gasto-elim-it");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        return mock.Object;
    }

    private sealed class UnitOfWorkQueDevuelveCero : IUnitOfWork
    {
        private readonly IUnitOfWork _inner;

        public UnitOfWorkQueDevuelveCero(IUnitOfWork inner) => _inner = inner;

        public DbContext Context => _inner.Context;

        public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

        public Task<int> SaveAsync() => Task.FromResult(0);
    }

    private sealed class UnitOfWorkQueLanza : IUnitOfWork
    {
        private readonly IUnitOfWork _inner;

        public UnitOfWorkQueLanza(IUnitOfWork inner) => _inner = inner;

        public DbContext Context => _inner.Context;

        public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

        public Task<int> SaveAsync() => Task.FromException<int>(new InvalidOperationException("fallo simulado"));
    }

    [Fact]
    public async Task DeleteAsync_ConSqlReal_CubreTransaccionesYErrores()
    {
        var marca = "gasto-elim-" + Guid.NewGuid().ToString("N")[..8];
        await using var admin = await OpenAdminAsync();
        var idGasto = await ScalarLongAsync(admin, """
INSERT INTO dbo.Gastos (TipoGasto, Observacion, Fecha, Costo, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (1, @Observacion, GETDATE(), 25, 1, 1, 1);
""", ("@Observacion", marca));

        try
        {
            var accessor1 = new TenantScopeAccessor();
            using (accessor1.BeginScope(new TenantScope(1, 1, 1, "gasto-elim-it", false)))
            {
                await using var context = CrearContexto(accessor1);
                var service = new GastoService(
                    new UnitOfWork(context), NullLogger<GastoService>.Instance, CrearUserContext());

                var notFound = await service.DeleteAsync(999999);
                Assert.False(notFound.Success);
                Assert.Equal("NOT_FOUND", notFound.ErrorCode);
            }

            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(1, 1, 1, "gasto-elim-it", false)))
            {
                await using var context = CrearContexto(accessor2);
                var service = new GastoService(
                    new UnitOfWorkQueDevuelveCero(new UnitOfWork(context)),
                    NullLogger<GastoService>.Instance,
                    CrearUserContext());

                var saveFailed = await service.DeleteAsync((int)idGasto);
                Assert.False(saveFailed.Success);
                Assert.Equal("SAVE_FAILED", saveFailed.ErrorCode);
            }
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Id = @Id;", ("@Id", idGasto)));

            var accessor3 = new TenantScopeAccessor();
            using (accessor3.BeginScope(new TenantScope(1, 1, 1, "gasto-elim-it", false)))
            {
                await using var context = CrearContexto(accessor3);
                var service = new GastoService(
                    new UnitOfWorkQueLanza(new UnitOfWork(context)),
                    NullLogger<GastoService>.Instance,
                    CrearUserContext());

                var error = await service.DeleteAsync((int)idGasto);
                Assert.False(error.Success);
                Assert.Equal("DATABASE_ERROR", error.ErrorCode);
            }
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Id = @Id;", ("@Id", idGasto)));

            var accessor4 = new TenantScopeAccessor();
            using (accessor4.BeginScope(new TenantScope(1, 1, 1, "gasto-elim-it", false)))
            {
                await using var context = CrearContexto(accessor4);
                await using var transaccion = await context.Database.BeginTransactionAsync();
                var service = new GastoService(
                    new UnitOfWork(context), NullLogger<GastoService>.Instance, CrearUserContext());

                var enTransaccion = await service.DeleteAsync((int)idGasto);
                Assert.True(enTransaccion.Success, enTransaccion.ErrorMessage);
                await transaccion.RollbackAsync();
            }
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Id = @Id;", ("@Id", idGasto)));

            var accessor5 = new TenantScopeAccessor();
            using (accessor5.BeginScope(new TenantScope(1, 1, 1, "gasto-elim-it", false)))
            {
                await using var context = CrearContexto(accessor5);
                var service = new GastoService(
                    new UnitOfWork(context), NullLogger<GastoService>.Instance, CrearUserContext());

                var eliminado = await service.DeleteAsync((int)idGasto);
                Assert.True(eliminado.Success, eliminado.ErrorMessage);
            }
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Id = @Id;", ("@Id", idGasto)));
        }
        finally
        {
            await using var cleanup = await OpenAdminAsync();
            await using var command = cleanup.CreateCommand();
            command.CommandText = "DELETE FROM dbo.Gastos WHERE Id = @Id OR Observacion = @Observacion;";
            command.Parameters.AddWithValue("@Id", idGasto);
            command.Parameters.AddWithValue("@Observacion", marca);
            await command.ExecuteNonQueryAsync();
        }
    }
}
