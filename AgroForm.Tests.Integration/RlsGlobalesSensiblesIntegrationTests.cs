using Microsoft.Data.SqlClient;
using Xunit;

namespace AgroForm.Tests.Integration;

/// <summary>
/// Verifica la RLS de las tablas globales sensibles Licencia y EmailEnviado con
/// los logins reales del fixture (app y system) y la idempotencia del script.
/// </summary>
[Collection("SqlServer")]
public sealed class RlsGlobalesSensiblesIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public RlsGlobalesSensiblesIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAsync(string connectionString, int? idLicencia, bool sistema)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = @EsSistema, @read_only = 0;
""";
        command.Parameters.AddWithValue("@IdLicencia", (object?)idLicencia ?? DBNull.Value);
        command.Parameters.AddWithValue("@EsSistema", sistema ? 1 : 0);
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private static async Task<long> ScalarAsync(SqlConnection connection, string sql,
        params (string Nombre, object Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? 0 : Convert.ToInt64(value);
    }

    private static async Task<long> ScalarAsync(SqlConnection connection, string sql)
        => await ScalarAsync(connection, sql, Array.Empty<(string, object)>());

    [Fact]
    public async Task Licencia_AppSoloVeLaPropiaYSystemVeTodas()
    {
        await using var appLicencia1 = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);
        Assert.Equal(1, await ScalarAsync(appLicencia1,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE Id IN (1, 2)"));
        Assert.Equal(1, await ScalarAsync(appLicencia1,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE Id = 1"));
        Assert.Equal(0, await ScalarAsync(appLicencia1,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE Id = 2"));

        await using var appSinContexto = await OpenAsync(_fixture.AppConnectionString, null, sistema: false);
        Assert.Equal(0, await ScalarAsync(appSinContexto,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE Id IN (1, 2)"));

        // EsSistema=1 no alcanza para el login de aplicación sin rol de sistema.
        await using var appConEsSistema = await OpenAsync(_fixture.AppConnectionString, 1, sistema: true);
        Assert.Equal(1, await ScalarAsync(appConEsSistema,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE Id IN (1, 2)"));

        await using var system = await OpenAsync(_fixture.SystemConnectionString, null, sistema: true);
        Assert.Equal(2, await ScalarAsync(system,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE Id IN (1, 2)"));
    }

    [Fact]
    public async Task Licencia_AppNoPuedeEscribirYSystemSi()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        await using var app = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);

        await using (var update = app.CreateCommand())
        {
            update.CommandText = "UPDATE dbo.Licencias SET RazonSocial = N'Cambio app' WHERE Id = 1;";
            await Assert.ThrowsAsync<SqlException>(() => update.ExecuteNonQueryAsync());
        }

        await using (var delete = app.CreateCommand())
        {
            delete.CommandText = "DELETE FROM dbo.Licencias WHERE Id = 1;";
            await Assert.ThrowsAsync<SqlException>(() => delete.ExecuteNonQueryAsync());
        }

        await using (var insert = app.CreateCommand())
        {
            insert.CommandText = "INSERT INTO dbo.Licencias (RazonSocial, Activo) VALUES (N'App', 1);";
            await Assert.ThrowsAsync<SqlException>(() => insert.ExecuteNonQueryAsync());
        }

        // El sistema puede insertar/actualizar/borrar dentro del scope; se
        // revierte con rollback para no dejar datos en la base compartida.
        await using var system = await OpenAsync(_fixture.SystemConnectionString, null, sistema: true);
        await using var transaction = (SqlTransaction)await system.BeginTransactionAsync();
        try
        {
            await using var command = system.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
DECLARE @Id INT;
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id VALUES (@Razon, 1, 0, 0);
SET @Id = SCOPE_IDENTITY();

UPDATE dbo.Licencias SET RazonSocial = @RazonEditada WHERE Id = @Id;
DELETE FROM dbo.Licencias WHERE Id = @Id;
""";
            command.Parameters.AddWithValue("@Razon", $"Licencia RLS {sufijo}");
            command.Parameters.AddWithValue("@RazonEditada", $"Licencia RLS editada {sufijo}");
            await command.ExecuteNonQueryAsync();
        }
        finally
        {
            await transaction.RollbackAsync();
        }

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        Assert.Equal(0, await ScalarAsync(admin,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE RazonSocial LIKE @Patron",
            ("@Patron", $"Licencia RLS%{sufijo}")));
    }

    [Fact]
    public async Task EmailEnviado_AppNoLeeNiInsertaYSystemSi()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var destinatario = $"rls-mail-{sufijo}@test.local";

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        try
        {
            await using var app = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);
            await using (var select = app.CreateCommand())
            {
                select.CommandText = "SELECT COUNT(*) FROM dbo.EmailEnviado;";
                await Assert.ThrowsAsync<SqlException>(() => select.ExecuteScalarAsync());
            }

            await using (var insert = app.CreateCommand())
            {
                insert.CommandText = """
INSERT INTO dbo.EmailEnviado (Fecha, Tipo, Destinatarios, Asunto, CuerpoHtml, Estado, Emisor)
VALUES (SYSUTCDATETIME(), N'Integracion', @Destinatario, N'Asunto', N'<p>Hola</p>', N'Enviado', N'RindeCampo');
""";
                insert.Parameters.AddWithValue("@Destinatario", destinatario);
                await Assert.ThrowsAsync<SqlException>(() => insert.ExecuteNonQueryAsync());
            }

            await using var system = await OpenAsync(_fixture.SystemConnectionString, null, sistema: true);
            await using (var insertSystem = system.CreateCommand())
            {
                insertSystem.CommandText = """
INSERT INTO dbo.EmailEnviado (Fecha, Tipo, Destinatarios, Asunto, CuerpoHtml, Estado, Emisor)
VALUES (SYSUTCDATETIME(), N'Integracion', @Destinatario, N'Asunto', N'<p>Hola</p>', N'Enviado', N'RindeCampo');
""";
                insertSystem.Parameters.AddWithValue("@Destinatario", destinatario);
                await insertSystem.ExecuteNonQueryAsync();
            }

            Assert.Equal(1, await ScalarAsync(system,
                "SELECT COUNT(*) FROM dbo.EmailEnviado WHERE Destinatarios = @Destinatario",
                ("@Destinatario", destinatario)));

            // El rol de sistema sin EsSistema también queda bloqueado por RLS.
            await using var systemSinContexto = await OpenAsync(_fixture.SystemConnectionString, null, sistema: false);
            Assert.Equal(0, await ScalarAsync(systemSinContexto,
                "SELECT COUNT(*) FROM dbo.EmailEnviado WHERE Destinatarios = @Destinatario",
                ("@Destinatario", destinatario)));
        }
        finally
        {
            await using var cleanup = admin.CreateCommand();
            cleanup.CommandText = "DELETE FROM dbo.EmailEnviado WHERE Destinatarios = @Destinatario;";
            cleanup.Parameters.AddWithValue("@Destinatario", destinatario);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task ReaplicarRlsMultitenancy_EsIdempotenteYMantienePoliticas()
    {
        await _fixture.ReaplicarRlsMultitenancyAsync();

        await using var admin = await OpenAsync(_fixture.AdminConnectionString, null, sistema: true);
        Assert.Equal(1, await ScalarAsync(admin, """
SELECT COUNT(*)
FROM sys.security_policies
WHERE name = N'TenantPolicy' AND is_enabled = 1;
"""));

        foreach (var tabla in new[] { "Licencias", "EmailEnviado" })
        {
            Assert.Equal(4, await ScalarAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates p
INNER JOIN sys.security_policies pol ON pol.object_id = p.object_id
WHERE p.target_object_id = OBJECT_ID(@Tabla) AND pol.is_enabled = 1;
""", ("@Tabla", $"dbo.{tabla}")));
        }

        // La política nueva sigue aplicando después de reejecutar el script.
        await using var app = await OpenAsync(_fixture.AppConnectionString, 1, sistema: false);
        Assert.Equal(1, await ScalarAsync(app,
            "SELECT COUNT(*) FROM dbo.Licencias WHERE Id IN (1, 2)"));

        // Los grants del rol de aplicación también quedan idempotentes: sólo
        // SELECT en Licencias, nada en EmailEnviado, sin DML de esquema y con
        // VIEW DEFINITION para la guardia runtime.
        async Task<long> PermisoAsync(string sql)
            => await ScalarAsync(app, $"SELECT CAST(ISNULL({sql}, 0) AS BIGINT);");

        Assert.Equal(1, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo.Licencias', N'OBJECT', N'SELECT')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo.Licencias', N'OBJECT', N'INSERT')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo.Licencias', N'OBJECT', N'UPDATE')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo.Licencias', N'OBJECT', N'DELETE')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo.EmailEnviado', N'OBJECT', N'SELECT')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo.EmailEnviado', N'OBJECT', N'INSERT')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', N'SELECT')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', N'INSERT')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', N'UPDATE')"));
        Assert.Equal(0, await PermisoAsync("HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', N'DELETE')"));
        Assert.Equal(1, await PermisoAsync("HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'VIEW DEFINITION')"));
    }
}
