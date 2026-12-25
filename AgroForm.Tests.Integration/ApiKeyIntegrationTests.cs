using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class ApiKeyIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public ApiKeyIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private async Task<SqlConnection> OpenAppAsync(int? idLicencia)
    {
        var connection = new SqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, idLicencia);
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

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    private static async Task<string> ScalarStringAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? string.Empty : Convert.ToString(result) ?? string.Empty;
    }

    private static async Task<int> ExecuteAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        return await command.ExecuteNonQueryAsync();
    }

    private static string Hash(string apiKey)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey))).ToLowerInvariant();

    private static async Task LimpiarAsync(SqlConnection admin)
    {
        await ExecuteAsync(admin, "DELETE FROM dbo.ApiKeysLicencia;");
    }

    private static async Task EliminarClaveAsync(SqlConnection admin, string prefijo)
    {
        await ExecuteAsync(admin, "DELETE FROM dbo.ApiKeysLicencia WHERE Prefijo = @Prefijo;", ("@Prefijo", prefijo));
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContextSuperAdmin()
    {
        var userContext = new Mock<IUserContext>();
        userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
        userContext.SetupGet(u => u.UserName).Returns("test-integracion");
        userContext.SetupGet(u => u.IdUsuario).Returns(1);
        userContext.SetupGet(u => u.IsAuthenticated).Returns(true);
        return userContext.Object;
    }

    private ApiKeyService CrearServicio(AppDbContext context, ITenantScopeAccessor accessor)
    {
        return new ApiKeyService(
            new UnitOfWork(context),
            NullLogger<ApiKeyService>.Instance,
            CrearUserContextSuperAdmin(),
            accessor);
    }

    // ============================================================
    // Esquema / migración
    // ============================================================

    [Fact]
    public async Task Esquema_ApiKeysLicencia_TieneColumnasIndicesFkYHabeasRls()
    {
        await using var admin = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT CASE WHEN OBJECT_ID(N'dbo.ApiKeysLicencia', N'U') IS NULL THEN 0 ELSE 1 END;"));

        var columnas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var command = CrearComando(admin, """
SELECT COLUMN_NAME, DATA_TYPE + '|' + ISNULL(CAST(CHARACTER_MAXIMUM_LENGTH AS VARCHAR(20)), '') + '|' + IS_NULLABLE
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = 'dbo' AND TABLE_NAME = 'ApiKeysLicencia';
"""))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                columnas[reader.GetString(0)] = reader.GetString(1);
        }

        Assert.Equal("int||NO", columnas["Id"]);
        Assert.Equal("int||NO", columnas["IdLicencia"]);
        Assert.Equal("nvarchar|150|NO", columnas["Nombre"]);
        Assert.Equal("nvarchar|16|NO", columnas["Prefijo"]);
        Assert.Equal("nvarchar|64|NO", columnas["Hash"]);
        Assert.Equal("bit||NO", columnas["Activo"]);
        Assert.Equal("datetime2||YES", columnas["FechaExpiracion"]);
        Assert.Equal("datetime2||YES", columnas["FechaRevocacion"]);
        Assert.Equal("nvarchar|300|YES", columnas["MotivoRevocacion"]);
        Assert.Equal("datetime2||YES", columnas["UltimoUso"]);
        Assert.Equal("bigint||NO", columnas["CantidadUsos"]);
        Assert.Equal("datetime||YES", columnas["RegistrationDate"]);
        Assert.Equal("nvarchar|150|YES", columnas["RegistrationUser"]);
        Assert.Equal("datetime||YES", columnas["ModificationDate"]);
        Assert.Equal("nvarchar|150|YES", columnas["ModificationUser"]);

        var indices = new Dictionary<string, (bool Unico, string Columnas)>(StringComparer.OrdinalIgnoreCase);
        await using (var command = CrearComando(admin, """
SELECT i.name, i.is_unique, STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal)
FROM sys.indexes i
INNER JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
INNER JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'dbo.ApiKeysLicencia')
GROUP BY i.name, i.is_unique;
"""))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                indices[reader.GetString(0)] = (reader.GetBoolean(1), reader.GetString(2));
        }

        Assert.True(indices.TryGetValue("UX_ApiKeysLicencia_Prefijo", out var ux));
        Assert.True(ux.Unico);
        Assert.Equal("Prefijo", ux.Columnas);
        Assert.True(indices.TryGetValue("IX_ApiKeysLicencia_IdLicencia", out var ix));
        Assert.False(ix.Unico);
        Assert.Equal("IdLicencia", ix.Columnas);

        var fk = await ScalarStringAsync(admin, """
SELECT fk.delete_referential_action_desc + '|' + OBJECT_NAME(fk.referenced_object_id)
FROM sys.foreign_keys fk
WHERE fk.name = N'FK_ApiKeysLicencia_Licencias';
""");
        Assert.Equal("CASCADE|Licencias", fk);

        var filtros = await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.ApiKeysLicencia')
  AND pol.is_enabled = 1
  AND sp.predicate_type = 0;
