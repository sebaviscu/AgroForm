using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Moq;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class PrecioGranoIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public PrecioGranoIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, null, sistema: true);
        return connection;
    }

    private async Task<SqlConnection> OpenSystemAsync()
    {
        var connection = new SqlConnection(_fixture.SystemConnectionString);
        await connection.OpenAsync();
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

    private static async Task AsegurarMonedaAsync(SqlConnection admin)
    {
        await ExecuteAsync(admin, """
IF NOT EXISTS (SELECT 1 FROM dbo.Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.Monedas ON;
    INSERT INTO dbo.Monedas (Id, Codigo, Nombre, Simbolo, TipoCambioReferencia)
    VALUES (1, N'ARS', N'Peso Argentino', N'$', 1);
    SET IDENTITY_INSERT dbo.Monedas OFF;
END
""");
    }

    private static decimal MarcaPrecio() =>
        500000m + Random.Shared.Next(1, 400000) + 0.25m;

    private static async Task<int> InsertarPrecioAsync(
        SqlConnection connection,
        int idLicencia,
        int idCampania,
        int idCultivo,
        int idMoneda,
        decimal marca)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.PreciosGrano
    (IdLicencia, IdCampania, IdCultivo, IdMoneda, PrecioTonelada, PrecioToneladaARS, PrecioToneladaUSD,
     FechaVigencia, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES
    (@IdLicencia, @IdCampania, @IdCultivo, @IdMoneda, @Marca, @Marca, 250.5, '2026-12-22', GETDATE(), N'test-integracion');
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@IdCampania", idCampania);
        command.Parameters.AddWithValue("@IdCultivo", idCultivo);
        command.Parameters.AddWithValue("@IdMoneda", idMoneda);
        command.Parameters.AddWithValue("@Marca", marca);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task LimpiarPorMarcaAsync(SqlConnection admin, decimal marca)
    {
        await ExecuteAsync(admin, "DELETE FROM dbo.PreciosGrano WHERE PrecioTonelada = @Marca;", ("@Marca", marca));
    }

    // ============================================================
    // Esquema / script RLS
    // ============================================================

    [Fact]
    public async Task Esquema_PreciosGrano_TablaColumnasFksIndicesYPoliticaRls()
    {
        await using var connection = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(connection, """
SELECT CASE WHEN OBJECT_ID(N'dbo.PreciosGrano', N'U') IS NULL THEN 0 ELSE 1 END;
"""));

        var columnas = await ReadColumnasAsync(connection, "PreciosGrano");
        AssertColumna(columnas, "Id", "int", nullable: false);
        AssertColumna(columnas, "IdLicencia", "int", nullable: false);
        AssertColumna(columnas, "IdCampania", "int", nullable: false);
        AssertColumna(columnas, "IdCultivo", "int", nullable: false);
        AssertColumna(columnas, "IdMoneda", "int", nullable: false);
        AssertColumna(columnas, "PrecioTonelada", "decimal", nullable: false);
        AssertColumna(columnas, "PrecioToneladaARS", "decimal", nullable: false);
        AssertColumna(columnas, "PrecioToneladaUSD", "decimal", nullable: false);
        AssertColumna(columnas, "FechaVigencia", "date", nullable: false);
        AssertColumna(columnas, "RegistrationDate", "datetime", nullable: true);
        AssertColumna(columnas, "RegistrationUser", "nvarchar", nullable: true, maxLength: 150);
        AssertColumna(columnas, "ModificationDate", "datetime", nullable: true);
        AssertColumna(columnas, "ModificationUser", "nvarchar", nullable: true, maxLength: 150);

        var fks = await ReadFksAsync(connection, "PreciosGrano");
        Assert.True(fks.TryGetValue("FK_PreciosGrano_Licencias", out var fkLicencias));
        Assert.Equal("Licencias", fkLicencias!.Tabla);
        Assert.Equal("CASCADE", fkLicencias.AccionBorrado);
        Assert.True(fks.TryGetValue("FK_PreciosGrano_Campanias", out var fkCampanias));
        Assert.Equal("Campanias", fkCampanias!.Tabla);
        Assert.Equal("NO_ACTION", fkCampanias.AccionBorrado);
        Assert.True(fks.TryGetValue("FK_PreciosGrano_Cultivos", out var fkCultivos));
        Assert.Equal("Cultivos", fkCultivos!.Tabla);
        Assert.Equal("NO_ACTION", fkCultivos.AccionBorrado);
        Assert.True(fks.TryGetValue("FK_PreciosGrano_Monedas", out var fkMonedas));
        Assert.Equal("Monedas", fkMonedas!.Tabla);
        Assert.Equal("NO_ACTION", fkMonedas.AccionBorrado);
        Assert.True(fks.TryGetValue("FK_PreciosGrano_Campanias_Tenant", out var fkCampaniasTenant));
        Assert.Equal("Campanias", fkCampaniasTenant!.Tabla);

        var indices = await ReadIndicesAsync(connection, "PreciosGrano");
        Assert.True(indices.TryGetValue("UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo", out var ux));
        Assert.True(ux!.Unico);
        Assert.True(indices.TryGetValue("IX_PreciosGrano_IdLicencia", out var ixLicencia));
        Assert.False(ixLicencia!.Unico);
        Assert.True(indices.TryGetValue("IX_PreciosGrano_IdLicencia_IdCampania", out var ixCompuesto));
        Assert.False(ixCompuesto!.Unico);

        var predicados = await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.PreciosGrano') AND pol.is_enabled = 1;
""");
        Assert.Equal(4, predicados);

        var bloqueosDelete = await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.PreciosGrano')
  AND pol.is_enabled = 1
  AND sp.predicate_type = 1 AND sp.operation = 4;
""");
        Assert.Equal(1, bloqueosDelete);
    }

    [Fact]
    public async Task MigracionIncremental_Reaplicada_NoFallaYPreservaLosIndices()
    {
        var script = ReadScript("migracion_2026_12.sql")
            .Replace("AgroForm", new SqlConnectionStringBuilder(_fixture.AdminConnectionString).InitialCatalog, StringComparison.Ordinal);

        await using var connection = await OpenAdminAsync();
        await ExecuteScriptAsync(connection, script);
        await ExecuteScriptAsync(connection, script);

        var indices = await ReadIndicesAsync(connection, "PreciosGrano");
        Assert.True(indices.ContainsKey("UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo"));
        Assert.True(indices.ContainsKey("IX_PreciosGrano_IdLicencia"));
        Assert.True(indices.ContainsKey("IX_PreciosGrano_IdLicencia_IdCampania"));
    }

    [Fact]
    public async Task MigracionIncremental_DesdeEsquemaPrevio_CreaTablaIndicesYPermiteInsertar()
    {
        var dbName = "AgroForm_MigPrecio_" + Guid.NewGuid().ToString("N")[..8];
        var masterConnectionString = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
        {
            InitialCatalog = "master"
        }.ConnectionString;
        var tempConnectionString = new SqlConnectionStringBuilder(_fixture.AdminConnectionString)
        {
            InitialCatalog = dbName
        }.ConnectionString;

        try
        {
            await using (var master = new SqlConnection(masterConnectionString))
            {
                await master.OpenAsync();
                await ExecuteAsync(master, $"CREATE DATABASE [{dbName}];");
            }

            await using (var connection = new SqlConnection(tempConnectionString))
            {
                await connection.OpenAsync();

                // Esquema previo m�nimo (sin PreciosGrano) con las tablas que
                // referencian las migraciones y las FKs de la tabla nueva.
                await ExecuteAsync(connection, """
CREATE TABLE dbo.Licencias (
    Id INT NOT NULL PRIMARY KEY,
    NombreContacto NVARCHAR(100) NULL
);
CREATE TABLE dbo.Campanias (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL
);
CREATE TABLE dbo.Cultivos (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NULL
);
CREATE TABLE dbo.Monedas (
    Id INT NOT NULL PRIMARY KEY
);
CREATE TABLE dbo.Usuarios (
    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdLicencia INT NULL,
    Email NVARCHAR(256) NOT NULL,
    EmailConfirmed BIT NOT NULL CONSTRAINT DF_Usuarios_EmailConfirmed DEFAULT 0
);
CREATE TABLE dbo.EstadosFenologicos (
    Id INT NOT NULL PRIMARY KEY,
    IdCultivo INT NOT NULL
);
CREATE TABLE dbo.Lotes (
    Id INT NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL
);
CREATE TABLE dbo.LotesGeometria (
    Id INT NOT NULL PRIMARY KEY,
    IdLote INT NOT NULL
);
CREATE TABLE dbo.ReporteCierreCampania (
    Id INT NOT NULL PRIMARY KEY
);
CREATE TABLE dbo.RegistrosClima (
    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    IdLicencia INT NOT NULL,
    IdCampania INT NOT NULL,
    Fecha DATETIME NOT NULL,
    Milimetros DECIMAL(10,2) NOT NULL,
    IdCampo INT NOT NULL,
    TipoClima INT NOT NULL,
    Observaciones NVARCHAR(MAX) NULL,
    RegistrationDate DATETIME NULL,
    RegistrationUser NVARCHAR(150) NULL,
    ModificationDate DATETIME NULL,
    ModificationUser NVARCHAR(150) NULL
);
INSERT INTO dbo.Licencias (Id) VALUES (1);
INSERT INTO dbo.Campanias (Id, IdLicencia) VALUES (1, 1);
INSERT INTO dbo.Cultivos (Id, IdLicencia) VALUES (1, 1);
INSERT INTO dbo.Monedas (Id) VALUES (1);
""");

                var script = ReadScript("migracion_2026_12.sql")
                    .Replace("AgroForm", dbName, StringComparison.Ordinal);
                await ExecuteScriptAsync(connection, script);
                await ExecuteAsync(connection, "SET NOCOUNT OFF; SET XACT_ABORT OFF;");

                var index = await ReadIndicesAsync(connection, "PreciosGrano");
                Assert.True(index.TryGetValue("UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo", out var ux));
                Assert.True(ux!.Unico);
                Assert.True(index.ContainsKey("IX_PreciosGrano_IdLicencia"));
                Assert.True(index.ContainsKey("IX_PreciosGrano_IdLicencia_IdCampania"));

                await InsertarPrecioAsync(connection, 1, 1, 1, 1, 777777.77m);
                Assert.Equal(1, await ScalarLongAsync(connection, "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE PrecioTonelada = 777777.77;"));

                // Reaplicar no duplica ni borra datos.
                await ExecuteScriptAsync(connection, script);
                Assert.Equal(1, await ScalarLongAsync(connection, "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE PrecioTonelada = 777777.77;"));
            }
        }
        finally
        {
            SqlConnection.ClearAllPools();
            try
            {
                await using var master = new SqlConnection(masterConnectionString);
                await master.OpenAsync();
                await ExecuteAsync(master, $"""
IF DB_ID(N'{dbName}') IS NOT NULL
BEGIN
    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [{dbName}];
END
""");
            }
            catch
            {
                // La limpieza no debe ocultar el resultado del test.
            }
        }
    }

    // ============================================================
    // RLS sobre PreciosGrano
    // ============================================================

    [Fact]
    public async Task PreciosGrano_Rls_FiltraPorLicenciaYRespetaSystemScope()
    {
        var marca = MarcaPrecio();

        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);
        try
        {
            var idPropio = await InsertarPrecioAsync(admin, 1, 1, 1, 1, marca);
            var idAjeno = await InsertarPrecioAsync(admin, 2, 2, 3, 1, marca);
            Assert.True(idPropio > 0);
            Assert.True(idAjeno > 0);

            await using (var app = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE PrecioTonelada = @Marca;", ("@Marca", marca)));
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE Id = @Id;", ("@Id", idPropio)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE Id = @Id;", ("@Id", idAjeno)));
            }

            await using (var app = await OpenAppAsync(2))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE Id = @Id;", ("@Id", idAjeno)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE Id = @Id;", ("@Id", idPropio)));
            }

            await using (var app = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE PrecioTonelada = @Marca;", ("@Marca", marca)));
            }

            // El login de aplicaci�n no salta RLS solo con EsSistema = 1.
            await using (var app = await OpenAppAsync(1, sistema: true))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE PrecioTonelada = @Marca;", ("@Marca", marca)));
            }

            // El login de sistema con scope ve ambas licencias.
            await using (var system = await OpenSystemAsync())
            {
                await SetContextAsync(system, null, sistema: true);
                Assert.Equal(2, await ScalarLongAsync(system,
                    "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE PrecioTonelada = @Marca;", ("@Marca", marca)));
            }
        }
        finally
        {
            await LimpiarPorMarcaAsync(admin, marca);
        }
    }

    [Fact]
    public async Task PreciosGrano_Rls_RechazaInsertCruzadoYNoModificaNiBorraFilasAjenas()
    {
        var marca = MarcaPrecio();

        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);
        try
        {
            var idPropio = await InsertarPrecioAsync(admin, 1, 1, 1, 1, marca);
            var idAjeno = await InsertarPrecioAsync(admin, 2, 2, 3, 1, marca);

            await using (var app = await OpenAppAsync(1))
            {
                // Alta para otra licencia con FK valida: el BLOCK AFTER INSERT de RLS la rechaza.
                var exInsert = await Assert.ThrowsAsync<SqlException>(() =>
                    InsertarPrecioAsync(app, 2, 2, 1, 1, marca + 1));
                Assert.DoesNotContain("UX_PreciosGrano", exInsert.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("FK_PreciosGrano", exInsert.Message, StringComparison.Ordinal);
                Assert.Equal(0, await ScalarLongAsync(admin, """
SELECT COUNT(*) FROM dbo.PreciosGrano
WHERE IdLicencia = 2 AND IdCampania = 2 AND IdCultivo = 1 AND PrecioTonelada = @Marca;
""", ("@Marca", marca + 1)));

                // UPDATE de fila ajena: el FILTER la oculta (0 filas) y el BLOCK la protege.
                var actualizadas = await ExecuteAsync(app, """
UPDATE dbo.PreciosGrano SET PrecioToneladaUSD = 99999 WHERE Id = @Id;
""", ("@Id", idAjeno));
                Assert.Equal(0, actualizadas);

                // DELETE de fila ajena: el FILTER la oculta (0 filas) y el BLOCK la protege.
                var borradas = await ExecuteAsync(app,
                    "DELETE FROM dbo.PreciosGrano WHERE Id = @Id;", ("@Id", idAjeno));
                Assert.Equal(0, borradas);

                // Alta/borrado de la licencia propia funciona.
                using var transaction = app.BeginTransaction();
                try
                {
                    await using var insert = app.CreateCommand();
                    insert.Transaction = transaction;
                    insert.CommandText = """
INSERT INTO dbo.PreciosGrano
    (IdLicencia, IdCampania, IdCultivo, IdMoneda, PrecioTonelada, PrecioToneladaARS, PrecioToneladaUSD, FechaVigencia)
VALUES (1, 1, 2, 1, @Marca, @Marca, 100, '2026-12-23');
""";
                    insert.Parameters.AddWithValue("@Marca", marca + 2);
                    Assert.Equal(1, await insert.ExecuteNonQueryAsync());

                    await using var delete = app.CreateCommand();
                    delete.Transaction = transaction;
                    delete.CommandText = "DELETE FROM dbo.PreciosGrano WHERE PrecioTonelada = @Marca;";
                    delete.Parameters.AddWithValue("@Marca", marca + 2);
                    Assert.Equal(1, await delete.ExecuteNonQueryAsync());

                    transaction.Rollback();
                }
                finally
                {
                    transaction.Dispose();
                }
            }

            // La fila ajena qued� intacta.
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE Id = @Id AND PrecioToneladaUSD = 250.5;", ("@Id", idAjeno)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.PreciosGrano WHERE Id = @Id;", ("@Id", idPropio)));
        }
        finally
        {
            await LimpiarPorMarcaAsync(admin, marca);
        }
    }

    [Fact]
    public async Task PreciosGrano_IndiceUnicoYFkCompuestaDeCampania_RechazanDuplicadosYCruces()
    {
        var marca = MarcaPrecio();

        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);
        try
        {
            await InsertarPrecioAsync(admin, 1, 1, 1, 1, marca);

            var exDuplicado = await Assert.ThrowsAsync<SqlException>(() =>
                InsertarPrecioAsync(admin, 1, 1, 1, 1, marca + 1));
            Assert.Contains("UX_PreciosGrano_IdLicencia_IdCampania_IdCultivo", exDuplicado.Message, StringComparison.Ordinal);

            await using var app = await OpenAppAsync(1);
            var exFk = await Assert.ThrowsAsync<SqlException>(() =>
                InsertarPrecioAsync(app, 1, 2, 2, 1, marca + 2));
            Assert.Contains("FK_PreciosGrano_Campanias_Tenant", exFk.Message, StringComparison.Ordinal);
        }
        finally
        {
            await LimpiarPorMarcaAsync(admin, marca);
        }
    }

    // ============================================================
    // EF Core real + write guard + RLS
    // ============================================================

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private async Task LimpiarPorMarcaSqlAsync(decimal marca)
    {
        await using var admin = await OpenAdminAsync();
        await LimpiarPorMarcaAsync(admin, marca);
    }

    [Fact]
    public async Task PrecioGranoConEf_QueryFilterWriteGuardYAislamientoReal()
    {
        var marca = MarcaPrecio();
        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);

        try
        {
            int idPropio;
            var accessorAlta = new TenantScopeAccessor();
            using (accessorAlta.BeginScope(new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorAlta);
                var precio = new PrecioGrano
                {
                    IdCampania = 1,
                    IdCultivo = 1,
                    IdMoneda = 1,
                    PrecioTonelada = marca,
                    PrecioToneladaARS = marca,
                    PrecioToneladaUSD = 250.5m,
                    FechaVigencia = new DateOnly(2026, 12, 22)
                };
                context.PreciosGrano.Add(precio);
                await context.SaveChangesAsync();

                Assert.True(precio.Id > 0);
                Assert.Equal(1, precio.IdLicencia);
                Assert.Equal("tester", precio.RegistrationUser);
                Assert.NotNull(precio.RegistrationDate);
                idPropio = precio.Id;
            }

            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);
                var precio = await context.PreciosGrano.SingleAsync(p => p.Id == idPropio);
                Assert.Equal(1, precio.IdLicencia);
                Assert.Equal(1, precio.IdCampania);
                Assert.Equal(1, precio.IdCultivo);
                Assert.Equal(1, precio.IdMoneda);
                Assert.Equal(marca, precio.PrecioTonelada);
                Assert.Equal(marca, precio.PrecioToneladaARS);
                Assert.Equal(250.5m, precio.PrecioToneladaUSD);
                Assert.Equal(new DateOnly(2026, 12, 22), precio.FechaVigencia);
            }

            // Otra licencia no ve la fila (query filter + RLS).
            var accessorOtra = new TenantScopeAccessor();
            using (accessorOtra.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorOtra);
                Assert.Null(await context.PreciosGrano.SingleOrDefaultAsync(p => p.Id == idPropio));
            }

            // Alta cruzada desde licencia 1 rechazada por el write guard.
            var accessorCruzado = new TenantScopeAccessor();
            using (accessorCruzado.BeginScope(new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorCruzado);
                context.PreciosGrano.Add(new PrecioGrano
                {
                    IdLicencia = 2,
                    IdCampania = 2,
                    IdCultivo = 3,
                    IdMoneda = 1,
                    PrecioTonelada = marca + 10,
                    PrecioToneladaARS = marca + 10,
                    PrecioToneladaUSD = 10,
                    FechaVigencia = new DateOnly(2026, 12, 22)
                });
                await Assert.ThrowsAsync<TenantViolationException>(() => context.SaveChangesAsync());
            }

            // Fila de otra licencia creada en system scope para probar update/delete cruzados.
            int idAjeno;
            var accessorSistema = new TenantScopeAccessor();
            using (accessorSistema.BeginSystemScope("crear precio de grano de licencia 2"))
            {
                await using var context = CrearContexto(accessorSistema);
                var ajeno = new PrecioGrano
                {
                    IdLicencia = 2,
                    IdCampania = 2,
                    IdCultivo = 3,
                    IdMoneda = 1,
                    PrecioTonelada = marca,
                    PrecioToneladaARS = marca,
                    PrecioToneladaUSD = 250.5m,
                    FechaVigencia = new DateOnly(2026, 12, 22)
                };
                context.PreciosGrano.Add(ajeno);
                await context.SaveChangesAsync();
                idAjeno = ajeno.Id;
            }

            var accessorAjeno = new TenantScopeAccessor();
            using (accessorAjeno.BeginScope(new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)))
            {
                await using (var context = CrearContexto(accessorAjeno))
                {
                    Assert.Null(await context.PreciosGrano.SingleOrDefaultAsync(p => p.Id == idAjeno));
                }

                await using (var context = CrearContexto(accessorAjeno))
                {
                    var ajeno = new PrecioGrano
                    {
                        Id = idAjeno,
                        IdLicencia = 2,
                        IdCampania = 2,
                        IdCultivo = 3,
                        IdMoneda = 1,
                        PrecioTonelada = 1,
                        PrecioToneladaARS = 1,
                        PrecioToneladaUSD = 1,
                        FechaVigencia = new DateOnly(2026, 12, 23)
                    };
                    context.PreciosGrano.Attach(ajeno);
                    context.Entry(ajeno).State = EntityState.Modified;
                    await Assert.ThrowsAsync<TenantViolationException>(() => context.SaveChangesAsync());
                }

                await using (var context = CrearContexto(accessorAjeno))
                {
                    var ajeno = new PrecioGrano
                    {
                        Id = idAjeno,
                        IdLicencia = 2,
                        IdCampania = 2,
                        IdCultivo = 3,
                        IdMoneda = 1,
                        PrecioTonelada = marca,
                        PrecioToneladaARS = marca,
                        PrecioToneladaUSD = 250.5m,
                        FechaVigencia = new DateOnly(2026, 12, 22)
                    };
                    context.PreciosGrano.Attach(ajeno);
                    context.Entry(ajeno).State = EntityState.Deleted;
                    await Assert.ThrowsAsync<TenantViolationException>(() => context.SaveChangesAsync());
                }
            }

            // System scope ve ambas filas; la fila ajena qued� intacta.
            var accessorVerificacion = new TenantScopeAccessor();
            using (accessorVerificacion.BeginSystemScope("verificar precios de grano"))
            {
                await using var context = CrearContexto(accessorVerificacion);
                Assert.True(await context.PreciosGrano.AnyAsync(p => p.Id == idPropio));
                Assert.True(await context.PreciosGrano.AnyAsync(p => p.Id == idAjeno));
                Assert.False(await context.PreciosGrano.AnyAsync(p => p.PrecioTonelada == marca + 10));

                var ajeno = await context.PreciosGrano.SingleAsync(p => p.Id == idAjeno);
                Assert.Equal(2, ajeno.IdLicencia);
                Assert.Equal(marca, ajeno.PrecioTonelada);
                Assert.Equal(250.5m, ajeno.PrecioToneladaUSD);
            }
        }
        finally
        {
            await LimpiarPorMarcaSqlAsync(marca);
        }
    }

    [Fact]
    public async Task ReporteIntegralConEfReal_UsaPrecioConfiguradoYMargen()
    {
        var marca = MarcaPrecio();
        var nombreLote = "Lote IT precio " + Guid.NewGuid().ToString("N")[..8];
        var marcaCosecha = "cosecha-it-" + Guid.NewGuid().ToString("N")[..8];

        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);
        int loteId = 0;
        try
        {
            loteId = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, SuperficieHectareas, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (1, @Nombre, 10, 1, 1);
""", ("@Nombre", nombreLote));
            var cicloId = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, Epoca, FechaInicio)
OUTPUT INSERTED.Id
VALUES (1, @IdLote, 1, 1, NULL, GETDATE());
""", ("@IdLote", loteId));
            await ExecuteAsync(admin, """
INSERT INTO dbo.Cosechas
    (IdCampania, IdLicencia, Fecha, Observacion, IdLote, IdTipoActividad, IdUsuario,
     Rendimiento, SuperficieCosechada, Costo, CostoARS, CostoUSD, IdCultivo, IdMoneda,
     IdCicloCultivo, RegistrationDate, RegistrationUser)
VALUES
    (1, 1, GETDATE(), @Obs, @IdLote, 7, NULL,
     5, 10, 1000, 1000, 100, 1, 1,
     @IdCiclo, GETDATE(), N'test-reporte');
""", ("@Obs", marcaCosecha), ("@IdLote", loteId), ("@IdCiclo", cicloId));
            await InsertarPrecioAsync(admin, 1, 1, 1, 1, marca);

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdCampaña).Returns(1);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("test-reporte");
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IsAuthenticated).Returns(true);

            var openMeteo = new Mock<IOpenMeteoService>();
            openMeteo.Setup(s => s.ObtenerPronosticoAsync(
                    It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((OpenMeteoResponse?)null);
            openMeteo.Setup(s => s.ObtenerPrecipitacionDiariaAsync(
                    It.IsAny<double>(), It.IsAny<double>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<PrecipitacionDiariaDto>>.SuccessResult(new List<PrecipitacionDiariaDto>()));

            var satelite = new Mock<ISateliteService>();
            satelite.Setup(s => s.GetIndicesCampoAsync(It.IsAny<int>(), It.IsAny<int?>()))
                .ReturnsAsync((IndicesSatelitalesLoteDto?)null);

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "test-reporte", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var service = new ReportService(
                    new UnitOfWork(context),
                    NullLogger<ReportService>.Instance,
                    userContext.Object,
                    openMeteo.Object,
                    satelite.Object);

                var result = await service.GetReporteCampoIntegralAsync(1, 1);

                Assert.True(result.Success, result.ErrorMessage);
                var costos = result.Data.CostosRentabilidad;
                Assert.True(costos.PrecioConfigurado);
                Assert.True(costos.MargenDisponible);
                Assert.Null(costos.MensajeMargen);
                Assert.Equal(1000m, costos.CostoTotalARS);
                Assert.Equal(100m, costos.CostoTotalUSD);
                Assert.Equal(50m * marca - 1000m, costos.MargenEstimadoARS);
                Assert.Equal(50m * 250.5m - 100m, costos.MargenEstimadoUSD);
                Assert.Equal(
                    Math.Round((50m * marca - 1000m) / 1000m * 100m, 1),
                    costos.RentabilidadProyectada);
            }
        }
        finally
        {
            await ExecuteAsync(admin, "DELETE FROM dbo.PreciosGrano WHERE PrecioTonelada = @Marca;", ("@Marca", marca));
            if (loteId > 0)
            {
                await ExecuteAsync(admin, """
DELETE FROM dbo.Cosechas WHERE IdLote = @IdLote;
DELETE FROM dbo.CicloCultivos WHERE IdLote = @IdLote;
DELETE FROM dbo.Lotes WHERE Id = @IdLote;
""", ("@IdLote", loteId));
            }
        }
    }

    // ============================================================
    // Helpers de lectura de esquema y scripts
    // ============================================================

    private static async Task<Dictionary<string, ColumnaEsquema>> ReadColumnasAsync(SqlConnection connection, string tabla)
    {
        var columnas = new Dictionary<string, ColumnaEsquema>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = N'dbo' AND TABLE_NAME = @Tabla;
""";
        command.Parameters.AddWithValue("@Tabla", tabla);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var nombre = reader.GetString(0);
            var tipo = reader.GetString(1);
            var nullable = string.Equals(reader.GetString(2).Trim(), "YES", StringComparison.OrdinalIgnoreCase);
            var maxLength = reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetValue(3));
            columnas[nombre] = new ColumnaEsquema(tipo, nullable, maxLength);
        }
        return columnas;
    }

    private static async Task<Dictionary<string, FkEsquema>> ReadFksAsync(SqlConnection connection, string tabla)
    {
        var fks = new Dictionary<string, FkEsquema>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT fk.name, OBJECT_NAME(fk.referenced_object_id), fk.delete_referential_action_desc
FROM sys.foreign_keys fk
WHERE fk.parent_object_id = OBJECT_ID(@Tabla);
""";
        command.Parameters.AddWithValue("@Tabla", "dbo." + tabla);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var nombre = reader.GetString(0);
            fks[nombre] = new FkEsquema(reader.GetString(1), reader.GetString(2));
        }
        return fks;
    }

    private static async Task<Dictionary<string, IndiceEsquema>> ReadIndicesAsync(SqlConnection connection, string tabla)
    {
        var indices = new Dictionary<string, IndiceEsquema>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT i.name, i.is_unique, i.has_filter
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(@Tabla) AND i.name IS NOT NULL;
""";
        command.Parameters.AddWithValue("@Tabla", "dbo." + tabla);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var nombre = reader.GetString(0);
            indices[nombre] = new IndiceEsquema(reader.GetBoolean(1), reader.GetBoolean(2));
        }
        return indices;
    }

    private static void AssertColumna(
        Dictionary<string, ColumnaEsquema> columnas,
        string nombre,
        string tipo,
        bool nullable,
        int? maxLength = null)
    {
        Assert.True(columnas.TryGetValue(nombre, out var columna), $"Falta la columna {nombre}.");
        Assert.Equal(tipo, columna!.Tipo);
        Assert.Equal(nullable, columna.Nullable);
        if (maxLength.HasValue)
            Assert.Equal(maxLength.Value, columna.MaxLength);
    }

    private static string ReadScript(string fileName)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null)
        {
            var candidate = Path.Combine(root.FullName, "Script SQL", fileName);
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);

            root = root.Parent;
        }

        throw new FileNotFoundException($"No se encontr� Script SQL/{fileName}");
    }

    private static async Task ExecuteScriptAsync(SqlConnection connection, string script)
    {
        var batches = Regex.Split(script, @"(?im)^\s*GO\s*$")
            .Where(b => !string.IsNullOrWhiteSpace(b));

        foreach (var batch in batches)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            command.CommandTimeout = 120;
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed record ColumnaEsquema(string Tipo, bool Nullable, int MaxLength);

    private sealed record FkEsquema(string Tabla, string AccionBorrado);

    private sealed record IndiceEsquema(bool Unico, bool TieneFiltro);
}
