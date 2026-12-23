using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class GranosPortalIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public GranosPortalIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private static async Task<object?> ScalarAsync(string connectionString, string sql, params (string Nombre, object? Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return await command.ExecuteScalarAsync();
    }

    private static async Task EjecutarAsync(string connectionString, string sql, params (string Nombre, object? Valor)[] parametros)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> EscalarIntAsync(string connectionString, string sql, params (string Nombre, object? Valor)[] parametros)
        => Convert.ToInt32(await ScalarAsync(connectionString, sql, parametros));

    private async Task AsegurarDatosBaseAsync()
    {
        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
IF NOT EXISTS (SELECT 1 FROM dbo.Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.Monedas ON;
    INSERT INTO dbo.Monedas (Id, Codigo, Nombre, Simbolo, TipoCambioReferencia)
    VALUES (1, 'ARS', 'Peso', '$', 1);
    SET IDENTITY_INSERT dbo.Monedas OFF;
END
""");
    }

    private async Task<(int IdCultivo, int IdLote1, int IdLote2, int IdCampo1, int IdCampo2)> ObtenerIdsBaseAsync()
    {
        var idCultivo = await EscalarIntAsync(_fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; SELECT TOP 1 Id FROM dbo.Cultivos ORDER BY Id");
        var idLote1 = await EscalarIntAsync(_fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; SELECT TOP 1 Id FROM dbo.Lotes WHERE IdLicencia = 1 ORDER BY Id");
        var idLote2 = await EscalarIntAsync(_fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; SELECT TOP 1 Id FROM dbo.Lotes WHERE IdLicencia = 2 ORDER BY Id");
        var idCampo1 = await EscalarIntAsync(_fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; SELECT TOP 1 Id FROM dbo.Campos WHERE IdLicencia = 1 ORDER BY Id");
        var idCampo2 = await EscalarIntAsync(_fixture.AdminConnectionString,
            "EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0; SELECT TOP 1 Id FROM dbo.Campos WHERE IdLicencia = 2 ORDER BY Id");
        return (idCultivo, idLote1, idLote2, idCampo1, idCampo2);
    }

    [Fact]
    public async Task Esquema_TablasColumnasIndicesYFksExisten()
    {
        Assert.True(Convert.ToInt32(await ScalarAsync(_fixture.AdminConnectionString,
            "SELECT COL_LENGTH('dbo.ReporteCierreCampania', 'CantidadVentas')")) > 0);
        Assert.True(Convert.ToInt32(await ScalarAsync(_fixture.AdminConnectionString,
            "SELECT COL_LENGTH('dbo.ReporteCierreCampania', 'IngresoRealARS')")) > 0);
        Assert.True(Convert.ToInt32(await ScalarAsync(_fixture.AdminConnectionString,
            "SELECT COL_LENGTH('dbo.ReporteCierreCampania', 'RentabilidadReal')")) > 0);

        foreach (var tabla in new[]
        {
            "PreciosMercadoGrano", "VentasGrano", "EnlacesPortalPublico", "NotasLicencia", "AuditoriaAdmin"
        })
        {
            var existe = await EscalarIntAsync(_fixture.AdminConnectionString,
                "SELECT CASE WHEN OBJECT_ID(@T, N'U') IS NULL THEN 0 ELSE 1 END", ("@T", $"dbo.{tabla}"));
            Assert.Equal(1, existe);
        }

        foreach (var indice in new[]
        {
            ("UX_PreciosMercadoGrano_Fecha_Cultivo_Plaza_Fuente", "PreciosMercadoGrano"),
            ("IX_VentasGrano_IdLicencia_IdCampania", "VentasGrano"),
            ("UX_EnlacesPortalPublico_TokenHash", "EnlacesPortalPublico"),
            ("IX_NotasLicencia_IdLicencia", "NotasLicencia"),
            ("IX_AuditoriaAdmin_IdLicenciaAfectada", "AuditoriaAdmin")
        })
        {
            var existe = await EscalarIntAsync(_fixture.AdminConnectionString,
                "SELECT CASE WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE name = @N AND object_id = OBJECT_ID(@T)) THEN 1 ELSE 0 END",
                ("@N", indice.Item1), ("@T", $"dbo.{indice.Item2}"));
            Assert.Equal(1, existe);
        }

        foreach (var fk in new[]
        {
            "FK_VentasGrano_Campanias_Tenant", "FK_VentasGrano_Lotes_Tenant",
            "FK_EnlacesPortalPublico_Campanias_Tenant", "FK_EnlacesPortalPublico_Campos_Tenant"
        })
        {
            var existe = await EscalarIntAsync(_fixture.AdminConnectionString,
                "SELECT CASE WHEN EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = @N) THEN 1 ELSE 0 END",
                ("@N", fk));
            Assert.Equal(1, existe);
        }
    }

    [Fact]
    public async Task VentasGrano_RLSAislamientoYBloqueoEscrituraCruzada()
    {
        await AsegurarDatosBaseAsync();
        var (idCultivo, idLote1, idLote2, _, _) = await ObtenerIdsBaseAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var observacion = $"venta-{sufijo}";

        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
INSERT INTO dbo.VentasGrano
    (IdLicencia, Fecha, IdCampania, IdCultivo, IdLote, Cantidad, Unidad, CantidadToneladas,
     PrecioTonelada, TipoCambio, PrecioToneladaARS, PrecioToneladaUSD, TotalARS, TotalUSD, IdMoneda, Observacion)
VALUES
    (1, '2026-12-22', 1, @Cultivo, @Lote1, 10, 1, 10, 100000, 1000, 100000, 100, 1000000, 1000, 1, @Obs),
    (2, '2026-12-22', 2, @Cultivo, @Lote2, 5, 1, 5, 100000, 1000, 100000, 100, 500000, 500, 1, @Obs);
""", ("@Cultivo", idCultivo), ("@Lote1", idLote1), ("@Lote2", idLote2), ("@Obs", observacion));

        var visibles1 = await EscalarIntAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
SELECT COUNT(*) FROM dbo.VentasGrano WHERE Observacion = @Obs;
""", ("@Obs", observacion));
        var visibles2 = await EscalarIntAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=2, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
SELECT COUNT(*) FROM dbo.VentasGrano WHERE Observacion = @Obs;
""", ("@Obs", observacion));
        Assert.Equal(1, visibles1);
        Assert.Equal(1, visibles2);

        var error = await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
INSERT INTO dbo.VentasGrano
    (IdLicencia, Fecha, IdCampania, IdCultivo, IdLote, Cantidad, Unidad, CantidadToneladas,
     PrecioTonelada, TipoCambio, PrecioToneladaARS, PrecioToneladaUSD, TotalARS, TotalUSD, IdMoneda, Observacion)
VALUES (2, '2026-12-22', 2, @Cultivo, @Lote2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, @Obs);
""", ("@Cultivo", idCultivo), ("@Lote2", idLote2), ("@Obs", observacion)));
        Assert.Contains("block predicate", error.Message, StringComparison.OrdinalIgnoreCase);

        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.VentasGrano WHERE Observacion = @Obs;
""", ("@Obs", observacion));
    }

    [Fact]
    public async Task EnlacesPortalPublicoYNotas_RLSUnicidadYGrants()
    {
        await AsegurarDatosBaseAsync();
        var (_, _, _, idCampo1, idCampo2) = await ObtenerIdsBaseAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var hash = new string('a', 60) + sufijo[..4];

        await EjecutarAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
INSERT INTO dbo.EnlacesPortalPublico (IdLicencia, IdCampania, IdCampo, TokenHash, FechaCreacion, FechaExpiracion, DiasVigencia)
VALUES (1, 1, @Campo, @Hash, GETDATE(), DATEADD(day, 30, GETDATE()), 30);
INSERT INTO dbo.NotasLicencia (IdLicencia, Contenido, Importante)
VALUES (1, @Nota, 1);
""", ("@Campo", idCampo1), ("@Hash", hash), ("@Nota", $"nota-{sufijo}"));

        var visibles = await EscalarIntAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
SELECT COUNT(*) FROM dbo.EnlacesPortalPublico WHERE TokenHash = @Hash;
""", ("@Hash", hash));
        Assert.Equal(1, visibles);

        var notas = await EscalarIntAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
