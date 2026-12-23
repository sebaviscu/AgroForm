using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class ReporteCompartidoIntegrationTests
{
    private static readonly byte[] PngValido = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

    private readonly SqlServerFixture _fixture;

    public ReporteCompartidoIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static string Marca() => "it-" + Guid.NewGuid().ToString("N")[..16];

    private static string HashToken(string token)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string TokenHash(string semilla)
    {
        var hash = HashToken(semilla);
        return hash.Length == 64 ? hash : hash.PadRight(64, '0');
    }

    private static async Task<int> InsertarMarcaAsync(
        SqlConnection connection,
        int idLicencia,
        string nombre,
        byte[]? logo = null)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.MarcasAsesor
    (IdLicencia, NombreComercial, EmailContacto, TelefonoContacto, LogoContenido, LogoContentType, LogoVersion,
     RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES
    (@IdLicencia, @Nombre, N'asesor@test.local', N'+54 11 5555-1234', @Logo, @LogoContentType, N'v1',
     GETDATE(), N'test-integracion');
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Nombre", nombre);
        var logoParam = command.Parameters.Add("@Logo", System.Data.SqlDbType.VarBinary);
        logoParam.Value = (object?)logo ?? DBNull.Value;
        command.Parameters.AddWithValue("@LogoContentType", logo != null ? "image/png" : DBNull.Value);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> InsertarEnlaceAsync(
        SqlConnection connection,
        int idLicencia,
        int idCampania,
        string tokenHash,
        DateTime? fechaExpiracion = null,
        bool revocado = false)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.ReportesCompartidos
    (IdLicencia, IdCampania, TokenHash, FechaCreacion, FechaExpiracion, DiasVigencia, Revocado,
     FechaRevocacion, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES
    (@IdLicencia, @IdCampania, @TokenHash, GETDATE(), @FechaExpiracion, 30, @Revocado,
     @FechaRevocacion, GETDATE(), N'test-integracion');
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@IdCampania", idCampania);
        command.Parameters.AddWithValue("@TokenHash", tokenHash);
        command.Parameters.AddWithValue("@FechaExpiracion", fechaExpiracion ?? DateTime.Now.AddDays(30));
        command.Parameters.AddWithValue("@Revocado", revocado);
        var fechaRevocacion = command.Parameters.Add("@FechaRevocacion", System.Data.SqlDbType.DateTime2);
        fechaRevocacion.Value = revocado ? DateTime.Now : DBNull.Value;
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task LimpiarPorMarcaAsync(SqlConnection admin, string marca)
    {
        await ExecuteAsync(admin, "DELETE FROM dbo.ReportesCompartidos WHERE RegistrationUser = N'test-integracion';");
        await ExecuteAsync(admin, "DELETE FROM dbo.MarcasAsesor WHERE NombreComercial LIKE @Patron;", ("@Patron", marca + "%"));
    }

    // ============================================================
    // Esquema / scripts
    // ============================================================

    [Fact]
    public async Task Esquema_TablasMarcaYReporteCompartido_ColumnasFksIndicesYPoliticaRls()
    {
        await using var connection = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(connection, "SELECT CASE WHEN OBJECT_ID(N'dbo.MarcasAsesor', N'U') IS NULL THEN 0 ELSE 1 END;"));
        Assert.Equal(1, await ScalarLongAsync(connection, "SELECT CASE WHEN OBJECT_ID(N'dbo.ReportesCompartidos', N'U') IS NULL THEN 0 ELSE 1 END;"));

        var marcasColumnas = await ReadColumnasAsync(connection, "MarcasAsesor");
        AssertColumna(marcasColumnas, "Id", "int", nullable: false);
        AssertColumna(marcasColumnas, "IdLicencia", "int", nullable: false);
        AssertColumna(marcasColumnas, "NombreComercial", "nvarchar", nullable: false, maxLength: 150);
        AssertColumna(marcasColumnas, "EmailContacto", "nvarchar", nullable: true, maxLength: 256);
        AssertColumna(marcasColumnas, "TelefonoContacto", "nvarchar", nullable: true, maxLength: 50);
        AssertColumna(marcasColumnas, "LogoContenido", "varbinary", nullable: true);
        AssertColumna(marcasColumnas, "LogoContentType", "nvarchar", nullable: true, maxLength: 50);
        AssertColumna(marcasColumnas, "LogoVersion", "nvarchar", nullable: true, maxLength: 64);
        AssertColumna(marcasColumnas, "RegistrationDate", "datetime", nullable: true);
        AssertColumna(marcasColumnas, "RegistrationUser", "nvarchar", nullable: true, maxLength: 150);
        AssertColumna(marcasColumnas, "ModificationDate", "datetime", nullable: true);
        AssertColumna(marcasColumnas, "ModificationUser", "nvarchar", nullable: true, maxLength: 150);

        var reportesColumnas = await ReadColumnasAsync(connection, "ReportesCompartidos");
        AssertColumna(reportesColumnas, "Id", "int", nullable: false);
        AssertColumna(reportesColumnas, "IdLicencia", "int", nullable: false);
        AssertColumna(reportesColumnas, "IdCampania", "int", nullable: false);
        AssertColumna(reportesColumnas, "TokenHash", "nvarchar", nullable: false, maxLength: 64);
        AssertColumna(reportesColumnas, "FechaCreacion", "datetime2", nullable: false);
        AssertColumna(reportesColumnas, "FechaExpiracion", "datetime2", nullable: false);
        AssertColumna(reportesColumnas, "DiasVigencia", "int", nullable: false);
        AssertColumna(reportesColumnas, "Revocado", "bit", nullable: false);
        AssertColumna(reportesColumnas, "FechaRevocacion", "datetime2", nullable: true);
        AssertColumna(reportesColumnas, "RegistrationDate", "datetime", nullable: true);
        AssertColumna(reportesColumnas, "RegistrationUser", "nvarchar", nullable: true, maxLength: 150);

        var cierreColumnas = await ReadColumnasAsync(connection, "ReporteCierreCampania");
        AssertColumna(cierreColumnas, "MargenBrutoARS", "decimal", nullable: true);
        AssertColumna(cierreColumnas, "MargenBrutoUSD", "decimal", nullable: true);
        AssertColumna(cierreColumnas, "RentabilidadProyectada", "decimal", nullable: true);
        AssertColumna(cierreColumnas, "PrecioConfigurado", "bit", nullable: false);
        AssertColumna(cierreColumnas, "MargenDisponible", "bit", nullable: false);
        AssertColumna(cierreColumnas, "MensajeMargen", "nvarchar", nullable: true, maxLength: 300);

        var marcasFks = await ReadFksAsync(connection, "MarcasAsesor");
        Assert.True(marcasFks.TryGetValue("FK_MarcasAsesor_Licencias", out var fkMarcasLicencias));
        Assert.Equal("Licencias", fkMarcasLicencias!.Tabla);
        Assert.Equal("CASCADE", fkMarcasLicencias.AccionBorrado);

        var reportesFks = await ReadFksAsync(connection, "ReportesCompartidos");
        Assert.True(reportesFks.TryGetValue("FK_ReportesCompartidos_Licencias", out var fkReportesLicencias));
        Assert.Equal("Licencias", fkReportesLicencias!.Tabla);
        Assert.Equal("CASCADE", fkReportesLicencias.AccionBorrado);
        Assert.True(reportesFks.TryGetValue("FK_ReportesCompartidos_Campanias", out var fkReportesCampanias));
        Assert.Equal("Campanias", fkReportesCampanias!.Tabla);
        Assert.Equal("NO_ACTION", fkReportesCampanias.AccionBorrado);
        Assert.True(reportesFks.TryGetValue("FK_ReportesCompartidos_Campanias_Tenant", out var fkTenant));
        Assert.Equal("Campanias", fkTenant!.Tabla);

        var marcasIndices = await ReadIndicesAsync(connection, "MarcasAsesor");
        Assert.True(marcasIndices.TryGetValue("UX_MarcasAsesor_IdLicencia", out var uxMarca));
        Assert.True(uxMarca!.Unico);

        var reportesIndices = await ReadIndicesAsync(connection, "ReportesCompartidos");
        Assert.True(reportesIndices.TryGetValue("UX_ReportesCompartidos_TokenHash", out var uxToken));
        Assert.True(uxToken!.Unico);
        Assert.True(reportesIndices.TryGetValue("IX_ReportesCompartidos_IdLicencia", out var ixLicencia));
        Assert.False(ixLicencia!.Unico);
        Assert.True(reportesIndices.TryGetValue("IX_ReportesCompartidos_IdLicencia_IdCampania", out var ixCompuesto));
        Assert.False(ixCompuesto!.Unico);

        foreach (var tabla in new[] { "MarcasAsesor", "ReportesCompartidos" })
        {
            var predicados = await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(@Tabla) AND pol.is_enabled = 1;
""", ("@Tabla", "dbo." + tabla));
            Assert.Equal(4, predicados);

            var bloqueosDelete = await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(@Tabla)
  AND pol.is_enabled = 1
  AND sp.predicate_type = 1 AND sp.operation = 4;
""", ("@Tabla", "dbo." + tabla));
            Assert.Equal(1, bloqueosDelete);
        }
    }

    [Fact]
    public async Task MigracionIncremental_Reaplicada_NoFallaYPreservaLasTablasEIndices()
    {
        var script = ReadScript("migracion_2026_12.sql")
            .Replace("AgroForm", new SqlConnectionStringBuilder(_fixture.AdminConnectionString).InitialCatalog, StringComparison.Ordinal);

        await using var connection = await OpenAdminAsync();
        await ExecuteScriptAsync(connection, script);
        await ExecuteScriptAsync(connection, script);

        Assert.True((await ReadIndicesAsync(connection, "MarcasAsesor")).ContainsKey("UX_MarcasAsesor_IdLicencia"));
        var indices = await ReadIndicesAsync(connection, "ReportesCompartidos");
        Assert.True(indices.ContainsKey("UX_ReportesCompartidos_TokenHash"));
        Assert.True(indices.ContainsKey("IX_ReportesCompartidos_IdLicencia"));
        Assert.True(indices.ContainsKey("IX_ReportesCompartidos_IdLicencia_IdCampania"));
        var cierreColumnas = await ReadColumnasAsync(connection, "ReporteCierreCampania");
        Assert.True(cierreColumnas.ContainsKey("MargenBrutoARS"));
        Assert.True(cierreColumnas.ContainsKey("MargenDisponible"));
        Assert.True(cierreColumnas.ContainsKey("MensajeMargen"));
    }

    [Fact]
    public async Task MigracionIncremental_DesdeEsquemaPrevio_CreaMarcasYReportesCompartidos()
    {
        var dbName = "AgroForm_MigCompartido_" + Guid.NewGuid().ToString("N")[..8];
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

                // Esquema previo mínimo (sin MarcasAsesor ni ReportesCompartidos).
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

                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT CASE WHEN OBJECT_ID(N'dbo.MarcasAsesor', N'U') IS NULL THEN 0 ELSE 1 END;"));
                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT CASE WHEN OBJECT_ID(N'dbo.ReportesCompartidos', N'U') IS NULL THEN 0 ELSE 1 END;"));
                Assert.True((await ReadIndicesAsync(connection, "MarcasAsesor")).ContainsKey("UX_MarcasAsesor_IdLicencia"));
                var indices = await ReadIndicesAsync(connection, "ReportesCompartidos");
                Assert.True(indices.ContainsKey("UX_ReportesCompartidos_TokenHash"));
                Assert.True(indices.ContainsKey("IX_ReportesCompartidos_IdLicencia"));
                Assert.True(indices.ContainsKey("IX_ReportesCompartidos_IdLicencia_IdCampania"));

                // Reaplicar la migración no falla ni duplica objetos.
                await ExecuteScriptAsync(connection, script);
                Assert.True((await ReadIndicesAsync(connection, "ReportesCompartidos")).ContainsKey("UX_ReportesCompartidos_TokenHash"));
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
    // RLS sobre las tablas nuevas
    // ============================================================

    [Fact]
    public async Task TablasNuevas_Rls_FiltraPorLicenciaYRespetaSystemScope()
    {
        var marca = Marca();
        var tokenPropio = TokenHash(marca + "-propio");
        var tokenAjeno = TokenHash(marca + "-ajeno");

        await using var admin = await OpenAdminAsync();
        try
        {
            var idMarcaPropia = await InsertarMarcaAsync(admin, 1, marca + "-marca-propia", PngValido);
            var idMarcaAjena = await InsertarMarcaAsync(admin, 2, marca + "-marca-ajena");
            var idEnlacePropio = await InsertarEnlaceAsync(admin, 1, 1, tokenPropio);
            var idEnlaceAjeno = await InsertarEnlaceAsync(admin, 2, 2, tokenAjeno);

            await using (var app = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE NombreComercial LIKE @Patron;", ("@Patron", marca + "%")));
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE Id = @Id;", ("@Id", idMarcaPropia)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE Id = @Id;", ("@Id", idMarcaAjena)));

                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE TokenHash = @Token;", ("@Token", tokenPropio)));
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE Id = @Id;", ("@Id", idEnlacePropio)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE Id = @Id;", ("@Id", idEnlaceAjeno)));
            }

            await using (var app = await OpenAppAsync(2))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE Id = @Id;", ("@Id", idMarcaAjena)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE Id = @Id;", ("@Id", idMarcaPropia)));
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE Id = @Id;", ("@Id", idEnlaceAjeno)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE Id = @Id;", ("@Id", idEnlacePropio)));
            }

            await using (var app = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE NombreComercial LIKE @Patron;", ("@Patron", marca + "%")));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE TokenHash = @Token;", ("@Token", tokenPropio)));
            }

            // El login de aplicación no salta RLS solo con EsSistema = 1.
            await using (var app = await OpenAppAsync(1, sistema: true))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE NombreComercial LIKE @Patron;", ("@Patron", marca + "%")));
            }

            // El login de sistema con scope ve ambas licencias.
            await using (var system = await OpenSystemAsync())
            {
                await SetContextAsync(system, null, sistema: true);
                Assert.Equal(2, await ScalarLongAsync(system,
                    "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE NombreComercial LIKE @Patron;", ("@Patron", marca + "%")));
                Assert.Equal(2, await ScalarLongAsync(system,
                    "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE TokenHash IN (@T1, @T2);",
                    ("@T1", tokenPropio), ("@T2", tokenAjeno)));
            }
        }
        finally
        {
            await LimpiarPorMarcaAsync(admin, marca);
        }
    }

    [Fact]
    public async Task TablasNuevas_Rls_RechazaInsertCruzadoYNoModificaNiBorraFilasAjenas()
    {
        var marca = Marca();
        var tokenPropio = TokenHash(marca + "-propio");
        var tokenAjeno = TokenHash(marca + "-ajeno");

        await using var admin = await OpenAdminAsync();
        try
        {
            await InsertarMarcaAsync(admin, 2, marca + "-marca-ajena");
            var idEnlaceAjeno = await InsertarEnlaceAsync(admin, 2, 2, tokenAjeno);

            await using (var app = await OpenAppAsync(1))
            {
                // Alta cruzada: el BLOCK AFTER INSERT de RLS la rechaza.
                await Assert.ThrowsAsync<SqlException>(() =>
                    InsertarMarcaAsync(app, 2, marca + "-cruzada"));
                await Assert.ThrowsAsync<SqlException>(() =>
                    InsertarEnlaceAsync(app, 2, 2, TokenHash(marca + "-cruzado")));

                // UPDATE/DELETE de filas ajenas: el FILTER las oculta (0 filas).
                Assert.Equal(0, await ExecuteAsync(app,
                    "UPDATE dbo.MarcasAsesor SET NombreComercial = N'x' WHERE IdLicencia = 2;"));
                Assert.Equal(0, await ExecuteAsync(app,
                    "DELETE FROM dbo.MarcasAsesor WHERE IdLicencia = 2;"));
                Assert.Equal(0, await ExecuteAsync(app,
                    "UPDATE dbo.ReportesCompartidos SET Revocado = 1 WHERE Id = @Id;", ("@Id", idEnlaceAjeno)));
                Assert.Equal(0, await ExecuteAsync(app,
                    "DELETE FROM dbo.ReportesCompartidos WHERE Id = @Id;", ("@Id", idEnlaceAjeno)));

                // Alta y borrado propios funcionan.
                using var transaction = app.BeginTransaction();
                try
                {
                    await using var insertMarca = app.CreateCommand();
                    insertMarca.Transaction = transaction;
                    insertMarca.CommandText = """
INSERT INTO dbo.MarcasAsesor (IdLicencia, NombreComercial) VALUES (1, @Nombre);
DELETE FROM dbo.MarcasAsesor WHERE NombreComercial = @Nombre;
""";
                    insertMarca.Parameters.AddWithValue("@Nombre", marca + "-propia");
                    Assert.Equal(2, await insertMarca.ExecuteNonQueryAsync());

                    await using var insertEnlace = app.CreateCommand();
                    insertEnlace.Transaction = transaction;
                    insertEnlace.CommandText = """
INSERT INTO dbo.ReportesCompartidos
    (IdLicencia, IdCampania, TokenHash, FechaCreacion, FechaExpiracion, DiasVigencia, Revocado)
VALUES (1, 1, @Token, GETDATE(), DATEADD(day, 30, GETDATE()), 30, 0);
DELETE FROM dbo.ReportesCompartidos WHERE TokenHash = @Token;
""";
                    insertEnlace.Parameters.AddWithValue("@Token", tokenPropio);
                    Assert.Equal(2, await insertEnlace.ExecuteNonQueryAsync());

                    transaction.Rollback();
                }
                finally
                {
                    transaction.Dispose();
                }
            }

            // Las filas ajenas quedaron intactas.
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MarcasAsesor WHERE NombreComercial = @Nombre;", ("@Nombre", marca + "-marca-ajena")));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ReportesCompartidos WHERE Id = @Id AND Revocado = 0;", ("@Id", idEnlaceAjeno)));
        }
        finally
        {
            await LimpiarPorMarcaAsync(admin, marca);
        }
    }

    [Fact]
    public async Task IndicesUnicosYFkCompuesta_RechazanDuplicadosYCruces()
    {
        var marca = Marca();
        var token = TokenHash(marca + "-token");

        await using var admin = await OpenAdminAsync();
        try
        {
            await InsertarMarcaAsync(admin, 1, marca + "-marca");
            var exMarca = await Assert.ThrowsAsync<SqlException>(() =>
                InsertarMarcaAsync(admin, 1, marca + "-duplicada"));
            Assert.Contains("UX_MarcasAsesor_IdLicencia", exMarca.Message, StringComparison.Ordinal);

            await InsertarEnlaceAsync(admin, 1, 1, token);
            var exToken = await Assert.ThrowsAsync<SqlException>(() =>
                InsertarEnlaceAsync(admin, 1, 1, token));
            Assert.Contains("UX_ReportesCompartidos_TokenHash", exToken.Message, StringComparison.Ordinal);

            await using var app = await OpenAppAsync(1);
            var exFk = await Assert.ThrowsAsync<SqlException>(() =>
                InsertarEnlaceAsync(app, 1, 2, TokenHash(marca + "-cruzado")));
            Assert.Contains("FK_ReportesCompartidos_Campanias_Tenant", exFk.Message, StringComparison.Ordinal);
        }
        finally
        {
            await LimpiarPorMarcaAsync(admin, marca);
        }
    }

    // ============================================================
    // EF Core real + servicios + PDF con marca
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

    private async Task<int> InsertarReporteAsync(
        int idLicencia,
        int idCampania,
        string marca,
        decimal? margenBrutoARS = null,
        decimal? margenBrutoUSD = null,
        decimal? rentabilidadProyectada = null,
        bool precioConfigurado = false,
        bool margenDisponible = false,
        string? mensajeMargen = null)
    {
        var accessor = new TenantScopeAccessor();
        using (accessor.BeginSystemScope("seed reporte de cierre integración"))
        {
            await using var context = CrearContexto(accessor);
            var existentes = await context.ReportesCierreCampania
                .IgnoreQueryFilters()
                .Where(r => r.IdLicencia == idLicencia && r.IdCampania == idCampania)
                .Select(r => r.Id)
                .ToListAsync();
            if (existentes.Count > 0)
            {
                context.ReportesCierreCampania.RemoveRange(
                    await context.ReportesCierreCampania.IgnoreQueryFilters()
                        .Where(r => existentes.Contains(r.Id))
                        .ToListAsync());
            }

            var reporte = new ReporteCierreCampania
            {
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                NombreCampania = marca + " Campaña",
                FechaInicio = DateTime.Today.AddMonths(-6),
                FechaFin = DateTime.Today,
                FechaCreacion = DateTime.Today,
                SuperficieTotalHa = 10m,
                ToneladasProducidas = 35m,
                RendimientoPromedioHa = 3.5m,
                MargenBrutoARS = margenBrutoARS,
                MargenBrutoUSD = margenBrutoUSD,
                RentabilidadProyectada = rentabilidadProyectada,
                PrecioConfigurado = precioConfigurado,
                MargenDisponible = margenDisponible,
                MensajeMargen = mensajeMargen,
                ResumenPorCultivoJson = "[]",
                ResumenPorCampoJson = "[]",
                ResumenPorLoteJson = "[]",
                ResumenAcopioJson = "[]",
                GastosPorCategoriaJson = "[]"
            };
            context.ReportesCierreCampania.Add(reporte);
            await context.SaveChangesAsync();
            return reporte.Id;
        }
    }

    private async Task LimpiarIntegracionAsync(string marca)
    {
        await using var admin = await OpenAdminAsync();
        await LimpiarPorMarcaAsync(admin, marca);
        await ExecuteAsync(admin, "DELETE FROM dbo.ReporteCierreCampania WHERE NombreCampania LIKE @Patron;", ("@Patron", marca + "%"));
    }

    [Fact]
    public async Task ServiciosConEfYSqlReal_CreaMarcaYEnlaceCompartidoConAislamientoYRevocacion()
    {
        var marca = Marca();
        string? tokenEnClaro = null;
        var idEnlaceCreado = 0;

        try
        {
            var idReportePropio = await InsertarReporteAsync(
                1, 1, marca + "-propio",
                margenBrutoARS: 5000m,
                margenBrutoUSD: 50m,
                rentabilidadProyectada: 25m,
                precioConfigurado: true,
                margenDisponible: true);
            await InsertarReporteAsync(2, 2, marca + "-ajeno");

            // 1. Marca del asesor: alta, logo y lectura en la licencia 1.
            var accessor1 = new TenantScopeAccessor();
            using (accessor1.BeginScope(new TenantScope(1, 1, 1, "test-integracion", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor1);
                var unitOfWork = new UnitOfWork(context);
                var marcaService = new MarcaAsesorService(
                    unitOfWork,
                    NullLogger<ServiceBase<MarcaAsesor>>.Instance,
                    CrearUserContext(1, 1));

                var guardado = await marcaService.GuardarAsync(new MarcaAsesorDto
                {
                    NombreComercial = marca + " Propio",
                    EmailContacto = "propio@test.local",
                    TelefonoContacto = "+54 11 5555-1234"
                });
                Assert.True(guardado.Success, guardado.ErrorMessage);

                var logo = await marcaService.GuardarLogoAsync(PngValido, "image/png", "logo.png");
                Assert.True(logo.Success, logo.ErrorMessage);
                Assert.True(logo.Data!.TieneLogo);
                Assert.False(string.IsNullOrWhiteSpace(logo.Data.LogoVersion));

                var leido = await marcaService.ObtenerMarcaAsync();
                Assert.True(leido.Success);
                Assert.Equal(marca + " Propio", leido.Data!.NombreComercial);
                Assert.True(leido.Data.TieneLogo);

                var logoLeido = await marcaService.ObtenerLogoAsync();
                Assert.True(logoLeido.Success);
                Assert.Equal(PngValido, logoLeido.Data!.Contenido);
                Assert.Equal("image/png", logoLeido.Data.ContentType);

                // 2. Enlace compartido para la campaña 1 con reporte de cierre.
                var config = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["App:PublicBaseUrl"] = "https://integration.test",
                        ["ReporteCompartido:ExpiracionDias"] = "30"
                    })
                    .Build();
                var reporteCompartidoService = new ReporteCompartidoService(
                    unitOfWork,
                    NullLogger<ServiceBase<ReporteCompartido>>.Instance,
                    CrearUserContext(1, 1),
                    accessor1,
                    config,
                    new PdfService());

                var creado = await reporteCompartidoService.CrearAsync(1, null, null);
                Assert.True(creado.Success, creado.ErrorMessage);
                tokenEnClaro = creado.Data!.Token;
                idEnlaceCreado = creado.Data.Id;
                Assert.StartsWith("https://integration.test/ReporteCompartido/Ver/", creado.Data.Url);
                Assert.Equal(30, creado.Data.DiasVigencia);

                var enlaceDb = await context.ReportesCompartidos.AsNoTracking()
                    .SingleAsync(r => r.Id == creado.Data.Id);
                Assert.Equal(1, enlaceDb.IdLicencia);
                Assert.Equal(1, enlaceDb.IdCampania);
                Assert.Equal(HashToken(tokenEnClaro), enlaceDb.TokenHash);
                Assert.NotEqual(tokenEnClaro, enlaceDb.TokenHash);
                Assert.Equal(idReportePropio, await context.ReportesCierreCampania.AsNoTracking()
                    .Where(r => r.IdCampania == 1)
                    .Select(r => r.Id)
                    .SingleAsync());
            }

            // La licencia 2 no ve la marca ni el enlace de la licencia 1.
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor2);
                Assert.False(await context.MarcasAsesor.AnyAsync());
                Assert.False(await context.ReportesCompartidos.AnyAsync());
            }

            // 3. Acceso público sin tenant activo: resuelve por hash y filtra por licencia/campaña.
            var accessorAnonimo = new TenantScopeAccessor();
            await using (var context = CrearContexto(accessorAnonimo))
            {
                var service = new ReporteCompartidoService(
                    new UnitOfWork(context),
                    NullLogger<ServiceBase<ReporteCompartido>>.Instance,
                    CrearUserContext(1, 1),
                    accessorAnonimo,
                    new ConfigurationBuilder().Build(),
                    new PdfService());

                var publico = await service.ObtenerParaVerAsync(tokenEnClaro);
                Assert.True(publico.Success, publico.ErrorMessage);
                var dto = publico.Data!;
                Assert.Equal(marca + " Propio", dto.Marca.NombreComercial);
                Assert.StartsWith("data:image/png;base64,", dto.Marca.LogoDataUri);
                Assert.Equal(10m, dto.SuperficieTotalHa);
                Assert.Equal(35m, dto.ToneladasProducidas);
                Assert.True(dto.PrecioConfigurado);
                Assert.True(dto.MargenDisponible);
                Assert.Equal(5000m, dto.MargenBrutoARS);
                Assert.Equal(50m, dto.MargenBrutoUSD);
                Assert.Equal(25m, dto.RentabilidadProyectada);
                Assert.Null(dto.MensajeMargen);

                // PDF real con marca del asesor y margen.
                var pdf = await service.ObtenerPdfAsync(tokenEnClaro);
                Assert.True(pdf.Success, pdf.ErrorMessage);
                Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, pdf.Data!.Take(4));
                var textoPdf = ExtraerTextoCompleto(pdf.Data);
                Assert.Contains(marca + " Propio", textoPdf);
                Assert.Contains("Generado por el Sistema de Gestión RindeCampo", textoPdf);
                Assert.Contains("MARGEN Y RENTABILIDAD", textoPdf);

                // 4. Revocación: el enlace deja de funcionar.
                using (accessorAnonimo.BeginScope(new TenantScope(1, 1, 1, "test-integracion", esSuperAdmin: false)))
                {
                    // Usamos el servicio con scope de la licencia 1 para revocar.
                    await using var contextRevocar = CrearContexto(accessorAnonimo);
                    var revocarService = new ReporteCompartidoService(
                        new UnitOfWork(contextRevocar),
                        NullLogger<ServiceBase<ReporteCompartido>>.Instance,
                        CrearUserContext(1, 1),
                        accessorAnonimo,
                        new ConfigurationBuilder().Build(),
                        new PdfService());
                    var revocado = await revocarService.RevocarAsync(idEnlaceCreado);
                    Assert.True(revocado.Success, revocado.ErrorMessage);
                }

                var despuesRevocar = await service.ObtenerParaVerAsync(tokenEnClaro);
                Assert.False(despuesRevocar.Success);
                Assert.Equal("NOT_FOUND", despuesRevocar.ErrorCode);
                var pdfRevocado = await service.ObtenerPdfAsync(tokenEnClaro);
                Assert.False(pdfRevocado.Success);
                Assert.Equal("NOT_FOUND", pdfRevocado.ErrorCode);
            }
        }
        finally
        {
            await LimpiarIntegracionAsync(marca);
        }
    }

    // ============================================================
    // Helpers de lectura de esquema y scripts
    // ============================================================

    private static string ExtraerTextoCompleto(byte[] pdfBytes)
    {
        using var reader = new PdfReader(new MemoryStream(pdfBytes));
        using var pdf = new PdfDocument(reader);
        var texto = new StringBuilder();
        for (int pagina = 1; pagina <= pdf.GetNumberOfPages(); pagina++)
        {
            texto.AppendLine(PdfTextExtractor.GetTextFromPage(pdf.GetPage(pagina)));
        }
        return texto.ToString();
    }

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
            fks[reader.GetString(0)] = new FkEsquema(reader.GetString(1), reader.GetString(2));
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
            indices[reader.GetString(0)] = new IndiceEsquema(reader.GetBoolean(1), reader.GetBoolean(2));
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

        throw new FileNotFoundException($"No se encontró Script SQL/{fileName}");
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
