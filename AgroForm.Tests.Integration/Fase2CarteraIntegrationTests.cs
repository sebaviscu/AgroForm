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
public sealed class Fase2CarteraIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2CarteraIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static string Marca() => "itc-" + Guid.NewGuid().ToString("N")[..16];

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

    private async Task LimpiarAsync(string marca)
    {
        await using var admin = await OpenAdminAsync();
        await ExecuteAsync(admin, """
UPDATE dbo.Campos SET IdClienteAsesor = NULL
WHERE IdClienteAsesor IN (SELECT Id FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron);
""", ("@Patron", marca + "%"));
        await ExecuteAsync(admin, "DELETE FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron;", ("@Patron", marca + "%"));
        await ExecuteAsync(admin, "DELETE FROM dbo.MarcasAsesor WHERE NombreComercial LIKE @Patron;", ("@Patron", marca + "%"));
    }

    // ============================================================
    // Esquema
    // ============================================================

    [Fact]
    public async Task Esquema_ClientesAsesorCamposYMarca_TieneColumnasYColumnasNuevas()
    {
        await using var admin = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN OBJECT_ID(N'dbo.ClientesAsesor', N'U') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN COL_LENGTH(N'dbo.Campos', N'IdClienteAsesor') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN COL_LENGTH(N'dbo.MarcasAsesor', N'ColorPrimario') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN COL_LENGTH(N'dbo.MarcasAsesor', N'ColorSecundario') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN COL_LENGTH(N'dbo.MarcasAsesor', N'TextoPie') IS NULL THEN 0 ELSE 1 END;"));

        // RLS habilitada sobre ClientesAsesor (4 predicados, incluye bloqueo de DELETE).
        Assert.Equal(4, await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.ClientesAsesor') AND pol.is_enabled = 1;
"""));
        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.ClientesAsesor')
  AND pol.is_enabled = 1
  AND sp.predicate_type = 1 AND sp.operation = 4;
"""));
    }

    // ============================================================
    // RLS sobre ClientesAsesor
    // ============================================================

    [Fact]
    public async Task ClientesAsesor_Rls_FiltraPorLicenciaYRechazaInsertCruzado()
    {
        var marca = Marca();
        await using var admin = await OpenAdminAsync();
        try
        {
            var idPropio = await InsertarClienteAsync(admin, 1, marca + "-propio");
            var idAjeno = await InsertarClienteAsync(admin, 2, marca + "-ajeno");

            await using (var app = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron;", ("@Patron", marca + "%")));
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Id = @Id;", ("@Id", idPropio)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Id = @Id;", ("@Id", idAjeno)));

                // Alta cruzada rechazada por RLS.
                await Assert.ThrowsAsync<SqlException>(() => InsertarClienteAsync(app, 2, marca + "-cruzado"));

                // UPDATE/DELETE de filas ajenas: el FILTER las oculta (0 filas).
                Assert.Equal(0, await ExecuteAsync(app,
                    "UPDATE dbo.ClientesAsesor SET Nombre = N'x' WHERE IdLicencia = 2;"));
                Assert.Equal(0, await ExecuteAsync(app,
                    "DELETE FROM dbo.ClientesAsesor WHERE IdLicencia = 2;"));
            }

            await using (var app = await OpenAppAsync(2))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Id = @Id;", ("@Id", idAjeno)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Id = @Id;", ("@Id", idPropio)));
            }

            await using (var app = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Nombre LIKE @Patron;", ("@Patron", marca + "%")));
            }

            // Las filas ajenas quedaron intactas.
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Nombre = @Nombre;", ("@Nombre", marca + "-ajeno")));
        }
        finally
        {
            await LimpiarAsync(marca);
        }
    }

    // ============================================================
    // EF Core real + servicios de cartera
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
    public async Task ServicioEfSql_ClientesAsesor_CrudAsignacionYAislamiento()
    {
        var marca = Marca();
        int idCliente1;
        int idCliente2;

        try
        {
            // Licencia 1: alta, actualización, asignación/quita de campos y baja lógica.
            var accessor1 = new TenantScopeAccessor();
            using (accessor1.BeginScope(new TenantScope(1, 1, 1, "test-integracion", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor1);
                var service = new ClienteAsesorService(
                    new UnitOfWork(context),
                    NullLogger<ServiceBase<ClienteAsesor>>.Instance,
                    CrearUserContext(1, 1));

                var creado1 = await service.CreateAsync(new ClienteAsesor
                {
                    Nombre = marca + "-uno",
                    CUIT = "20-12345678-9",
                    Email = "uno@test.local"
                });
                Assert.True(creado1.Success, creado1.ErrorMessage);
                idCliente1 = creado1.Data!.Id;

                var creado2 = await service.CreateAsync(new ClienteAsesor
                {
                    Nombre = marca + "-dos"
                });
                Assert.True(creado2.Success, creado2.ErrorMessage);
                idCliente2 = creado2.Data!.Id;

                var actualizado = await service.UpdateAsync(new ClienteAsesor
                {
                    Id = idCliente1,
                    Nombre = marca + "-uno",
                    Contacto = "Contacto editado",
                    Activo = true
                });
                Assert.True(actualizado.Success, actualizado.ErrorMessage);
                Assert.Equal("Contacto editado", actualizado.Data!.Contacto);

                // Campo 1 es de la licencia 1 (seed del fixture).
                var asignado = await service.AsignarCampoAsync(idCliente1, 1);
                Assert.True(asignado.Success, asignado.ErrorMessage);
                Assert.Equal(1, asignado.Data!.CantidadCampos);
                Assert.Equal("Campo propio", asignado.Data.Campos[0].Nombre);

                // Campo 2 es de la licencia 2: no se puede asignar.
                var campoAjeno = await service.AsignarCampoAsync(idCliente1, 2);
                Assert.False(campoAjeno.Success);
                Assert.Equal("NOT_FOUND", campoAjeno.ErrorCode);

                var reasignado = await service.AsignarCampoAsync(idCliente2, 1);
                Assert.True(reasignado.Success, reasignado.ErrorMessage);
                Assert.Equal(1, reasignado.Data!.CantidadCampos);

                var quitado = await service.QuitarCampoAsync(idCliente2, 1);
                Assert.True(quitado.Success, quitado.ErrorMessage);
                Assert.Equal(0, quitado.Data!.CantidadCampos);

                var baja = await service.DeleteAsync(idCliente2);
                Assert.True(baja.Success, baja.ErrorMessage);

                var listado = await service.ListarAsync();
                Assert.True(listado.Success, listado.ErrorMessage);
                Assert.Contains(listado.Data!, c => c.Id == idCliente1 && c.Activo);
                Assert.Contains(listado.Data!, c => c.Id == idCliente2 && !c.Activo);

                var clienteDb = await context.ClientesAsesor.AsNoTracking().FirstAsync(c => c.Id == idCliente1);
                Assert.Equal(1, clienteDb.IdLicencia);
                Assert.Equal(marca + "-uno", clienteDb.Nombre);

                var campoDb = await context.Campos.AsNoTracking().FirstAsync(c => c.Id == 1);
                Assert.Null(campoDb.IdClienteAsesor);
            }

            // Licencia 2: no ve ni modifica clientes de la licencia 1.
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor2);
                var service = new ClienteAsesorService(
                    new UnitOfWork(context),
                    NullLogger<ServiceBase<ClienteAsesor>>.Instance,
                    CrearUserContext(2, 2));

                var obtenerAjeno = await service.ObtenerAsync(idCliente1);
                Assert.False(obtenerAjeno.Success);
                Assert.Equal("NOT_FOUND", obtenerAjeno.ErrorCode);

                var asignarClienteAjeno = await service.AsignarCampoAsync(idCliente1, 2);
                Assert.False(asignarClienteAjeno.Success);
                Assert.Equal("NOT_FOUND", asignarClienteAjeno.ErrorCode);

                var updateAjeno = await service.UpdateAsync(new ClienteAsesor
                {
                    Id = idCliente1,
                    Nombre = marca + "-hack",
                    Activo = true
                });
                Assert.False(updateAjeno.Success);
                Assert.Equal("NOT_FOUND", updateAjeno.ErrorCode);

                var bajaAjena = await service.DeleteAsync(idCliente1);
                Assert.False(bajaAjena.Success);
                Assert.Equal("NOT_FOUND", bajaAjena.ErrorCode);

                var listado = await service.ListarAsync();
                Assert.True(listado.Success);
                Assert.DoesNotContain(listado.Data!, c => c.Id == idCliente1 || c.Id == idCliente2);
            }

            await using var admin = await OpenAdminAsync();
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Id = @Id AND Activo = 1 AND Nombre = @Nombre;",
                ("@Id", idCliente1), ("@Nombre", marca + "-uno")));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ClientesAsesor WHERE Id = @Id AND Activo = 0;", ("@Id", idCliente2)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Campos WHERE Id IN (1, 2) AND IdClienteAsesor IS NOT NULL;"));
        }
        finally
        {
            await LimpiarAsync(marca);
        }
    }

    // ============================================================
    // White label: columnas de marca en SQL real
    // ============================================================

    [Fact]
    public async Task MarcaAsesor_ColumnasDeMarca_PersistenYSeLeenConAislamiento()
    {
        var marca = Marca();
        try
        {
            var accessor1 = new TenantScopeAccessor();
            using (accessor1.BeginScope(new TenantScope(1, 1, 1, "test-integracion", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor1);
                var service = new MarcaAsesorService(
                    new UnitOfWork(context),
                    NullLogger<ServiceBase<MarcaAsesor>>.Instance,
                    CrearUserContext(1, 1));

                var invalida = await service.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = marca + "-invalida",
                    ColorPrimario = "red"
                });
                Assert.False(invalida.Success);
                Assert.Equal("VALIDATION_ERROR", invalida.ErrorCode);

                var guardado = await service.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = marca + "-marca",
                    ColorPrimario = "#abc",
                    ColorSecundario = "#123456",
                    TextoPie = "Pie de integración"
                });
                Assert.True(guardado.Success, guardado.ErrorMessage);
                Assert.Equal("#AABBCC", guardado.Data!.ColorPrimario);
                Assert.Equal("#123456", guardado.Data.ColorSecundario);
                Assert.Equal("Pie de integración", guardado.Data.TextoPie);

                var leido = await service.ObtenerMarcaAsync();
                Assert.True(leido.Success);
                Assert.Equal("#AABBCC", leido.Data!.ColorPrimario);
                Assert.Equal("#123456", leido.Data.ColorSecundario);
                Assert.Equal("Pie de integración", leido.Data.TextoPie);
            }

            await using (var admin = await OpenAdminAsync())
            {
                using var command = admin.CreateCommand();
                command.CommandText = """
SELECT ColorPrimario, ColorSecundario, TextoPie
FROM dbo.MarcasAsesor
WHERE NombreComercial = @Nombre AND IdLicencia = 1;
""";
                command.Parameters.AddWithValue("@Nombre", marca + "-marca");
                await using var reader = await command.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal("#AABBCC", reader.GetString(0));
                Assert.Equal("#123456", reader.GetString(1));
                Assert.Equal("Pie de integración", reader.GetString(2));
            }

            // La licencia 2 no ve la marca de la licencia 1.
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor2);
                var service = new MarcaAsesorService(
                    new UnitOfWork(context),
                    NullLogger<ServiceBase<MarcaAsesor>>.Instance,
                    CrearUserContext(2, 2));

                var leido = await service.ObtenerMarcaAsync();
                Assert.True(leido.Success);
                Assert.Equal(string.Empty, leido.Data!.NombreComercial);
                Assert.Null(leido.Data.ColorPrimario);
            }
        }
        finally
        {
            await LimpiarAsync(marca);
        }
    }
}
