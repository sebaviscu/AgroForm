using System.Data.Common;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class TenantScopeRestoreTests
{
    private readonly SqlServerFixture _fixture;

    public TenantScopeRestoreTests(SqlServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task SystemScope_ConexionAbierta_RestableceSessionContextYRestauraCadenaAlCerrar()
    {
        var accessor = new TenantScopeAccessor();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        await using var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
        var connection = context.Database.GetDbConnection();

        using (accessor.BeginSystemScope("test integración conexión abierta"))
        {
            Assert.NotNull(accessor.CurrentSystemScopeId);

            await context.Database.OpenConnectionAsync();

            Assert.True(EsLoginDeSistema(connection.ConnectionString),
                "Dentro del scope de sistema la conexión debe usar el login de sistema.");
            Assert.Equal(2, await ContarCamposAsync(connection));
        }

        // La conexión sigue abierta: SQL Server no permite cambiar la cadena,
        // pero SESSION_CONTEXT ya no debe conservar el bypass de sistema.
        Assert.True(EsLoginDeSistema(connection.ConnectionString),
            "Con la conexión abierta no se puede reasignar la cadena todavía.");
        Assert.Equal(0, await LeerSessionContextIntAsync(connection, "EsSistema"));
        Assert.Equal(0, await ContarCamposAsync(connection));

        await context.Database.CloseConnectionAsync();

        Assert.True(EsCadenaDeApp(connection.ConnectionString),
            "Al cerrar la conexión debe restaurarse la cadena original de aplicación.");

        await context.Database.OpenConnectionAsync();

        Assert.True(EsCadenaDeApp(connection.ConnectionString),
            "La siguiente apertura debe usar la cadena de aplicación.");
        Assert.Equal(_fixture.LoginName, await LeerUsuarioAsync(connection));
        Assert.Equal(0, await LeerSessionContextIntAsync(connection, "EsSistema"));
        Assert.Equal(0, await ContarCamposAsync(connection));
    }

    [Fact]
    public async Task SystemScope_ConexionCerradaAlSalir_RestauraCadenaInmediatamenteYReutilizaApp()
    {
        var accessor = new TenantScopeAccessor();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        await using var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
        var connection = context.Database.GetDbConnection();

        using (accessor.BeginSystemScope("test integración conexión cerrada"))
        {
            await context.Database.OpenConnectionAsync();
            Assert.Equal(2, await ContarCamposAsync(connection));
            await context.Database.CloseConnectionAsync();
        }

        Assert.Null(accessor.CurrentSystemScopeId);
        Assert.True(EsCadenaDeApp(connection.ConnectionString),
            "Al finalizar el scope con la conexión cerrada se restaura la cadena inmediatamente.");

        using (accessor.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
        {
            await context.Database.OpenConnectionAsync();

            Assert.True(EsCadenaDeApp(connection.ConnectionString),
                "La conexión reutilizada debe seguir usando el login de aplicación.");
            Assert.Equal(_fixture.LoginName, await LeerUsuarioAsync(connection));
            Assert.Equal(0, await LeerSessionContextIntAsync(connection, "EsSistema"));
            Assert.Equal(1, await ContarCamposAsync(connection));

            await context.Database.CloseConnectionAsync();
        }
    }

    [Fact]
    public async Task SystemScope_TransaccionAbiertaAlSalir_RestableceSessionContextYRestauraAlCerrar()
    {
        var accessor = new TenantScopeAccessor();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        await using var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
        var connection = context.Database.GetDbConnection();

        var scope = accessor.BeginSystemScope("test integración transacción");
        try
        {
            await context.Database.OpenConnectionAsync();
            await using var transaccion = await context.Database.BeginTransactionAsync();

            Assert.Equal(2, await ContarCamposAsync(connection, transaccion.GetDbTransaction()));

            scope.Dispose();

            Assert.Equal(0, await LeerSessionContextIntAsync(connection, "EsSistema", transaccion.GetDbTransaction()));
            Assert.Equal(0, await ContarCamposAsync(connection, transaccion.GetDbTransaction()));

            await transaccion.RollbackAsync();
        }
        finally
        {
            scope.Dispose();
        }

        Assert.Null(accessor.CurrentSystemScopeId);
        Assert.True(EsLoginDeSistema(connection.ConnectionString),
            "La conexión sigue abierta al terminar la transacción y el scope.");

        await context.Database.CloseConnectionAsync();
        Assert.True(EsCadenaDeApp(connection.ConnectionString),
            "Al cerrar la conexión debe restaurarse la cadena original de aplicación.");

        await context.Database.OpenConnectionAsync();
        Assert.True(EsCadenaDeApp(connection.ConnectionString),
            "La siguiente apertura debe usar la cadena de aplicación.");
        Assert.Equal(0, await LeerSessionContextIntAsync(connection, "EsSistema"));
        Assert.Equal(0, await ContarCamposAsync(connection));
    }

    [Fact]
    public async Task MultiplesCiclosAppSistemaApp_ConservanCredencialesDeAppYCierranSinFuga()
    {
        var accessor = new TenantScopeAccessor();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        await using var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
        var connection = context.Database.GetDbConnection();

        using (accessor.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
        {
            await context.Database.OpenConnectionAsync();
            Assert.True(EsCadenaDeApp(connection.ConnectionString));
            await context.Database.CloseConnectionAsync();
        }

        for (var ciclo = 0; ciclo < 2; ciclo++)
        {
            using (accessor.BeginSystemScope($"ciclo sistema {ciclo}"))
            {
                await context.Database.OpenConnectionAsync();
                Assert.True(EsLoginDeSistema(connection.ConnectionString));
                Assert.Equal(2, await ContarCamposAsync(connection));
                await context.Database.CloseConnectionAsync();
            }

            using (accessor.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await context.Database.OpenConnectionAsync();
                Assert.True(EsCadenaDeApp(connection.ConnectionString));
                Assert.Equal(_fixture.LoginName, await LeerUsuarioAsync(connection));
                Assert.Equal(0, await LeerSessionContextIntAsync(connection, "EsSistema"));
                Assert.Equal(1, await ContarCamposAsync(connection));
                await context.Database.CloseConnectionAsync();
            }
        }

        Assert.True(EsCadenaDeApp(connection.ConnectionString));
    }

    private bool EsCadenaDeApp(string connectionString) =>
        MismoLogin(connectionString, _fixture.AppConnectionString);

    private bool EsLoginDeSistema(string connectionString) =>
        MismoLogin(connectionString, _fixture.SystemConnectionString);

    private static bool MismoLogin(string connectionString, string esperado)
    {
        var actual = new SqlConnectionStringBuilder(connectionString);
        var expected = new SqlConnectionStringBuilder(esperado);

        return string.Equals(actual.DataSource, expected.DataSource, StringComparison.OrdinalIgnoreCase)
            && string.Equals(actual.InitialCatalog, expected.InitialCatalog, StringComparison.OrdinalIgnoreCase)
            && string.Equals(actual.UserID, expected.UserID, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<int> ContarCamposAsync(DbConnection connection, DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM dbo.Campos";
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> LeerSessionContextIntAsync(
        DbConnection connection,
        string key,
        DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT CAST(SESSION_CONTEXT(@key) AS INT)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@key";
        parameter.Value = key;
        command.Parameters.Add(parameter);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<string> LeerUsuarioAsync(DbConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CAST(USER_NAME() AS NVARCHAR(128))";
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? string.Empty;
    }
}