""");
        var blocks = await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.ApiKeysLicencia')
  AND pol.is_enabled = 1
  AND sp.predicate_type = 1
  AND sp.operation = 4;
""");
        var blocksTotal = await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.ApiKeysLicencia')
  AND pol.is_enabled = 1
  AND sp.predicate_type = 1;
""");
        Assert.Equal(1, filtros);
        Assert.Equal(1, blocks);
        Assert.Equal(3, blocksTotal);
    }

    [Fact]
    public async Task Migracion_ApiKeysReaplicada_NoFallaYPreservaIndices()
    {
        var script = LeerScript("migracion_2026_12.sql")
            .Replace("AgroForm", new SqlConnectionStringBuilder(_fixture.AdminConnectionString).InitialCatalog, StringComparison.Ordinal);
        await using var admin = await OpenAdminAsync();

        await ExecuteScriptAsync(admin, script);
        await ExecuteScriptAsync(admin, script);

        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT COUNT(*) FROM sys.indexes WHERE name = N'UX_ApiKeysLicencia_Prefijo' AND object_id = OBJECT_ID(N'dbo.ApiKeysLicencia');"));
        Assert.Equal(1, await ScalarLongAsync(admin,
            "SELECT COUNT(*) FROM sys.indexes WHERE name = N'IX_ApiKeysLicencia_IdLicencia' AND object_id = OBJECT_ID(N'dbo.ApiKeysLicencia');"));
    }

    // ============================================================
    // RLS + grants
    // ============================================================

    [Fact]
    public async Task ApiKeys_Rls_FiltraPorLicenciaYAppSoloPuedeLeer()
    {
        await using var admin = await OpenAdminAsync();
        await LimpiarAsync(admin);
        try
        {
            await ExecuteAsync(admin, """
INSERT INTO dbo.ApiKeysLicencia (IdLicencia, Nombre, Prefijo, Hash, Activo)
VALUES (1, N'Licencia 1', N'AAAAAAAAAAAAAAAA', @Hash1, 1),
       (2, N'Licencia 2', N'BBBBBBBBBBBBBBBB', @Hash2, 1);
""", ("@Hash1", Hash("agf_AAAAAAAAAAAAAAAA_111")), ("@Hash2", Hash("agf_BBBBBBBBBBBBBBBB_222")));

            await using (var app1 = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app1,
                    "SELECT COUNT(*) FROM dbo.ApiKeysLicencia WHERE Prefijo = N'AAAAAAAAAAAAAAAA';"));
                Assert.Equal(0, await ScalarLongAsync(app1,
                    "SELECT COUNT(*) FROM dbo.ApiKeysLicencia WHERE Prefijo = N'BBBBBBBBBBBBBBBB';"));
                // El rol de aplicación sólo tiene SELECT: no puede modificar ni crear claves.
                await Assert.ThrowsAsync<SqlException>(() =>
                    ExecuteAsync(app1, "UPDATE dbo.ApiKeysLicencia SET Nombre = N'x' WHERE Prefijo = N'AAAAAAAAAAAAAAAA';"));
                await Assert.ThrowsAsync<SqlException>(() =>
                    ExecuteAsync(app1, """
