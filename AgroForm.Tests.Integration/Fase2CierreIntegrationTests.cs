using Microsoft.Data.SqlClient;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServerFase2")]
public sealed class Fase2CierreIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2CierreIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, null, sistema: true);
        return connection;
    }

    private async Task<SqlConnection> OpenAppAsync(int? idLicencia, bool sistema = false)
    {
        var connection = new SqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, idLicencia, sistema);
        return connection;
    }

    private async Task<SqlConnection> OpenSystemAsync()
    {
        var connection = new SqlConnection(_fixture.SystemConnectionString);
        await connection.OpenAsync();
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

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    private static async Task<int> ExecuteAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        return await command.ExecuteNonQueryAsync();
    }

    private static SqlCommand CrearComando(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return command;
    }

    private static string Marca() => "itc-" + Guid.NewGuid().ToString("N")[..16];

    [Fact]
    public async Task Esquema_ColumnasNuevasYRLSDeAuditoriaYCola()
    {
        await using var admin = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN COL_LENGTH(N'dbo.Usuarios', N'IdClienteAsesor') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN OBJECT_ID(N'dbo.AuditoriasExportacion', N'U') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN OBJECT_ID(N'dbo.MensajesWebhookWhatsApp', N'U') IS NULL THEN 0 ELSE 1 END;"));

        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT COUNT(*) FROM sys.security_predicates sp
JOIN sys.tables t ON t.object_id = sp.target_object_id
JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE pol.name = N'TenantPolicy' AND t.name = N'AuditoriasExportacion' AND sp.predicate_type = 0;
"""));
        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT CASE WHEN COUNT(*) = 4 THEN 1 ELSE 0 END FROM sys.security_predicates sp
JOIN sys.tables t ON t.object_id = sp.target_object_id
JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE pol.name = N'TenantPolicy' AND t.name = N'MensajesWebhookWhatsApp';
"""));
        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT COUNT(*) FROM sys.security_predicates sp
JOIN sys.tables t ON t.object_id = sp.target_object_id
JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE pol.name = N'TenantPolicy' AND t.name = N'MensajesWebhookWhatsApp' AND sp.predicate_type = 0;
"""));

        // La auditoría es denormalizada: no debe tener FKs NO ACTION que bloqueen
        // bajas de campaña/campo/lote.
        Assert.Equal(0, await ScalarLongAsync(admin, """
SELECT COUNT(*) FROM sys.foreign_keys
WHERE parent_object_id = OBJECT_ID(N'dbo.AuditoriasExportacion')
  AND name IN (N'FK_AuditoriasExportacion_Campanias_Tenant',
               N'FK_AuditoriasExportacion_Campos_Tenant',
               N'FK_AuditoriasExportacion_Lotes_Tenant');
"""));
    }

    [Fact]
    public async Task AuditoriaExportacion_AislamientoPorLicenciaYRLS()
    {
        var marca = Marca();
        try
        {
            await using var admin = await OpenAdminAsync();
            await ExecuteAsync(admin, """
INSERT INTO dbo.AuditoriasExportacion
    (IdLicencia, IdCampania, Formato, NombreArchivo, IdUsuario, RegistrationDate, RegistrationUser)
VALUES
    (1, 1, N'csv', @Nombre, 1, GETDATE(), N'test-integracion'),
    (2, 2, N'pdf', @Nombre, 2, GETDATE(), N'test-integracion');
""", ("@Nombre", marca + ".csv"));

            await using var appLicencia1 = await OpenAppAsync(1);
            Assert.Equal(1, await ScalarLongAsync(appLicencia1,
                "SELECT COUNT(*) FROM dbo.AuditoriasExportacion WHERE NombreArchivo = @Nombre;",
                ("@Nombre", marca + ".csv")));

            // El BLOCK de RLS impide insertar una fila de otra licencia.
            var ex = await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(appLicencia1, """
INSERT INTO dbo.AuditoriasExportacion
    (IdLicencia, IdCampania, Formato, NombreArchivo, IdUsuario, RegistrationDate, RegistrationUser)
VALUES
    (2, 2, N'csv', @Nombre, 1, GETDATE(), N'test-integracion');
