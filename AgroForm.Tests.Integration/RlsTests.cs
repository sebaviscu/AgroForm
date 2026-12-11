using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class RlsTests
{
    private readonly SqlServerFixture _fixture;

    public RlsTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenSystemAsync()
    {
        var connection = new SqlConnection(_fixture.SystemConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private async Task<SqlConnection> OpenAppAsync()
    {
        var connection = new SqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        // Aunque es la cuenta administradora, RLS también se aplica a dbo:
        // para verificar filas de todas las licencias abrimos contexto de sistema.
        await SetContextAsync(connection, null, sistema: true);
        return connection;
    }

    private static async Task SetContextAsync(SqlConnection connection, int? idLicencia, bool sistema = false)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = @EsSistema, @read_only = 0;
""";
        command.Parameters.AddWithValue("@IdLicencia", (object?)idLicencia ?? DBNull.Value);
        command.Parameters.AddWithValue("@EsSistema", sistema ? 1 : 0);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task EntidadEstricta_SoloDevuelveLaLicenciaActiva()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);

        var cantidad = await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.Campos");
        var nombre = await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.Campos WHERE Nombre = N'Campo ajeno'");

        Assert.Equal(1, cantidad);
        Assert.Equal(0, nombre);
    }

    [Fact]
    public async Task SinContexto_NoDevuelveFilas()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, null);

        var cantidad = await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.Campos");

        Assert.Equal(0, cantidad);
    }

    [Fact]
    public async Task Sistema_VeTodasLasLicencias()
    {
        await using var connection = await OpenSystemAsync();
        await SetContextAsync(connection, 1, sistema: true);

        var cantidad = await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.Campos");

        Assert.Equal(2, cantidad);
    }

    [Fact]
    public async Task InsertarEnOtraLicencia_EsRechazado()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);

        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
VALUES (2, N'Intento ajeno', 0, 0);
""";

        await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task AppNoPuedeSaltarRlsSoloConEsSistema()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1, sistema: true);

        var cantidad = await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.Campos");

        Assert.Equal(1, cantidad);
    }

    [Fact]
    public async Task Usuarios_RespetaElScopeDeSistema()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);
        Assert.Equal(1, await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.Usuarios"));

        await using var systemConnection = await OpenSystemAsync();
        await SetContextAsync(systemConnection, 1, sistema: true);
        Assert.Equal(3, await ScalarAsync(systemConnection, "SELECT COUNT(*) FROM dbo.Usuarios"));
    }

    [Fact]
    public async Task Catalogos_GlobalesYPropios_PeroNoAjenos()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);

        var cantidad = await ScalarAsync(connection, "SELECT COUNT(*) FROM dbo.Catalogos");

        Assert.Equal(2, cantidad);
    }

    [Fact]
    public async Task SystemLoginTieneRolDeSistema()
    {
        await using var connection = await OpenSystemAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT USER_NAME() + '|' +
       CAST(IS_ROLEMEMBER(N'agroform_system_role') AS VARCHAR(10)) + '|' +
       CAST(HAS_PERMS_BY_NAME(N'dbo.Licencias', N'OBJECT', N'SELECT') AS VARCHAR(10));
""";
        var estado = (string?)await command.ExecuteScalarAsync();
        Assert.Equal("1", estado?.Split('|')[1]);
        Assert.Equal("1", estado?.Split('|')[2]);
    }

    [Fact]
    public async Task LoteConCampoDeOtraLicencia_EsRechazadoPorFkCompuesta()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);

        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
VALUES (1, N'Lote cruzado', 2, 1);
""";

        await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task DeleteConOtraLicencia_NoBorraLaFilaAjena()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);

        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.Campos WHERE Id = 2;";

        // El FILTER oculta la fila ajena y el BLOCK PREDICATE BEFORE DELETE
        // la protege: el DELETE afecta 0 filas o falla con error de bloqueo.
        try
        {
            var afectadas = await command.ExecuteNonQueryAsync();
            Assert.Equal(0, afectadas);
        }
        catch (SqlException)
        {
            // Bloqueado por la política: resultado seguro.
        }

        await using var admin = await OpenAdminAsync();
        Assert.Equal(1, await ScalarAsync(admin, "SELECT COUNT(*) FROM dbo.Campos WHERE Id = 2"));
    }

    [Fact]
    public async Task DeleteDeLaLicenciaPropia_Funciona()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);

        await using var command = connection.CreateCommand();
        command.CommandText = """
BEGIN TRANSACTION;
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
VALUES (1, N'Campo temporal delete', 0, 0);
DELETE FROM dbo.Campos WHERE Nombre = N'Campo temporal delete';
ROLLBACK TRANSACTION;
""";

        var afectadas = await command.ExecuteNonQueryAsync();

        Assert.Equal(2, afectadas);
    }

    [Fact]
    public async Task DeleteDeRegistroGlobal_EsRechazadoPorBlockDelete()
    {
        await using var connection = await OpenAppAsync();
        await SetContextAsync(connection, 1);

        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.Cultivos WHERE Nombre = N'Cultivo global';";

        await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());

        await using var admin = await OpenAdminAsync();
        Assert.Equal(1, await ScalarAsync(admin,
            "SELECT COUNT(*) FROM dbo.Cultivos WHERE Nombre = N'Cultivo global'"));
    }

    [Fact]
    public async Task DeleteBlockPredicate_CubreTodasLasTablasDeTenant()
    {
        await using var connection = await OpenAdminAsync();

        var filtros = await ScalarAsync(connection, """
SELECT COUNT(*)
FROM sys.security_predicates f
INNER JOIN sys.security_policies p ON p.object_id = f.object_id
WHERE f.predicate_type = 0 AND p.is_enabled = 1;
""");

        var tablasSinBlockDelete = await ScalarAsync(connection, """
SELECT COUNT(*)
FROM (
    SELECT f.target_object_id
    FROM sys.security_predicates f
    INNER JOIN sys.security_policies p ON p.object_id = f.object_id
    WHERE f.predicate_type = 0 AND p.is_enabled = 1
    EXCEPT
    SELECT b.target_object_id
    FROM sys.security_predicates b
    INNER JOIN sys.security_policies p ON p.object_id = b.object_id
    WHERE b.predicate_type = 1 AND b.operation = 4 AND p.is_enabled = 1
) AS sinDelete;
""");

        Assert.True(filtros > 0, "La política de RLS no tiene predicados FILTER.");
        Assert.Equal(0, tablasSinBlockDelete);
    }

    [Fact]
    public async Task AppLogin_NoEsOwnerNiMiembroDelRolDeSistema()
    {
        await using var connection = await OpenAppAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
SELECT CAST(IS_ROLEMEMBER(N'db_owner') AS VARCHAR(10)) + '|' +
       CAST(IS_ROLEMEMBER(N'agroform_system_role') AS VARCHAR(10)) + '|' +
       CAST(IS_ROLEMEMBER(N'{_fixture.AppRoleName}') AS VARCHAR(10)) + '|' +
       CAST(COALESCE(IS_SRVROLEMEMBER(N'sysadmin'), 0) AS VARCHAR(10));
""";
        var estado = (string?)await command.ExecuteScalarAsync();

        Assert.Equal("0|0|1|0", estado);

        await using var admin = await OpenAdminAsync();
        var esOwner = await ScalarAsync(admin, $"""
SELECT COUNT(*) FROM sys.databases
WHERE name = DB_NAME() AND SUSER_SNAME(owner_sid) = N'{_fixture.LoginName}';
""");
        Assert.Equal(0, esOwner);
    }

    [Fact]
    public async Task QueryFilterEInterceptor_NoSePeganAlPool()
    {
        var accessor = new TenantScopeAccessor();

        using (accessor.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
        using (var context = CrearContexto(accessor))
        {
            var ids = await context.Database
                .SqlQueryRaw<int>("SELECT Id AS Value FROM dbo.Campos")
                .ToListAsync();

            Assert.Single(ids);
            Assert.Equal(1, ids[0]);
        }

        // Nueva instancia y nuevo scope: la conexión del pool debe reconfigurarse
        // con SESSION_CONTEXT de la licencia 2.
        var accessor2 = new TenantScopeAccessor();
        using (accessor2.BeginScope(new TenantScope(2, 2, 2, "test", esSuperAdmin: false)))
        using (var context = CrearContexto(accessor2))
        {
            var ids = await context.Database
                .SqlQueryRaw<int>("SELECT Id AS Value FROM dbo.Campos")
                .ToListAsync();

            Assert.Single(ids);
            Assert.Equal(2, ids[0]);
        }
    }

    [Fact]
    public async Task Interceptor_UsaElLoginDeSistemaEnSystemScope()
    {
        var accessor = new TenantScopeAccessor();

        using (accessor.BeginScope(new TenantScope(1, 1, 1, "system", esSuperAdmin: false, esScopeSistema: true)))
        using (var context = CrearContexto(accessor, _fixture.SystemConnectionString))
        {
            var ids = await context.Database
                .SqlQueryRaw<int>("SELECT Id AS Value FROM dbo.Campos")
                .ToListAsync();

            Assert.Equal(2, ids.Count);
        }
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor, string? systemConnectionString = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, systemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }
}