SELECT COUNT(*) FROM dbo.NotasLicencia WHERE Contenido = @Nota;
""", ("@Nota", $"nota-{sufijo}"));
        Assert.Equal(1, notas);

        var bloqueado = await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
INSERT INTO dbo.EnlacesPortalPublico (IdLicencia, IdCampania, IdCampo, TokenHash, FechaCreacion, FechaExpiracion, DiasVigencia)
VALUES (2, 2, @Campo, @Hash2, GETDATE(), DATEADD(day, 30, GETDATE()), 30);
""", ("@Campo", idCampo2), ("@Hash2", new string('b', 60) + sufijo[..4])));
        Assert.Contains("block predicate", bloqueado.Message, StringComparison.OrdinalIgnoreCase);

        var duplicado = await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
INSERT INTO dbo.EnlacesPortalPublico (IdLicencia, IdCampania, IdCampo, TokenHash, FechaCreacion, FechaExpiracion, DiasVigencia)
VALUES (1, 1, @Campo, @Hash, GETDATE(), DATEADD(day, 30, GETDATE()), 30);
""", ("@Campo", idCampo1), ("@Hash", hash)));
        Assert.Contains("UX_EnlacesPortalPublico_TokenHash", duplicado.Message, StringComparison.OrdinalIgnoreCase);
        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.EnlacesPortalPublico WHERE TokenHash = @Hash;
DELETE FROM dbo.NotasLicencia WHERE Contenido = @Nota;
""", ("@Hash", hash), ("@Nota", $"nota-{sufijo}"));
    }

    [Fact]
    public async Task PortalPublicoService_EnSql_ResuelveTokenHasheadoYNoFiltraGastosEnPortalDeCampo()
    {
        await AsegurarDatosBaseAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var tokenCampania = $"token-campania-{sufijo}";
        var tokenCampo = $"token-campo-{sufijo}";
        static string Hash(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
INSERT INTO dbo.Gastos (IdLicencia, TipoGasto, Observacion, Fecha, Costo, CostoARS, CostoUSD, IdMoneda, IdCampania)
VALUES (1, 1, @Obs, '2026-12-23', 100, 100, 0.1, 1, 1);
INSERT INTO dbo.EnlacesPortalPublico (IdLicencia, IdCampania, IdCampo, TokenHash, FechaCreacion, FechaExpiracion, DiasVigencia)
VALUES (1, 1, NULL, @HashCampania, GETDATE(), DATEADD(day, 30, GETDATE()), 30);
INSERT INTO dbo.EnlacesPortalPublico (IdLicencia, IdCampania, IdCampo, TokenHash, FechaCreacion, FechaExpiracion, DiasVigencia)
VALUES (1, 1, 1, @HashCampo, GETDATE(), DATEADD(day, 30, GETDATE()), 30);
""", ("@Obs", $"Gasto portal {sufijo}"), ("@HashCampania", Hash(tokenCampania)), ("@HashCampo", Hash(tokenCampo)));

        try
        {
            var accessor = new TenantScopeAccessor();
            using var scope = accessor.BeginScope(new TenantScope(1, 1, 1, "it-portal", false));
            var connectionString = new SqlConnectionStringBuilder(_fixture.AppConnectionString)
            {
                PersistSecurityInfo = true
            }.ConnectionString;
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(connectionString)
                .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
                .Options;
            await using var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
            var uow = new UnitOfWork(context);
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdUsuario).Returns(1);
            userContext.SetupGet(u => u.UserName).Returns("it-portal");
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["App:PublicBaseUrl"] = "https://app.test",
                    ["PortalPublico:ExpiracionDias"] = "30"
                })
                .Build();
            var service = new PortalPublicoService(
                uow,
                NullLogger<ServiceBase<EnlacePortalPublico>>.Instance,
                userContext.Object,
                accessor,
                config,
                Mock.Of<IPdfService>());

            var campania = await service.ObtenerPublicoAsync(tokenCampania);
            Assert.True(campania.Success, campania.ErrorMessage);
            Assert.True(campania.Data!.GastosDisponibles);
            Assert.True(campania.Data.GastosTotalesARS >= 100m);

            var campo = await service.ObtenerPublicoAsync(tokenCampo);
            Assert.True(campo.Success, campo.ErrorMessage);
            Assert.False(campo.Data!.GastosDisponibles);
            Assert.Equal(0m, campo.Data.GastosTotalesARS);
            Assert.Equal(campo.Data.CostoLaboresARS, campo.Data.CostoTotalARS);
        }
        finally
        {
            await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.EnlacesPortalPublico WHERE TokenHash IN (@HashCampania, @HashCampo);
DELETE FROM dbo.Gastos WHERE Observacion = @Obs;
""", ("@HashCampania", Hash(tokenCampania)), ("@HashCampo", Hash(tokenCampo)), ("@Obs", $"Gasto portal {sufijo}"));
        }
    }

    [Fact]
    public async Task PreciosMercadoGranoYAuditoriaAdmin_SonGlobalesConPermisosMinimos()
    {
        await AsegurarDatosBaseAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var fecha = new DateOnly(2026, 12, 22);
        var cultivo = "soja-" + sufijo;
        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
INSERT INTO dbo.PreciosMercadoGrano (Fecha, Cultivo, Plaza, PrecioARS, PrecioUSD, VariacionPct, TipoCambio, Fuente, FuentePrecios, FetchedAt)
VALUES (@Fecha, @Cultivo, 'Rosario', 577000, 356.39, -0.52, 1619, 'granos.ar', 'BCR', GETDATE());
INSERT INTO dbo.AuditoriaAdmin (IdLicenciaAfectada, Accion, Detalle, Usuario, Fecha)
VALUES (1, 'Prueba', 'detalle', 'superadmin', GETDATE());
""",
            ("@Fecha", fecha.ToDateTime(TimeOnly.MinValue)), ("@Cultivo", cultivo));

        var leidos = await EscalarIntAsync(_fixture.AppConnectionString, """
EXEC sys.sp_set_session_context @key=N'IdLicencia', @value=1, @read_only=0;
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=0, @read_only=0;
SELECT COUNT(*) FROM dbo.PreciosMercadoGrano WHERE Cultivo = @Cultivo;
""", ("@Cultivo", cultivo));
        Assert.Equal(1, leidos);

        var sinInsert = await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(_fixture.AppConnectionString, """
INSERT INTO dbo.PreciosMercadoGrano (Fecha, Cultivo, Plaza, FuentePrecios, FetchedAt)
VALUES ('2026-12-22', @Cultivo, 'Rosario', 'x', GETDATE());
""", ("@Cultivo", cultivo + "2")));
        Assert.Equal(229, sinInsert.Number);

        var sinAuditoria = await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(_fixture.AppConnectionString, """
SELECT COUNT(*) FROM dbo.AuditoriaAdmin;
"""));
        Assert.Equal(229, sinAuditoria.Number);

        var duplicado = await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
INSERT INTO dbo.PreciosMercadoGrano (Fecha, Cultivo, Plaza, FuentePrecios, FetchedAt)
VALUES (@Fecha, @Cultivo, 'Rosario', 'x', GETDATE());
""",
            ("@Fecha", fecha.ToDateTime(TimeOnly.MinValue)), ("@Cultivo", cultivo)));
        Assert.Contains("UX_PreciosMercadoGrano", duplicado.Message, StringComparison.OrdinalIgnoreCase);

        await EjecutarAsync(_fixture.AdminConnectionString, """
EXEC sys.sp_set_session_context @key=N'EsSistema', @value=1, @read_only=0;
DELETE FROM dbo.PreciosMercadoGrano WHERE Cultivo = @Cultivo;
DELETE FROM dbo.AuditoriaAdmin WHERE Accion = 'Prueba' AND Usuario = 'superadmin';
""", ("@Cultivo", cultivo));
    }
}