""", ("@Nombre", marca + "-ajena.csv")));
            Assert.Contains("block predicate", ex.Message, StringComparison.OrdinalIgnoreCase);

            await using var appLicencia2 = await OpenAppAsync(2);
            Assert.Equal(1, await ScalarLongAsync(appLicencia2,
                "SELECT COUNT(*) FROM dbo.AuditoriasExportacion WHERE NombreArchivo = @Nombre;",
                ("@Nombre", marca + ".csv")));
        }
        finally
        {
            await using var admin = await OpenAdminAsync();
            await ExecuteAsync(admin, "DELETE FROM dbo.AuditoriasExportacion WHERE NombreArchivo LIKE @Patron;",
                ("@Patron", marca + "%"));
        }
    }

    [Fact]
    public async Task MensajesWebhookWhatsApp_EsSoloSystemScopeYBloqueaEscrituraDeTenant()
    {
        var marca = Marca();
        try
        {
            // Un contexto de licencia no ve ni puede escribir la cola global:
            // sin DML para el rol de app y con RLS system-only.
            await using (var tenant = await OpenAppAsync(1))
            {
                await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(tenant, """
INSERT INTO dbo.MensajesWebhookWhatsApp
    (ProveedorMessageId, Telefono, TipoMensaje, Texto, Estado, Intentos, RegistrationDate, RegistrationUser)
VALUES
    (@Id, N'5491155550000', 1, N'hola', 1, 0, GETDATE(), N'test-integracion');
""", ("@Id", marca)));
                await Assert.ThrowsAsync<SqlException>(() => ScalarLongAsync(tenant,
                    "SELECT COUNT(*) FROM dbo.MensajesWebhookWhatsApp WHERE ProveedorMessageId = @Id;",
                    ("@Id", marca)));
            }

            // System scope (job/webhook, login SQLSystem) sí puede insertar y leer.
            await using (var sistema = await OpenSystemAsync())
            {
                Assert.Equal(1, await ExecuteAsync(sistema, """
INSERT INTO dbo.MensajesWebhookWhatsApp
    (ProveedorMessageId, Telefono, TipoMensaje, Texto, Estado, Intentos, ProximoIntento, RegistrationDate, RegistrationUser)
VALUES
    (@Id, N'5491155550000', 1, N'hola', 1, 0, GETDATE(), GETDATE(), N'test-integracion');
""", ("@Id", marca)));
                Assert.Equal(1, await ScalarLongAsync(sistema,
                    "SELECT COUNT(*) FROM dbo.MensajesWebhookWhatsApp WHERE ProveedorMessageId = @Id;",
                    ("@Id", marca)));

                // Índice único de deduplicación por ProveedorMessageId.
                await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(sistema, """
INSERT INTO dbo.MensajesWebhookWhatsApp
    (ProveedorMessageId, Telefono, TipoMensaje, Texto, Estado, Intentos, ProximoIntento, RegistrationDate, RegistrationUser)
VALUES
    (@Id, N'5491155550000', 1, N'hola', 1, 0, GETDATE(), GETDATE(), N'test-integracion');
""", ("@Id", marca)));
            }
        }
        finally
        {
            await using var admin = await OpenAdminAsync();
            await ExecuteAsync(admin, "DELETE FROM dbo.MensajesWebhookWhatsApp WHERE ProveedorMessageId = @Id;",
                ("@Id", marca));
        }
    }

    [Fact]
    public async Task Usuarios_IdClienteAsesor_ValidaPertenenciaALaLicenciaPorFKCompuesta()
    {
        var marca = Marca();
        int idCliente1;
        int idCliente2;
        try
        {
            await using var admin = await OpenAdminAsync();
            idCliente1 = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.ClientesAsesor (IdLicencia, Nombre, Activo, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (1, @Nombre1, 1, GETDATE(), N'test-integracion');
""", ("@Nombre1", marca + "-c1"));
            idCliente2 = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.ClientesAsesor (IdLicencia, Nombre, Activo, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (2, @Nombre2, 1, GETDATE(), N'test-integracion');
""", ("@Nombre2", marca + "-c2"));

            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(admin, """
INSERT INTO dbo.Usuarios
    (IdLicencia, IdClienteAsesor, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
VALUES
    (1, @IdClienteAjeno, N'Productor inválido', @Email, 3, 1, N'hash', 0x00, 0);
""", ("@IdClienteAjeno", idCliente2), ("@Email", marca + "@test.local")));

            Assert.Equal(1, await ExecuteAsync(admin, """
INSERT INTO dbo.Usuarios
    (IdLicencia, IdClienteAsesor, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
VALUES
    (1, @IdClientePropio, N'Productor válido', @Email, 3, 1, N'hash', 0x00, 0);
""", ("@IdClientePropio", idCliente1), ("@Email", marca + "@test.local")));
        }
        finally
        {
            await using var admin = await OpenAdminAsync();
            await ExecuteAsync(admin, "DELETE FROM dbo.Usuarios WHERE Email = @Email;", ("@Email", marca + "@test.local"));
            await ExecuteAsync(admin, "DELETE FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron;",
                ("@Patron", marca + "%"));
        }
    }
}
