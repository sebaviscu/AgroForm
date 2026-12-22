using System.Data.Common;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class OperacionIdempotenteIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public OperacionIdempotenteIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static async Task<int> InsertarOperacionAsync(
        SqlConnection connection,
        int idLicencia,
        string clave,
        string tipo = TiposOperacionIdempotente.Gasto,
        int? idResultado = null)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
INSERT INTO dbo.OperacionesIdempotentes
    (IdLicencia, ClaveIdempotencia, Tipo, IdResultado, Fecha, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES
    (@IdLicencia, @Clave, @Tipo, @IdResultado, GETDATE(), GETDATE(), N'test-integracion');
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Clave", clave);
        command.Parameters.AddWithValue("@Tipo", tipo);
        command.Parameters.AddWithValue("@IdResultado", (object?)idResultado ?? DBNull.Value);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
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

    private static async Task LimpiarOperacionesAsync(SqlConnection admin, string patronClave)
    {
        await ExecuteAsync(admin,
            "DELETE FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia LIKE @Patron;",
            ("@Patron", patronClave));
    }

    // ============================================================
    // Esquema / scripts
    // ============================================================

    [Fact]
    public async Task Esquema_OperacionesIdempotentes_TablaColumnasFkIndicesYPoliticaRls()
    {
        await using var connection = await OpenAdminAsync();

        Assert.Equal(1, await ScalarLongAsync(connection, """
SELECT CASE WHEN OBJECT_ID(N'dbo.OperacionesIdempotentes', N'U') IS NULL THEN 0 ELSE 1 END;
"""));

        var columnas = await ReadColumnasAsync(connection, "OperacionesIdempotentes");
        AssertColumna(columnas, "Id", "int", nullable: false);
        AssertColumna(columnas, "IdLicencia", "int", nullable: false);
        AssertColumna(columnas, "ClaveIdempotencia", "nvarchar", nullable: false, maxLength: 64);
        AssertColumna(columnas, "Tipo", "nvarchar", nullable: false, maxLength: 20);
        AssertColumna(columnas, "IdResultado", "int", nullable: true);
        AssertColumna(columnas, "Fecha", "datetime", nullable: false);
        AssertColumna(columnas, "RegistrationDate", "datetime", nullable: true);
        AssertColumna(columnas, "RegistrationUser", "nvarchar", nullable: true, maxLength: 150);
        AssertColumna(columnas, "ModificationDate", "datetime", nullable: true);
        AssertColumna(columnas, "ModificationUser", "nvarchar", nullable: true, maxLength: 150);

        var fks = await ReadFksAsync(connection, "OperacionesIdempotentes");
        Assert.True(fks.TryGetValue("FK_OperacionesIdempotentes_Licencias", out var fkLicencias));
        Assert.Equal("Licencias", fkLicencias!.Tabla);
        Assert.Equal("CASCADE", fkLicencias.AccionBorrado);

        var indices = await ReadIndicesAsync(connection, "OperacionesIdempotentes");
        Assert.True(indices.TryGetValue("UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia", out var ux));
        Assert.True(ux!.Unico);
        Assert.False(indices.ContainsKey("UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia"));
        Assert.True(indices.TryGetValue("IX_OperacionesIdempotentes_IdLicencia", out var ixLicencia));
        Assert.False(ixLicencia!.Unico);

        var predicados = await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes') AND pol.is_enabled = 1;
""");
        Assert.Equal(4, predicados);

        var bloqueosDelete = await ScalarLongAsync(connection, """
SELECT COUNT(*)
FROM sys.security_predicates sp
INNER JOIN sys.security_policies pol ON pol.object_id = sp.object_id
WHERE sp.target_object_id = OBJECT_ID(N'dbo.OperacionesIdempotentes')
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

        var indices = await ReadIndicesAsync(connection, "OperacionesIdempotentes");
        Assert.True(indices.ContainsKey("UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia"));
        Assert.True(indices.ContainsKey("IX_OperacionesIdempotentes_IdLicencia"));
    }

    [Fact]
    public async Task MigracionIncremental_DesdeEsquemaPrevio_CreaTablaEIndicesYPermiteInsertar()
    {
        var dbName = "AgroForm_MigIdem_" + Guid.NewGuid().ToString("N")[..8];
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

                // Simula el esquema previo: índice viejo sin Tipo y luego tabla ausente.
                await ExecuteAsync(connection, """
DROP INDEX UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia ON dbo.OperacionesIdempotentes;
CREATE UNIQUE INDEX UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia ON dbo.OperacionesIdempotentes(IdLicencia, ClaveIdempotencia);
""");

                var script = ReadScript("migracion_2026_12.sql")
                    .Replace("AgroForm", dbName, StringComparison.Ordinal);
                await ExecuteScriptAsync(connection, script);

                var indices = await ReadIndicesAsync(connection, "OperacionesIdempotentes");
                Assert.True(indices.TryGetValue("UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia", out var ux));
                Assert.True(ux!.Unico);
                Assert.False(indices.ContainsKey("UX_OperacionesIdempotentes_IdLicencia_ClaveIdempotencia"));
                Assert.Contains("IX_OperacionesIdempotentes_IdLicencia", indices.Keys);

                await ExecuteAsync(connection, "INSERT INTO dbo.Licencias (RazonSocial, Activo) VALUES (N'Temporal', 1);");
                var idLicencia = (int)await ScalarLongAsync(connection, "SELECT TOP 1 Id FROM dbo.Licencias;");
                await InsertarOperacionAsync(connection, idLicencia, "clave-migracion");
                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = N'clave-migracion';"));

                await ExecuteScriptAsync(connection, script);
                Assert.Equal(1, await ScalarLongAsync(connection,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = N'clave-migracion';"));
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
    // RLS sobre OperacionesIdempotentes
    // ============================================================

    [Fact]
    public async Task OperacionesIdempotentes_Rls_FiltraPorLicenciaYRespetaSystemScope()
    {
        var prefijo = $"rls-{Guid.NewGuid():N}"[..16];
        var clavePropia = prefijo + "-propia";
        var claveAjena = prefijo + "-ajena";

        await using var admin = await OpenAdminAsync();
        try
        {
            var idPropio = await InsertarOperacionAsync(admin, 1, clavePropia);
            var idAjeno = await InsertarOperacionAsync(admin, 2, claveAjena);
            Assert.True(idPropio > 0);
            Assert.True(idAjeno > 0);

            await using (var app = await OpenAppAsync(1))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia LIKE @Patron;",
                    ("@Patron", prefijo + "%")));
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE Id = @Id;", ("@Id", idPropio)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE Id = @Id;", ("@Id", idAjeno)));
            }

            await using (var app = await OpenAppAsync(2))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE Id = @Id;", ("@Id", idAjeno)));
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE Id = @Id;", ("@Id", idPropio)));
            }

            await using (var app = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia LIKE @Patron;",
                    ("@Patron", prefijo + "%")));
            }

            await using (var app = await OpenAppAsync(1, sistema: true))
            {
                Assert.Equal(1, await ScalarLongAsync(app,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia LIKE @Patron;",
                    ("@Patron", prefijo + "%")));
            }

            await using (var system = await OpenSystemAsync())
            {
                await SetContextAsync(system, null, sistema: true);
                Assert.Equal(2, await ScalarLongAsync(system,
                    "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia LIKE @Patron;",
                    ("@Patron", prefijo + "%")));
            }
        }
        finally
        {
            await LimpiarOperacionesAsync(admin, prefijo + "%");
        }
    }

    [Fact]
    public async Task OperacionesIdempotentes_Rls_RechazaInsertCruzadoYNoModificaNiBorraFilasAjenas()
    {
        var prefijo = $"rls2-{Guid.NewGuid():N}"[..16];
        var clavePropia = prefijo + "-propia";
        var claveAjena = prefijo + "-ajena";

        await using var admin = await OpenAdminAsync();
        try
        {
            var idPropio = await InsertarOperacionAsync(admin, 1, clavePropia);
            var idAjeno = await InsertarOperacionAsync(admin, 2, claveAjena);

            await using (var app = await OpenAppAsync(1))
            {
                var exInsert = await Assert.ThrowsAsync<SqlException>(() =>
                    InsertarOperacionAsync(app, 2, prefijo + "-cruzada"));
                Assert.DoesNotContain("UX_OperacionesIdempotentes", exInsert.Message, StringComparison.Ordinal);

                var actualizadas = await ExecuteAsync(app,
                    "UPDATE dbo.OperacionesIdempotentes SET IdResultado = 999 WHERE Id = @Id;",
                    ("@Id", idAjeno));
                Assert.Equal(0, actualizadas);

                var borradas = await ExecuteAsync(app,
                    "DELETE FROM dbo.OperacionesIdempotentes WHERE Id = @Id;", ("@Id", idAjeno));
                Assert.Equal(0, borradas);

                using var transaction = app.BeginTransaction();
                try
                {
                    await using var insert = app.CreateCommand();
                    insert.Transaction = transaction;
                    insert.CommandText = """
INSERT INTO dbo.OperacionesIdempotentes (IdLicencia, ClaveIdempotencia, Tipo, Fecha)
VALUES (1, @Clave, N'Gasto', GETDATE());
""";
                    insert.Parameters.AddWithValue("@Clave", prefijo + "-temporal");
                    Assert.Equal(1, await insert.ExecuteNonQueryAsync());

                    await using var delete = app.CreateCommand();
                    delete.Transaction = transaction;
                    delete.CommandText = "DELETE FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = @Clave;";
                    delete.Parameters.AddWithValue("@Clave", prefijo + "-temporal");
                    Assert.Equal(1, await delete.ExecuteNonQueryAsync());

                    transaction.Rollback();
                }
                finally
                {
                    transaction.Dispose();
                }
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE Id = @Id AND IdResultado IS NULL;",
                ("@Id", idAjeno)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE Id = @Id;", ("@Id", idPropio)));
        }
        finally
        {
            await LimpiarOperacionesAsync(admin, prefijo + "%");
        }
    }

    [Fact]
    public async Task OperacionesIdempotentes_IndiceUnico_IncluyeTipoYPermiteMismaClaveEnOtroTipoLicencia()
    {
        var prefijo = $"ux-{Guid.NewGuid():N}"[..16];
        var clave = prefijo + "-clave";

        await using var admin = await OpenAdminAsync();
        try
        {
            await InsertarOperacionAsync(admin, 1, clave, TiposOperacionIdempotente.Gasto);

            var exDuplicado = await Assert.ThrowsAsync<SqlException>(() =>
                InsertarOperacionAsync(admin, 1, clave, TiposOperacionIdempotente.Gasto));
            Assert.Contains("UX_OperacionesIdempotentes_IdLicencia_Tipo_ClaveIdempotencia", exDuplicado.Message, StringComparison.Ordinal);

            var idOtroTipo = await InsertarOperacionAsync(admin, 1, clave, TiposOperacionIdempotente.Labor);
            Assert.True(idOtroTipo > 0);

            var idOtraLicencia = await InsertarOperacionAsync(admin, 2, clave, TiposOperacionIdempotente.Gasto);
            Assert.True(idOtraLicencia > 0);
        }
        finally
        {
            await LimpiarOperacionesAsync(admin, prefijo + "%");
        }
    }

    // ============================================================
    // EF Core real + write guard + concurrencia
    // ============================================================

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int licencia, int campania)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(licencia);
        mock.SetupGet(u => u.IdCampaña).Returns(campania);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("test-sync");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        return mock.Object;
    }

    [Fact]
    public async Task OperacionIdempotenteService_ConEfYSqlReal_AislaPorLicenciaYRegistra()
    {
        var prefijo = $"ef-{Guid.NewGuid():N}"[..16];
        var clave = prefijo + "-clave";

        await using var admin = await OpenAdminAsync();
        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var servicio = new OperacionIdempotenteService(
                    new UnitOfWork(context),
                    NullLogger<OperacionIdempotenteService>.Instance,
                    CrearUserContext(1, 1));

                var registro = await servicio.RegistrarAsync(clave, TiposOperacionIdempotente.Labor, 55);
                Assert.True(registro.Success, registro.ErrorMessage);
                Assert.True(registro.Data!.Id > 0);

                var buscar = await servicio.BuscarAsync(clave, TiposOperacionIdempotente.Labor);
                Assert.True(buscar.Success);
                Assert.NotNull(buscar.Data);
                Assert.Equal(55, buscar.Data!.IdResultado);

                var mismoTipo = await servicio.RegistrarAsync(clave, TiposOperacionIdempotente.Labor, 56);
                Assert.False(mismoTipo.Success);
                Assert.Equal("DUPLICATE", mismoTipo.ErrorCode);

                var otroTipo = await servicio.RegistrarAsync(clave, TiposOperacionIdempotente.Gasto, 57);
                Assert.True(otroTipo.Success, otroTipo.ErrorMessage);

                var row = await context.OperacionesIdempotentes
                    .SingleAsync(o => o.ClaveIdempotencia == clave && o.Tipo == TiposOperacionIdempotente.Labor);
                Assert.Equal(1, row.IdLicencia);
                Assert.Equal("tester", row.RegistrationUser);
                Assert.NotNull(row.RegistrationDate);
            }

            // Otra licencia no ve las filas y puede usar la misma clave.
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "otro", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor2);
                var servicio = new OperacionIdempotenteService(
                    new UnitOfWork(context),
                    NullLogger<OperacionIdempotenteService>.Instance,
                    CrearUserContext(2, 2));

                var buscar = await servicio.BuscarAsync(clave, TiposOperacionIdempotente.Labor);
                Assert.True(buscar.Success);
                Assert.Null(buscar.Data);

                var registro = await servicio.RegistrarAsync(clave, TiposOperacionIdempotente.Labor);
                Assert.True(registro.Success, registro.ErrorMessage);
                Assert.Equal(1, await context.OperacionesIdempotentes.CountAsync());
            }

            // Write guard: una licencia no puede crear filas para otra.
            var accessorCruzado = new TenantScopeAccessor();
            using (accessorCruzado.BeginScope(new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorCruzado);
                context.OperacionesIdempotentes.Add(new OperacionIdempotente
                {
                    IdLicencia = 2,
                    ClaveIdempotencia = prefijo + "-cruzada",
                    Tipo = TiposOperacionIdempotente.Gasto,
                    Fecha = TimeHelper.GetArgentinaTime()
                });
                await Assert.ThrowsAsync<TenantViolationException>(() => context.SaveChangesAsync());
            }

            Assert.Equal(3, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia LIKE @Patron;",
                ("@Patron", prefijo + "%")));
        }
        finally
        {
            await LimpiarOperacionesAsync(admin, prefijo + "%");
        }
    }

    [Fact]
    public async Task RegistrarAsync_ConcurrenteMismaClave_ConSqlReal_NoDuplica()
    {
        var prefijo = $"race-{Guid.NewGuid():N}"[..16];
        var clave = prefijo + "-clave";

        await using var admin = await OpenAdminAsync();
        try
        {
            async Task<OperationResult<OperacionIdempotenteDto>> RegistrarEnContexto()
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(1, 1, 1, "tester", esSuperAdmin: false)))
                {
                    await using var context = CrearContexto(accessor);
                    var servicio = new OperacionIdempotenteService(
                        new UnitOfWork(context),
                        NullLogger<OperacionIdempotenteService>.Instance,
                        CrearUserContext(1, 1));
                    return await servicio.RegistrarAsync(clave, TiposOperacionIdempotente.Gasto);
                }
            }

            var resultados = await Task.WhenAll(RegistrarEnContexto(), RegistrarEnContexto());

            Assert.Equal(1, resultados.Count(r => r.Success));
            var fallo = Assert.Single(resultados, r => !r.Success);
            Assert.Equal("DUPLICATE", fallo.ErrorCode);
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = @Clave;",
                ("@Clave", clave)));
        }
        finally
        {
            await LimpiarOperacionesAsync(admin, prefijo + "%");
        }
    }

    [Fact]
    public async Task SincronizacionConcurrente_AtomicidadSinLock_NoDuplicaGastosNiIdempotencia()
    {
        var marca = $"sync-{Guid.NewGuid():N}"[..16];
        var clave = marca + "-clave";

        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);
        try
        {
            async Task<string> SincronizarGastoAsync()
            {
                var accessor = new TenantScopeAccessor();
                using var scope = accessor.BeginScope(new TenantScope(1, 1, 1, "sync", false));
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var servicio = new OperacionIdempotenteService(
                    unitOfWork,
                    NullLogger<OperacionIdempotenteService>.Instance,
                    CrearUserContext(1, 1));

                var resultado = await servicio.EjecutarConIdempotenciaAsync(
                    clave,
                    TiposOperacionIdempotente.Gasto,
                    async () =>
                    {
                        var gasto = new Gasto
                        {
                            TipoGasto = TipoGastoEnum.Otros,
                            Observacion = marca,
                            Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                            Costo = 25m,
                            IdMoneda = 1,
                            IdCampania = 1
                        };
                        await unitOfWork.Repository<Gasto>().AddAsync(gasto);
                        await unitOfWork.SaveAsync();
                        return OperationResult<Gasto>.SuccessResult(gasto);
                    },
                    gasto => gasto.Id);

                if (!resultado.Success)
                    return "error";
                return resultado.Data!.YaSincronizada ? "ya" : "creada";
            }

            var barrera = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tarea1 = Task.Run(async () => { await barrera.Task; return await SincronizarGastoAsync(); });
            var tarea2 = Task.Run(async () => { await barrera.Task; return await SincronizarGastoAsync(); });
            barrera.SetResult(true);

            var resultados = await Task.WhenAll(tarea1, tarea2);

            Assert.Equal(new[] { "creada", "ya" }, resultados.OrderBy(r => r));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Observacion = @Observacion;",
                ("@Observacion", marca)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = @Clave;",
                ("@Clave", clave)));
            Assert.Equal(1, await ScalarLongAsync(admin, """
SELECT COUNT(*)
FROM dbo.OperacionesIdempotentes o
INNER JOIN dbo.Gastos g ON g.Id = o.IdResultado
WHERE o.ClaveIdempotencia = @Clave AND g.Observacion = @Observacion;
""", ("@Clave", clave), ("@Observacion", marca)));
        }
        finally
        {
            await ExecuteAsync(admin, "DELETE FROM dbo.Gastos WHERE Observacion = @Observacion;", ("@Observacion", marca));
            await LimpiarOperacionesAsync(admin, marca + "%");
        }
    }

    [Fact]
    public async Task SincronizacionAtomica_FalloEnCreacionRevierteTodoYReintentoFunciona()
    {
        var marca = $"roll-{Guid.NewGuid():N}"[..16];
        var clave = marca + "-clave";

        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);
        try
        {
            async Task<OperationResult<IdempotenciaResultado<Gasto>>> EjecutarAsync(bool forzarFallo)
            {
                var accessor = new TenantScopeAccessor();
                using var scope = accessor.BeginScope(new TenantScope(1, 1, 1, "sync", false));
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var servicio = new OperacionIdempotenteService(
                    unitOfWork,
                    NullLogger<OperacionIdempotenteService>.Instance,
                    CrearUserContext(1, 1));

                return await servicio.EjecutarConIdempotenciaAsync(
                    clave,
                    TiposOperacionIdempotente.Gasto,
                    async () =>
                    {
                        var gasto = new Gasto
                        {
                            TipoGasto = TipoGastoEnum.Otros,
                            Observacion = marca,
                            Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                            Costo = 25m,
                            IdMoneda = 1,
                            IdCampania = 1
                        };
                        await unitOfWork.Repository<Gasto>().AddAsync(gasto);
                        await unitOfWork.SaveAsync();
                        if (forzarFallo)
                            return OperationResult<Gasto>.Failure("Fallo forzado en la creación", "FORCED_ERROR");
                        return OperationResult<Gasto>.SuccessResult(gasto);
                    },
                    gasto => gasto.Id);
            }

            var fallo = await EjecutarAsync(forzarFallo: true);

            Assert.False(fallo.Success);
            Assert.Equal("FORCED_ERROR", fallo.ErrorCode);
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Observacion = @Observacion;", ("@Observacion", marca)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = @Clave;", ("@Clave", clave)));

            var reintento = await EjecutarAsync(forzarFallo: false);

            Assert.True(reintento.Success, reintento.ErrorMessage);
            Assert.False(reintento.Data!.YaSincronizada);
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Observacion = @Observacion;", ("@Observacion", marca)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = @Clave;", ("@Clave", clave)));
        }
        finally
        {
            await ExecuteAsync(admin, "DELETE FROM dbo.Gastos WHERE Observacion = @Observacion;", ("@Observacion", marca));
            await LimpiarOperacionesAsync(admin, marca + "%");
        }
    }

    [Fact]
    public async Task SincronizacionAtomica_FalloAlRegistrarIdResultadoRevierteGastoYClave()
    {
        var marca = $"reg-{Guid.NewGuid():N}"[..16];
        var clave = marca + "-clave";

        await using var admin = await OpenAdminAsync();
        await AsegurarMonedaAsync(admin);
        try
        {
            async Task<OperationResult<IdempotenciaResultado<Gasto>>> EjecutarAsync(bool conFallo)
            {
                var accessor = new TenantScopeAccessor();
                using var scope = accessor.BeginScope(new TenantScope(1, 1, 1, "sync", false));
                await using var context = CrearContexto(accessor);
                var unitOfWork = new UnitOfWork(context);
                var servicio = new OperacionIdempotenteService(
                    unitOfWork,
                    NullLogger<OperacionIdempotenteService>.Instance,
                    CrearUserContext(1, 1));

                return await servicio.EjecutarConIdempotenciaAsync(
                    clave,
                    TiposOperacionIdempotente.Gasto,
                    async () =>
                    {
                        var gasto = new Gasto
                        {
                            TipoGasto = TipoGastoEnum.Otros,
                            Observacion = marca,
                            Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                            Costo = 30m,
                            IdMoneda = 1,
                            IdCampania = 1
                        };
                        await unitOfWork.Repository<Gasto>().AddAsync(gasto);
                        await unitOfWork.SaveAsync();
                        return OperationResult<Gasto>.SuccessResult(gasto);
                    },
                    conFallo
                        ? _ => throw new InvalidOperationException("Fallo forzado al registrar IdResultado")
                        : gasto => gasto.Id);
            }

            var fallo = await EjecutarAsync(conFallo: true);

            Assert.False(fallo.Success);
            Assert.Equal("DATABASE_ERROR", fallo.ErrorCode);
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Observacion = @Observacion;", ("@Observacion", marca)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = @Clave;", ("@Clave", clave)));

            var reintento = await EjecutarAsync(conFallo: false);

            Assert.True(reintento.Success, reintento.ErrorMessage);
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Observacion = @Observacion;", ("@Observacion", marca)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.OperacionesIdempotentes WHERE ClaveIdempotencia = @Clave;", ("@Clave", clave)));
        }
        finally
        {
            await ExecuteAsync(admin, "DELETE FROM dbo.Gastos WHERE Observacion = @Observacion;", ("@Observacion", marca));
            await LimpiarOperacionesAsync(admin, marca + "%");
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

    private sealed record ColumnaEsquema(string Tipo, bool Nullable, int MaxLength);

    private sealed record FkEsquema(string Tabla, string AccionBorrado);

    private sealed record IndiceEsquema(bool Unico, bool TieneFiltro);
}