INSERT INTO dbo.ApiKeysLicencia (IdLicencia, Nombre, Prefijo, Hash, Activo)
VALUES (1, N'Intruso', N'CCCCCCCCCCCCCCCC', @Hash, 1);
""", ("@Hash", Hash("x"))));
            }

            await using (var appSinContexto = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(appSinContexto, "SELECT COUNT(*) FROM dbo.ApiKeysLicencia;"));
            }

            await using (var app1Sistema = await OpenAppAsync(1))
            {
                await SetContextAsync(app1Sistema, 1, sistema: true);
                Assert.Equal(1, await ScalarLongAsync(app1Sistema,
                    "SELECT COUNT(*) FROM dbo.ApiKeysLicencia WHERE Prefijo = N'AAAAAAAAAAAAAAAA';"));
            }

            await using var system = await OpenSystemAsync();
            await SetContextAsync(system, null, sistema: true);
            Assert.Equal(2, await ScalarLongAsync(system, "SELECT COUNT(*) FROM dbo.ApiKeysLicencia;"));
        }
        finally
        {
            await LimpiarAsync(admin);
        }
    }

    [Fact]
    public async Task Grants_T2_4_AppSoloTieneDmlEnTablasDeTenantYLecturaDeCatalogos()
    {
        await using var app = await OpenAppAsync(1);

        async Task<long> Permiso(string objeto, string permiso)
            => await ScalarLongAsync(app,
                "SELECT CAST(ISNULL(HAS_PERMS_BY_NAME(@Objeto, N'OBJECT', @Permiso), 0) AS BIGINT);",
                ("@Objeto", objeto), ("@Permiso", permiso));

        // Tablas de tenant: DML completo.
        foreach (var tabla in new[] { "dbo.Campos", "dbo.Lotes", "dbo.Gastos", "dbo.Usuarios", "dbo.TokensUsuario" })
        {
            Assert.Equal(1, await Permiso(tabla, "SELECT"));
            Assert.Equal(1, await Permiso(tabla, "INSERT"));
            Assert.Equal(1, await Permiso(tabla, "UPDATE"));
            Assert.Equal(1, await Permiso(tabla, "DELETE"));
        }

        // Catálogos/plataforma de sólo lectura o permisos mínimos.
        Assert.Equal(1, await Permiso("dbo.Licencias", "SELECT"));
        Assert.Equal(0, await Permiso("dbo.Licencias", "INSERT"));
        Assert.Equal(0, await Permiso("dbo.Licencias", "UPDATE"));
        Assert.Equal(0, await Permiso("dbo.Licencias", "DELETE"));
        Assert.Equal(1, await Permiso("dbo.UnidadesMedida", "SELECT"));
        Assert.Equal(0, await Permiso("dbo.UnidadesMedida", "INSERT"));
        Assert.Equal(1, await Permiso("dbo.Monedas", "SELECT"));
        Assert.Equal(0, await Permiso("dbo.Monedas", "INSERT"));
        Assert.Equal(0, await Permiso("dbo.Monedas", "UPDATE"));
        Assert.Equal(0, await Permiso("dbo.Monedas", "DELETE"));
        Assert.Equal(1, await Permiso("dbo.TiposActividad", "SELECT"));
        Assert.Equal(0, await Permiso("dbo.TiposActividad", "INSERT"));
        Assert.Equal(0, await Permiso("dbo.TiposActividad", "UPDATE"));
        Assert.Equal(0, await Permiso("dbo.TiposActividad", "DELETE"));
        Assert.Equal(1, await Permiso("dbo.ApiKeysLicencia", "SELECT"));
        Assert.Equal(0, await Permiso("dbo.ApiKeysLicencia", "INSERT"));
        Assert.Equal(0, await Permiso("dbo.ApiKeysLicencia", "UPDATE"));
        Assert.Equal(0, await Permiso("dbo.ApiKeysLicencia", "DELETE"));
        Assert.Equal(0, await Permiso("dbo.EmailEnviado", "SELECT"));
        Assert.Equal(0, await Permiso("dbo.EmailEnviado", "INSERT"));
        Assert.Equal(0, await Permiso("dbo.EmailEnviado", "UPDATE"));
        Assert.Equal(0, await Permiso("dbo.EmailEnviado", "DELETE"));

        // No debe quedar el permiso DML amplio a nivel de esquema.
        foreach (var permiso in new[] { "SELECT", "INSERT", "UPDATE", "DELETE" })
        {
            Assert.Equal(0, await ScalarLongAsync(app,
                "SELECT CAST(ISNULL(HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', @Permiso), 0) AS BIGINT);",
                ("@Permiso", permiso)));
        }

        // EXECUTE sí sigue habilitado para el SP de labores.
        Assert.Equal(1, await ScalarLongAsync(app,
            "SELECT CAST(ISNULL(HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', N'EXECUTE'), 0) AS BIGINT);"));

        // VIEW DEFINITION es sólo metadata para verificar TenantPolicy; no
        // habilita DML ni cambia los permisos de datos verificados arriba.
        Assert.Equal(1, await ScalarLongAsync(app,
            "SELECT CAST(ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'VIEW DEFINITION'), 0) AS BIGINT);"));
    }

    // ============================================================
    // Servicio real con EF + SQL + RLS
    // ============================================================

    [Fact]
    public async Task ServicioApiKeys_ConEfYSqlReal_CreaValidaListaRevocaYRojaConAislamiento()
    {
        await using var admin = await OpenAdminAsync();
        await LimpiarAsync(admin);
        try
        {
            var accessor = new TenantScopeAccessor();
            await using var context = CrearContexto(accessor);
            var service = CrearServicio(context, accessor);

            var creacion1 = await service.CrearAsync(1, "Scheduler L1", TimeHelper.GetArgentinaTime().AddDays(10));
            Assert.True(creacion1.Success, creacion1.ErrorMessage);
            Assert.StartsWith("agf_", creacion1.Data!.ApiKey, StringComparison.Ordinal);

            var creacion2 = await service.CrearAsync(2, "Scheduler L2", null);
            Assert.True(creacion2.Success, creacion2.ErrorMessage);

            Assert.Equal(creacion1.Data.Prefijo, await ScalarStringAsync(admin,
                "SELECT Prefijo FROM dbo.ApiKeysLicencia WHERE Id = @Id;", ("@Id", creacion1.Data.Id)));
            Assert.Equal(Hash(creacion1.Data.ApiKey), await ScalarStringAsync(admin,
                "SELECT Hash FROM dbo.ApiKeysLicencia WHERE Id = @Id;", ("@Id", creacion1.Data.Id)));

            var listado1 = await service.ListarAsync(1);
            Assert.True(listado1.Success);
            Assert.Single(listado1.Data!);
            Assert.Equal(creacion1.Data.Id, listado1.Data[0].Id);

            var listado2 = await service.ListarAsync(2);
            Assert.True(listado2.Success);
            Assert.Single(listado2.Data!);
            Assert.Equal(creacion2.Data!.Id, listado2.Data[0].Id);

            var validacion1 = await service.ValidarAsync(creacion1.Data.ApiKey);
            Assert.True(validacion1.Success, validacion1.ErrorMessage);
            Assert.Equal(1, validacion1.Data!.IdLicencia);
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT CantidadUsos FROM dbo.ApiKeysLicencia WHERE Id = @Id;", ("@Id", creacion1.Data.Id)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT CASE WHEN UltimoUso IS NULL THEN 0 ELSE 1 END FROM dbo.ApiKeysLicencia WHERE Id = @Id;", ("@Id", creacion1.Data.Id)));

            var validacion2 = await service.ValidarAsync(creacion2.Data.ApiKey);
            Assert.True(validacion2.Success, validacion2.ErrorMessage);
            Assert.Equal(2, validacion2.Data!.IdLicencia);

            // EF query filter + RLS: con tenant 2 sólo se ve la clave de la licencia 2.
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false)))
            await using (var context2 = CrearContexto(accessor2))
            {
                var visibles = await context2.ApiKeysLicencia.AsNoTracking().Select(k => k.IdLicencia).ToListAsync();
                Assert.Equal(new int?[] { 2 }, visibles);
            }

            var revocacion = await service.RevocarAsync(creacion1.Data.Id, "Prueba integración");
            Assert.True(revocacion.Success, revocacion.ErrorMessage);
            var validacionRevocada = await service.ValidarAsync(creacion1.Data.ApiKey);
            Assert.False(validacionRevocada.Success);
            Assert.Equal("API_KEY_REVOKED", validacionRevocada.ErrorCode);

            var rotada = await service.RotarAsync(creacion2.Data.Id);
            Assert.True(rotada.Success, rotada.ErrorMessage);
            Assert.NotEqual(creacion2.Data.ApiKey, rotada.Data!.ApiKey);

            var validacionAnterior = await service.ValidarAsync(creacion2.Data.ApiKey);
            Assert.False(validacionAnterior.Success);
            Assert.Equal("API_KEY_REVOKED", validacionAnterior.ErrorCode);

            var validacionRotada = await service.ValidarAsync(rotada.Data.ApiKey);
            Assert.True(validacionRotada.Success, validacionRotada.ErrorMessage);
            Assert.Equal(2, validacionRotada.Data!.IdLicencia);
        }
        finally
        {
            await LimpiarAsync(admin);
        }
    }

    [Fact]
    public async Task ServicioApiKeys_ConControladorSatelitalYUsuarioAnonimo_UsaLaKeyYSuLicencia()
    {
        await using var admin = await OpenAdminAsync();
        await LimpiarAsync(admin);
        try
        {
            var accessor = new TenantScopeAccessor();
            await using var context = CrearContexto(accessor);
            var apiKeyService = CrearServicio(context, accessor);
            var creada = await apiKeyService.CrearAsync(1, "Controller integración", null);
            Assert.True(creada.Success, creada.ErrorMessage);

            var sateliteService = new Mock<ISateliteService>();
            sateliteService
                .Setup(s => s.GetLotesPendientesAsync(5, 1))
                .ReturnsAsync(new List<LotePendienteActualizacionDto>
                {
                    new() { IdLote = 10, IdCampo = 1, NombreLote = "Lote", NombreCampo = "Campo" }
                });

            var planLicenciaService = new Mock<IPlanLicenciaService>();
            planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(1))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var controller = new SateliteController(
                sateliteService.Object,
                new Mock<ILoteService>().Object,
                new Mock<ICampoService>().Object,
                accessor,
                new ConfigurationBuilder().Build(),
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<SateliteController>.Instance,
                new Mock<IUserContext>().Object,
                planLicenciaService.Object,
                apiKeyService);
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers["x-api-key"] = creada.Data!.ApiKey;
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

            var result = await controller.GetLotesPendientes(5);

            Assert.IsType<OkObjectResult>(result);
            sateliteService.Verify(s => s.GetLotesPendientesAsync(5, 1), Times.Once);
        }
        finally
        {
            await LimpiarAsync(admin);
        }
    }

    private static string LeerScript(string fileName)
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
}
