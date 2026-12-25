using System.Data;
using System.Security.Claims;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class AdjuntoOperacionIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public AdjuntoOperacionIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static async Task<string?> ScalarStringAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? null : Convert.ToString(result);
    }

    private static async Task<Dictionary<string, string>> LeerColumnasAsync(
        SqlConnection connection,
        string tabla)
    {
        var columnas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var command = connection.CreateCommand();
        command.CommandText = """
SELECT COLUMN_NAME, DATA_TYPE + '|' + IS_NULLABLE + '|' + ISNULL(CAST(CHARACTER_MAXIMUM_LENGTH AS VARCHAR(20)), '')
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = N'dbo' AND TABLE_NAME = @Tabla;
""";
        command.Parameters.AddWithValue("@Tabla", tabla);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            columnas[reader.GetString(0)] = reader.GetString(1);
        return columnas;
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int licencia = 1, int campania = 1, string userName = "adjunto-it")
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(licencia);
        mock.SetupGet(u => u.IdCampaña).Returns(campania);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns(userName);
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        return mock.Object;
    }

    private static byte[] JpegBytes(int length = 32, byte relleno = 0x11)
    {
        var baseBytes = new byte[]
        {
            0xFF, 0xD8,
            0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x10,
            0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
            0xFF, 0xD9
        };
        if (length <= baseBytes.Length)
            return baseBytes;

        var bytes = new byte[length];
        Buffer.BlockCopy(baseBytes, 0, bytes, 0, baseBytes.Length);
        for (var i = baseBytes.Length; i < bytes.Length; i++)
            bytes[i] = relleno;
        return bytes;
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

    private static async Task ExecuteScriptAsync(string connectionString, string script)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await ExecuteScriptAsync(connection, script);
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

    // ============================================================
    // Esquema / scripts
    // ============================================================

    [Fact]
    public async Task Esquema_AdjuntoOperacion_TablaColumnasFkIndicesYPoliticaRls()
    {
        await using var admin = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT CASE WHEN OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NULL THEN 0 ELSE 1 END;
"""));

        var columnas = await LeerColumnasAsync(admin, "AdjuntoOperacion");
        Assert.Equal("int|NO|", columnas["Id"]);
        Assert.Equal("int|NO|", columnas["IdLicencia"]);
        Assert.Equal("nvarchar|NO|20", columnas["TipoEntidad"]);
        Assert.Equal("int|NO|", columnas["IdEntidad"]);
        Assert.Equal("nvarchar|NO|255", columnas["NombreArchivo"]);
        Assert.Equal("nvarchar|NO|100", columnas["ContentType"]);
        Assert.Equal("int|NO|", columnas["TamanoBytes"]);
        Assert.Equal("varbinary|NO|-1", columnas["Contenido"]);
        Assert.Equal("datetime|YES|", columnas["RegistrationDate"]);
        Assert.Equal("nvarchar|YES|150", columnas["RegistrationUser"]);
        Assert.Equal("datetime|YES|", columnas["ModificationDate"]);
        Assert.Equal("nvarchar|YES|150", columnas["ModificationUser"]);

        var fk = await ScalarStringAsync(admin, """
SELECT OBJECT_NAME(fk.referenced_object_id) + '|' + fk.delete_referential_action_desc
FROM sys.foreign_keys fk
WHERE fk.parent_object_id = OBJECT_ID(N'dbo.AdjuntoOperacion')
  AND fk.name = N'FK_AdjuntoOperacion_Licencias';
""");
        Assert.Equal("Licencias|CASCADE", fk);

        var ux = await ScalarStringAsync(admin, """
SELECT CAST(i.is_unique AS VARCHAR(5)) + '|' + CAST(i.has_filter AS VARCHAR(5))
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.AdjuntoOperacion')
  AND i.name = N'UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad';
""");
        Assert.Equal("1|0", ux);

        var ix = await ScalarStringAsync(admin, """
SELECT CAST(i.is_unique AS VARCHAR(5)) + '|' + CAST(i.has_filter AS VARCHAR(5))
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.AdjuntoOperacion')
  AND i.name = N'IX_AdjuntoOperacion_IdLicencia';
""");
        Assert.Equal("0|0", ix);

        var predicados = await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.AdjuntoOperacion') AND pol.is_enabled = 1;
""");
        Assert.Equal(4, predicados);

        var bloqueosDelete = await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.AdjuntoOperacion')
  AND pol.is_enabled = 1
  AND sp.predicate_type = 1 AND sp.operation = 4;
""");
        Assert.Equal(1, bloqueosDelete);
    }

    [Fact]
    public async Task MigracionIncremental_CreaTablaEIndicesCuandoFaltanYEsIdempotente()
    {
        var dbName = "AgroForm_MigAdjunto_" + Guid.NewGuid().ToString("N")[..8];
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

            var baseScript = ReadScript("base_datos.sql")
                .Replace("AgroForm", dbName, StringComparison.Ordinal);
            await ExecuteScriptAsync(masterConnectionString, baseScript);

            await using (var connection = new SqlConnection(tempConnectionString))
            {
                await connection.OpenAsync();
                await ExecuteAsync(connection, "DROP TABLE dbo.AdjuntoOperacion;");
                Assert.Equal(0, await ScalarLongAsync(connection, """
SELECT CASE WHEN OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NULL THEN 0 ELSE 1 END;
"""));

                var migration = ReadScript("migracion_2026_12.sql")
                    .Replace("AgroForm", dbName, StringComparison.Ordinal);
                await ExecuteScriptAsync(connection, migration);
                await ExecuteScriptAsync(connection, migration);

                Assert.Equal(1, await ScalarLongAsync(connection, """
SELECT CASE WHEN OBJECT_ID(N'dbo.AdjuntoOperacion', N'U') IS NULL THEN 0 ELSE 1 END;
"""));
                var indices = await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.indexes
WHERE object_id = OBJECT_ID(N'dbo.AdjuntoOperacion')
  AND name IN (N'UX_AdjuntoOperacion_IdLicencia_TipoEntidad_IdEntidad', N'IX_AdjuntoOperacion_IdLicencia');
""");
                Assert.Equal(2, indices);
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
    // Servicio con EF + SQL real
    // ============================================================

    [Fact]
    public async Task ServicioAdjunto_ConEfYSqlReal_SubeReemplazaDescargaBorraYAislaPorLicencia()
    {
        var marca = "adjunto-it-" + Guid.NewGuid().ToString("N")[..8];
        await using var admin = await OpenAdminAsync();
        long idTipoActividad = 0;
        long idCiclo = 0;
        long idSiembra = 0;
        long idAdjuntoAjeno = 0;

        try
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

            idTipoActividad = await ScalarLongAsync(admin, """
INSERT INTO dbo.TiposActividad (Nombre, Icono, ColorIcono)
OUTPUT INSERTED.Id
VALUES (N'Siembra', N'siembra', N'#4CAF50');
""");

            var idCultivo = await ScalarLongAsync(admin, """
SELECT TOP 1 Id FROM dbo.Cultivos WHERE Nombre = N'Cultivo global';
""");
            Assert.True(idCultivo > 0);

            idCiclo = await ScalarLongAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (1, 1, @IdCultivo, 1, GETDATE());
""", ("@IdCultivo", idCultivo));

            idSiembra = await ScalarLongAsync(admin, """
INSERT INTO dbo.Siembras
    (IdCampania, IdLicencia, Fecha, Observacion, IdLote, IdTipoActividad, IdCultivo, IdMoneda, IdCicloCultivo, Superficie)
OUTPUT INSERTED.Id
VALUES (1, 1, GETDATE(), @Observacion, 1, @IdTipoActividad, @IdCultivo, 1, @IdCiclo, 10);
""", ("@Observacion", marca), ("@IdTipoActividad", idTipoActividad),
                ("@IdCultivo", idCultivo), ("@IdCiclo", idCiclo));

            var accessor = new TenantScopeAccessor();
            var userContext = CrearUserContext();

            using var scope = accessor.BeginScope(new TenantScope(1, 1, 1, "adjunto-it", esSuperAdmin: false));
            await using var context = CrearContexto(accessor);
            var servicio = new AdjuntoOperacionService(
                new UnitOfWork(context),
                NullLogger<AdjuntoOperacionService>.Instance,
                userContext,
                new ConfigurationBuilder().Build());

            var bytes1 = JpegBytes(32, 0x11);
            var subida1 = await servicio.SubirAsync(
                "siembra", (int)idSiembra, "foto1.jpg", "image/jpeg",
                new MemoryStream(bytes1), bytes1.Length);
            Assert.True(subida1.Success, subida1.ErrorMessage);
            Assert.True(subida1.Data!.Id > 0);

            var bytes2 = JpegBytes(40, 0x22);
            var subida2 = await servicio.SubirAsync(
                "SIEMBRA", (int)idSiembra, "foto2.jpg", "image/jpeg; charset=binary",
                new MemoryStream(bytes2), bytes2.Length);
            Assert.True(subida2.Success, subida2.ErrorMessage);
            Assert.Equal(subida1.Data.Id, subida2.Data!.Id);
            Assert.Equal("foto2.jpg", subida2.Data.NombreArchivo);

            var obtenido = await servicio.ObtenerPorOperacionAsync("siembra", (int)idSiembra);
            Assert.True(obtenido.Success);
            Assert.NotNull(obtenido.Data);
            Assert.Equal(subida1.Data.Id, obtenido.Data!.Id);

            var descarga = await servicio.DescargarAsync(subida1.Data.Id);
            Assert.True(descarga.Success);
            Assert.Equal(bytes2, descarga.Data!.Contenido);
            Assert.Equal("image/jpeg", descarga.Data.ContentType);
            Assert.Equal("foto2.jpg", descarga.Data.NombreArchivo);

            var fila = await ScalarStringAsync(admin, """
SELECT CAST(IdLicencia AS VARCHAR(10)) + '|' + TipoEntidad + '|' + CAST(IdEntidad AS VARCHAR(20)) + '|' +
       NombreArchivo + '|' + ContentType + '|' + CAST(TamanoBytes AS VARCHAR(20)) + '|' +
       CAST(DATALENGTH(Contenido) AS VARCHAR(20)) + '|' + ISNULL(RegistrationUser, '')
FROM dbo.AdjuntoOperacion WHERE Id = @Id;
""", ("@Id", subida1.Data.Id));
            Assert.Equal($"1|siembra|{idSiembra}|foto2.jpg|image/jpeg|{bytes2.Length}|{bytes2.Length}|adjunto-it", fila);

            // Fila ajena (licencia 2) insertada por administración con context de sistema.
            idAdjuntoAjeno = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (2, N'siembra', @IdSiembra, N'ajena.jpg', N'image/jpeg', 3, 0xFFD8FF, GETDATE(), N'otro');
""", ("@IdSiembra", idSiembra));

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", subida1.Data.Id)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoAjeno)));

            var descargaAjena = await servicio.DescargarAsync((int)idAdjuntoAjeno);
            Assert.False(descargaAjena.Success);
            Assert.Equal("NOT_FOUND", descargaAjena.ErrorCode);

            var eliminarAjena = await servicio.EliminarAsync((int)idAdjuntoAjeno);
            Assert.False(eliminarAjena.Success);
            Assert.Equal("NOT_FOUND", eliminarAjena.ErrorCode);
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoAjeno)));

            var eliminarPropia = await servicio.EliminarAsync(subida1.Data.Id);
            Assert.True(eliminarPropia.Success);
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", subida1.Data.Id)));

            // Otra licencia no puede validar la operación de la licencia 1.
            var accessor2 = new TenantScopeAccessor();
            using var scope2 = accessor2.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false));
            await using var context2 = CrearContexto(accessor2);
            var servicio2 = new AdjuntoOperacionService(
                new UnitOfWork(context2),
                NullLogger<AdjuntoOperacionService>.Instance,
                CrearUserContext(2, 2, "otro"),
                new ConfigurationBuilder().Build());
            var intentoAjeno = await servicio2.SubirAsync(
                "siembra", (int)idSiembra, "intruso.jpg", "image/jpeg",
                new MemoryStream(bytes1), bytes1.Length);
            Assert.False(intentoAjeno.Success);
            Assert.Equal("NOT_FOUND", intentoAjeno.ErrorCode);
        }
        finally
        {
            await ExecuteAsync(admin,
                "DELETE FROM dbo.AdjuntoOperacion WHERE IdEntidad = @IdSiembra AND TipoEntidad = N'siembra';",
                ("@IdSiembra", idSiembra));
            if (idSiembra > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Siembras WHERE Id = @Id;", ("@Id", idSiembra));
            if (idCiclo > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.CicloCultivos WHERE Id = @Id;", ("@Id", idCiclo));
            if (idTipoActividad > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.TiposActividad WHERE Id = @Id;", ("@Id", idTipoActividad));
        }
    }

    [Fact]
    public async Task EliminarLaborYGasto_BorraAdjuntosEnTransaccionYAislaOtraLicencia()
    {
        var marca = "adj-elim-" + Guid.NewGuid().ToString("N")[..8];
        await using var admin = await OpenAdminAsync();
        long idTipoActividad = 0;
        long idCiclo = 0;
        long idSiembra = 0;
        long idGasto = 0;
        long idAdjuntoSiembra = 0;
        long idAdjuntoGasto = 0;
        long idAdjuntoAjeno = 0;
        long idAdjuntoHuerfano = 0;

        try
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

            idTipoActividad = await ScalarLongAsync(admin, """
INSERT INTO dbo.TiposActividad (Nombre, Icono, ColorIcono)
OUTPUT INSERTED.Id
VALUES (N'Siembra', N'siembra', N'#4CAF50');
""");
            var idCultivo = await ScalarLongAsync(admin, """
SELECT TOP 1 Id FROM dbo.Cultivos WHERE Nombre = N'Cultivo global';
""");
            Assert.True(idCultivo > 0);

            idCiclo = await ScalarLongAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (1, 1, @IdCultivo, 1, GETDATE());
""", ("@IdCultivo", idCultivo));
            idSiembra = await ScalarLongAsync(admin, """
INSERT INTO dbo.Siembras
    (IdCampania, IdLicencia, Fecha, Observacion, IdLote, IdTipoActividad, IdCultivo, IdMoneda, IdCicloCultivo, Superficie)
OUTPUT INSERTED.Id
VALUES (1, 1, GETDATE(), @Observacion, 1, @IdTipoActividad, @IdCultivo, 1, @IdCiclo, 10);
""", ("@Observacion", marca + "-siembra"), ("@IdTipoActividad", idTipoActividad),
                ("@IdCultivo", idCultivo), ("@IdCiclo", idCiclo));
            idGasto = await ScalarLongAsync(admin, """
INSERT INTO dbo.Gastos (TipoGasto, Observacion, Fecha, Costo, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (1, @Observacion, GETDATE(), 25, 1, 1, 1);
""", ("@Observacion", marca + "-gasto"));

            var accessorSubida = new TenantScopeAccessor();
            using (accessorSubida.BeginScope(new TenantScope(1, 1, 1, "adjunto-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorSubida);
                var adjuntoService = new AdjuntoOperacionService(
                    new UnitOfWork(context),
                    NullLogger<AdjuntoOperacionService>.Instance,
                    CrearUserContext(),
                    new ConfigurationBuilder().Build());
                var bytes = JpegBytes(32, 0x33);
                var subidaSiembra = await adjuntoService.SubirAsync(
                    "siembra", (int)idSiembra, marca + "-siembra.jpg", "image/jpeg",
                    new MemoryStream(bytes), bytes.Length);
                Assert.True(subidaSiembra.Success, subidaSiembra.ErrorMessage);
                idAdjuntoSiembra = subidaSiembra.Data!.Id;

                var subidaGasto = await adjuntoService.SubirAsync(
                    "gasto", (int)idGasto, marca + "-gasto.jpg", "image/jpeg",
                    new MemoryStream(bytes), bytes.Length);
                Assert.True(subidaGasto.Success, subidaGasto.ErrorMessage);
                idAdjuntoGasto = subidaGasto.Data!.Id;
            }

            idAdjuntoAjeno = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (2, N'siembra', @IdSiembra, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE(), N'otro');
""", ("@IdSiembra", idSiembra), ("@Nombre", marca + "-ajena.jpg"));
            idAdjuntoHuerfano = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (1, N'siembra', 999999, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE(), N'adjunto-it');
""", ("@Nombre", marca + "-huerfana.jpg"));

            var accessorEliminar = new TenantScopeAccessor();
            using (accessorEliminar.BeginScope(new TenantScope(1, 1, 1, "adjunto-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorEliminar);
                var user = CrearUserContext();
                var stockMock = new Mock<IStockService>();
                stockMock
                    .Setup(s => s.RevertirConsumoLaborAsync((int)idSiembra, (int)TipoActividadEnum.Siembra))
                    .ReturnsAsync(OperationResult.SuccessResult());
                var actividadService = new ActividadService(
                    NullLogger<ActividadService>.Instance,
                    user,
                    new UnitOfWork(context),
                    context,
                    stockMock.Object);

                var eliminarLabor = await actividadService.EliminarActividadAsync(
                    (int)idSiembra, TipoActividadEnum.Siembra);
                Assert.True(eliminarLabor.Success, eliminarLabor.ErrorMessage);

                var gastoService = new GastoService(
                    new UnitOfWork(context),
                    NullLogger<GastoService>.Instance,
                    user);
                var eliminarGasto = await gastoService.DeleteAsync((int)idGasto);
                Assert.True(eliminarGasto.Success, eliminarGasto.ErrorMessage);
            }

            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoSiembra)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoGasto)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoAjeno)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoHuerfano)));

            var accessorDescarga = new TenantScopeAccessor();
            using (accessorDescarga.BeginScope(new TenantScope(1, 1, 1, "adjunto-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorDescarga);
                var adjuntoService = new AdjuntoOperacionService(
                    new UnitOfWork(context),
                    NullLogger<AdjuntoOperacionService>.Instance,
                    CrearUserContext(),
                    new ConfigurationBuilder().Build());

                var descargarEliminado = await adjuntoService.DescargarAsync((int)idAdjuntoSiembra);
                Assert.False(descargarEliminado.Success);
                Assert.Equal("NOT_FOUND", descargarEliminado.ErrorCode);

                var descargarHuerfano = await adjuntoService.DescargarAsync((int)idAdjuntoHuerfano);
                Assert.False(descargarHuerfano.Success);
                Assert.Equal("NOT_FOUND", descargarHuerfano.ErrorCode);

                var obtenerHuerfano = await adjuntoService.ObtenerPorOperacionAsync(
                    TiposAdjuntoOperacion.Siembra, 999999);
                Assert.True(obtenerHuerfano.Success);
                Assert.Null(obtenerHuerfano.Data);
            }
        }
        finally
        {
            await ExecuteAsync(admin,
                "DELETE FROM dbo.AdjuntoOperacion WHERE NombreArchivo LIKE @Patron;",
                ("@Patron", marca + "%"));
            if (idGasto > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Gastos WHERE Id = @Id;", ("@Id", idGasto));
            if (idSiembra > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Siembras WHERE Id = @Id;", ("@Id", idSiembra));
            if (idCiclo > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.CicloCultivos WHERE Id = @Id;", ("@Id", idCiclo));
            if (idTipoActividad > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.TiposActividad WHERE Id = @Id;", ("@Id", idTipoActividad));
        }
    }

    // ============================================================
    // RLS sobre AdjuntoOperacion
    // ============================================================

    [Fact]
    public async Task AdjuntoOperacion_Rls_FiltraYAislaPorLicencia()
    {
        var marca = "rls-adj-" + Guid.NewGuid().ToString("N")[..8];
        await using var admin = await OpenAdminAsync();
        long idPropio = 0;
        long idAjeno = 0;

        try
        {
            idPropio = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (1, N'siembra', 1, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE(), N'test');
""", ("@Nombre", marca + "-propia"));
            idAjeno = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (2, N'siembra', 2, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE(), N'test');
""", ("@Nombre", marca + "-ajena"));

            await using (var app = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE NombreArchivo LIKE @Patron;",
                    ("@Patron", marca + "%")));
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idPropio)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAjeno)));

                var exInsert = await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(app, """
INSERT INTO dbo.AdjuntoOperacion (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido)
VALUES (2, N'siembra', 999, N'intrusa.jpg', N'image/jpeg', 3, 0xFFD8FF);
"""));
                Assert.DoesNotContain("UX_AdjuntoOperacion", exInsert.Message, StringComparison.Ordinal);

                var actualizadas = await ExecuteAsync(app,
                    "UPDATE dbo.AdjuntoOperacion SET NombreArchivo = N'hackeada.jpg' WHERE Id = @Id;",
                    ("@Id", idAjeno));
                Assert.Equal(0, actualizadas);

                var borradas = await ExecuteAsync(app,
                    "DELETE FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAjeno));
                Assert.Equal(0, borradas);
            }

            await using (var app = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE NombreArchivo LIKE @Patron;",
                    ("@Patron", marca + "%")));
            }

            await using (var system = await OpenSystemAsync())
            {
                Assert.Equal(2, await ScalarLongAsync(system,
                    "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE NombreArchivo LIKE @Patron;",
                    ("@Patron", marca + "%")));
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id AND NombreArchivo = @Nombre;",
                ("@Id", idAjeno), ("@Nombre", marca + "-ajena")));
        }
        finally
        {
            await ExecuteAsync(admin,
                "DELETE FROM dbo.AdjuntoOperacion WHERE NombreArchivo LIKE @Patron;",
                ("@Patron", marca + "%"));
        }
    }
}
