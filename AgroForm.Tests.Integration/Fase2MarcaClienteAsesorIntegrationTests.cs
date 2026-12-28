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

[Collection("SqlServerFase2")]
public sealed class Fase2MarcaClienteAsesorIntegrationTests
{
    private static readonly byte[] PngValido = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private readonly SqlServerFixture _fixture;

    public Fase2MarcaClienteAsesorIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static async Task<int> ExecuteAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        return await command.ExecuteNonQueryAsync();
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

    private static string Marca() => "mca-" + Guid.NewGuid().ToString("N")[..16];

    private static async Task<int> InsertarClienteAsync(
        SqlConnection connection,
        int idLicencia,
        string nombre,
        bool activo = true)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.ClientesAsesor
    (IdLicencia, Nombre, CUIT, Contacto, Email, Telefono, Activo, Observacion, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES
    (@IdLicencia, @Nombre, N'20-12345678-9', N'Contacto', N'cliente@test.local', N'+54 11 5555-1234',
     @Activo, N'Observación', GETDATE(), N'test-integracion');
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Nombre", nombre);
        command.Parameters.AddWithValue("@Activo", activo);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> InsertarMarcaClienteAsync(
        SqlConnection connection,
        int idLicencia,
        int idClienteAsesor,
        string nombre)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.MarcasClienteAsesor
    (IdLicencia, IdClienteAsesor, NombreComercial, EmailContacto, TelefonoContacto,
     ColorPrimario, ColorSecundario, TextoPie, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES
    (@IdLicencia, @IdClienteAsesor, @NombreComercial, N'cliente@test.local', N'+54 11 5555-1234',
     N'#0D6EFD', N'#336699', N'Pie integración', GETDATE(), N'test-integracion');
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@IdClienteAsesor", idClienteAsesor);
        command.Parameters.AddWithValue("@NombreComercial", nombre);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private async Task LimpiarAsync(string marca)
    {
        await using var admin = await OpenAdminAsync();
        await ExecuteAsync(admin, """
DELETE FROM dbo.MarcasClienteAsesor
WHERE NombreComercial LIKE @Patron
   OR IdClienteAsesor IN (SELECT Id FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron);
""", ("@Patron", marca + "%"));
        await ExecuteAsync(admin, "DELETE FROM dbo.MarcasAsesor WHERE NombreComercial LIKE @Patron;", ("@Patron", marca + "%"));
        await ExecuteAsync(admin, """
UPDATE dbo.Campos SET IdClienteAsesor = NULL
WHERE IdClienteAsesor IN (SELECT Id FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron);
""", ("@Patron", marca + "%"));
        await ExecuteAsync(admin, "DELETE FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron;", ("@Patron", marca + "%"));
    }

    // ============================================================
    // Esquema, índice único, FK compuesta y RLS
    // ============================================================

    [Fact]
    public async Task Esquema_MarcasClienteAsesor_TieneTablaIndiceUnicoFkCompuestaYRls()
    {
        await using var admin = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN OBJECT_ID(N'dbo.MarcasClienteAsesor', N'U') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN COL_LENGTH(N'dbo.MarcasClienteAsesor', N'IdClienteAsesor') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN COL_LENGTH(N'dbo.MarcasClienteAsesor', N'LogoContenido') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT CASE WHEN EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.MarcasClienteAsesor')
      AND name = N'UX_MarcasClienteAsesor_IdLicencia_IdClienteAsesor'
      AND is_unique = 1
) THEN 1 ELSE 0 END;
"""));
        Assert.Equal(2, await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.index_columns ic
INNER JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
INNER JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.MarcasClienteAsesor')
  AND i.name = N'UX_MarcasClienteAsesor_IdLicencia_IdClienteAsesor'
  AND c.name IN (N'IdLicencia', N'IdClienteAsesor');
"""));
        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT CASE WHEN EXISTS (
    SELECT 1 FROM sys.foreign_keys
    WHERE parent_object_id = OBJECT_ID(N'dbo.MarcasClienteAsesor')
      AND referenced_object_id = OBJECT_ID(N'dbo.ClientesAsesor')
      AND name = N'FK_MarcasClienteAsesor_ClientesAsesor_Tenant'
) THEN 1 ELSE 0 END;
"""));
        Assert.Equal(2, await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.foreign_key_columns fkc
INNER JOIN sys.foreign_keys fk ON fk.object_id = fkc.constraint_object_id
WHERE fk.name = N'FK_MarcasClienteAsesor_ClientesAsesor_Tenant';
"""));
        Assert.Equal(4, await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.MarcasClienteAsesor') AND pol.is_enabled = 1;
"""));
        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.MarcasClienteAsesor')
  AND pol.is_enabled = 1
  AND sp.predicate_type = 1 AND sp.operation = 4;
"""));
    }

    [Fact]
    public async Task MarcasClienteAsesor_Rls_IndiceUnicoYFkCompuesta()
    {
        var marca = Marca();
        try
        {
            await using var admin = await OpenAdminAsync();
            var cliente1 = await InsertarClienteAsync(admin, 1, marca + "-cliente1");
            var cliente2 = await InsertarClienteAsync(admin, 2, marca + "-cliente2");
            var idMarca1 = await InsertarMarcaClienteAsync(admin, 1, cliente1, marca + "-marca1");
            var idMarca2 = await InsertarMarcaClienteAsync(admin, 2, cliente2, marca + "-marca2");

            await using (var app1 = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app1,
                    "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE Id = @Id;", ("@Id", idMarca1)));
                Assert.Equal(0, await ScalarLongAsync(app1,
                    "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE Id = @Id;", ("@Id", idMarca2)));

                // INSERT cruzado rechazado por RLS.
                await Assert.ThrowsAsync<SqlException>(() =>
                    InsertarMarcaClienteAsync(app1, 2, cliente2, marca + "-cruzada"));

                // Mismo IdLicencia pero cliente de otra licencia: rechazado por la FK compuesta.
                await Assert.ThrowsAsync<SqlException>(() =>
                    InsertarMarcaClienteAsync(app1, 1, cliente2, marca + "-fkcompuesta"));

                // Duplicado (IdLicencia, IdClienteAsesor): rechazado por el índice único.
                await Assert.ThrowsAsync<SqlException>(() =>
                    InsertarMarcaClienteAsync(app1, 1, cliente1, marca + "-duplicada"));

                Assert.Equal(0, await ExecuteAsync(app1,
                    "UPDATE dbo.MarcasClienteAsesor SET NombreComercial = N'x' WHERE IdLicencia = 2;"));
                Assert.Equal(0, await ExecuteAsync(app1,
                    "DELETE FROM dbo.MarcasClienteAsesor WHERE IdLicencia = 2;"));
            }

            await using (var app2 = await OpenAppAsync(2))
            {
                Assert.Equal(1, await ScalarLongAsync(app2,
                    "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE Id = @Id;", ("@Id", idMarca2)));
                Assert.Equal(0, await ScalarLongAsync(app2,
                    "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE Id = @Id;", ("@Id", idMarca1)));
            }

            await using (var appSinScope = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(appSinScope,
                    "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE NombreComercial LIKE @Patron;",
                    ("@Patron", marca + "%")));
            }

            // Las filas ajenas y propias quedaron intactas.
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE Id = @Id AND NombreComercial = @Nombre;",
                ("@Id", idMarca2), ("@Nombre", marca + "-marca2")));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE Id = @Id AND NombreComercial = @Nombre;",
                ("@Id", idMarca1), ("@Nombre", marca + "-marca1")));
        }
        finally
        {
            await LimpiarAsync(marca);
        }
    }

    [Fact]
    public async Task MarcasClienteAsesor_UpdateYDeleteConLicenciaAjena_NoAfectanFilaDeOtraLicencia()
    {
        var marca = Marca();
        try
        {
            int idMarca2;
            await using (var admin = await OpenAdminAsync())
            {
                var cliente2 = await InsertarClienteAsync(admin, 2, marca + "-cliente2");
                idMarca2 = await InsertarMarcaClienteAsync(admin, 2, cliente2, marca + "-marca2");
            }

            await using (var app1 = await OpenAppAsync(1))
            {
                // UPDATE/DELETE apuntando por Id a una fila de licencia 2 con
                // SESSION_CONTEXT de licencia 1: el FILTER la oculta y el BLOCK
                // la protege (0 filas afectadas o error de bloqueo).
                try
                {
                    var update = await ExecuteAsync(app1,
                        "UPDATE dbo.MarcasClienteAsesor SET NombreComercial = @Nombre WHERE Id = @Id;",
                        ("@Nombre", marca + "-hack"), ("@Id", idMarca2));
                    Assert.Equal(0, update);
                }
                catch (SqlException)
                {
                    // Bloqueado por la política: resultado seguro.
                }

                try
                {
                    var delete = await ExecuteAsync(app1,
                        "DELETE FROM dbo.MarcasClienteAsesor WHERE Id = @Id;",
                        ("@Id", idMarca2));
                    Assert.Equal(0, delete);
                }
                catch (SqlException)
                {
                    // Bloqueado por la política: resultado seguro.
                }
            }

            await using var adminFinal = await OpenAdminAsync();
            Assert.Equal(1, await ScalarLongAsync(adminFinal, """
SELECT COUNT(*)
FROM dbo.MarcasClienteAsesor
WHERE Id = @Id AND IdLicencia = 2 AND NombreComercial = @Nombre;
""", ("@Id", idMarca2), ("@Nombre", marca + "-marca2")));
        }
        finally
        {
            await LimpiarAsync(marca);
        }
    }

    // ============================================================
    // EF real + servicios
    // ============================================================

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int idLicencia, int idCampania)
    {
        var userContext = new Mock<IUserContext>();
        userContext.SetupGet(u => u.IdLicencia).Returns(idLicencia);
        userContext.SetupGet(u => u.IdCampaña).Returns(idCampania);
        userContext.SetupGet(u => u.IdUsuario).Returns(1);
        userContext.SetupGet(u => u.UserName).Returns("test-integracion");
        userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
        userContext.SetupGet(u => u.IsAuthenticated).Returns(true);
        return userContext.Object;
    }

    [Fact]
    public async Task ServicioEfSql_MarcaClienteAsesor_CrudAislamientoYActualizacionSinDuplicar()
    {
        var marca = Marca();
        int cliente1;
        int cliente2;
        try
        {
            await using (var admin = await OpenAdminAsync())
            {
                cliente1 = await InsertarClienteAsync(admin, 1, marca + "-cliente1");
                cliente2 = await InsertarClienteAsync(admin, 1, marca + "-cliente2");
            }

            var accessor1 = new TenantScopeAccessor();
            using (accessor1.BeginScope(new TenantScope(1, 1, 1, "test-integracion", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor1);
                var service = new MarcaAsesorService(
                    new UnitOfWork(context),
                    NullLogger<ServiceBase<MarcaAsesor>>.Instance,
                    CrearUserContext(1, 1));

                var guardado = await service.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = marca + "-marca",
                    ColorPrimario = "#abc",
                    TextoPie = "Pie integración"
                }, cliente1);
                Assert.True(guardado.Success, guardado.ErrorMessage);
                Assert.Equal(cliente1, guardado.Data!.IdClienteAsesor);
                Assert.Equal("#AABBCC", guardado.Data.ColorPrimario);

                var licencia = await service.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = marca + "-licencia"
                });
                Assert.True(licencia.Success, licencia.ErrorMessage);

                var logo = await service.GuardarLogoAsync(PngValido, "image/png", "logo.png", cliente1);
                Assert.True(logo.Success, logo.ErrorMessage);
                Assert.True(logo.Data!.TieneLogo);

                var leido = await service.ObtenerMarcaAsync(cliente1);
                Assert.True(leido.Success);
                Assert.Equal(marca + "-marca", leido.Data!.NombreComercial);
                Assert.True(leido.Data.TieneLogo);

                var otroCliente = await service.ObtenerMarcaAsync(cliente2);
                Assert.True(otroCliente.Success);
                Assert.Equal(string.Empty, otroCliente.Data!.NombreComercial);

                var actualizado = await service.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = marca + "-marca-v2"
                }, cliente1);
                Assert.True(actualizado.Success, actualizado.ErrorMessage);

                var fila = await context.MarcasClienteAsesor.AsNoTracking()
                    .SingleAsync(m => m.IdClienteAsesor == cliente1);
                Assert.Equal(1, fila.IdLicencia);
                Assert.Equal(marca + "-marca-v2", fila.NombreComercial);
                Assert.All(
                    await context.MarcasAsesor.AsNoTracking()
                        .Where(m => m.IdLicencia == 1 && m.NombreComercial.StartsWith(marca))
                        .ToListAsync(),
                    m => Assert.Equal(marca + "-licencia", m.NombreComercial));
            }

            // Licencia 2 no ve ni puede escribir la marca del cliente de la licencia 1.
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor2);
                var service = new MarcaAsesorService(
                    new UnitOfWork(context),
                    NullLogger<ServiceBase<MarcaAsesor>>.Instance,
                    CrearUserContext(2, 2));

                var obtenerAjeno = await service.ObtenerMarcaAsync(cliente1);
                Assert.False(obtenerAjeno.Success);
                Assert.Equal("NOT_FOUND", obtenerAjeno.ErrorCode);

                var guardarAjeno = await service.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = marca + "-hack"
                }, cliente1);
                Assert.False(guardarAjeno.Success);
                Assert.Equal("NOT_FOUND", guardarAjeno.ErrorCode);

                Assert.False(await context.MarcasClienteAsesor
                    .AnyAsync(m => m.NombreComercial.StartsWith(marca)));
            }

            await using (var admin = await OpenAdminAsync())
            {
                Assert.Equal(1, await ScalarLongAsync(admin,
                    "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE IdClienteAsesor = @Id AND IdLicencia = 1 AND NombreComercial = @Nombre;",
                    ("@Id", cliente1), ("@Nombre", marca + "-marca-v2")));
                Assert.Equal(1, await ScalarLongAsync(admin,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE IdLicencia = 1 AND NombreComercial = @Nombre;",
                    ("@Nombre", marca + "-licencia")));
                Assert.Equal(0, await ScalarLongAsync(admin,
                    "SELECT COUNT(*) FROM dbo.MarcasClienteAsesor WHERE NombreComercial = @Nombre;",
                    ("@Nombre", marca + "-hack")));
            }
        }
        finally
        {
            await LimpiarAsync(marca);
        }
    }
}
