using System.Globalization;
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
public sealed class OfflineRecientesIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public OfflineRecientesIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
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

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int licencia, int campania, string userName = "recientes-it")
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(licencia);
        mock.SetupGet(u => u.IdCampaña).Returns(campania);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns(userName);
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        return mock.Object;
    }

    [Fact]
    public async Task Recientes_ConEfYSqlReal_AislaPorLicenciaYCampaniaYMapeaCamposEIdAdjunto()
    {
        var marca = "rec-" + Guid.NewGuid().ToString("N")[..8];
        var hoy = TimeHelper.GetArgentinaTime().Date;
        var fechaHoy = hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await using var admin = await OpenAdminAsync();
        long idTipoActividad = 0;
        long idCiclo = 0;
        long idSiembra = 0;
        long idAdjuntoPropio = 0;
        long idAdjuntoAjeno = 0;
        long idGastoPropio = 0;
        long idGastoViejo = 0;
        long idGastoOtraCampania = 0;
        long idGastoAjeno = 0;
        long idCampaniaTemporal = 0;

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
    (IdCampania, IdLicencia, Fecha, Observacion, IdLote, IdTipoActividad, IdCultivo, IdMoneda, IdCicloCultivo,
     Superficie, Densidad, Costo)
OUTPUT INSERTED.Id
VALUES (1, 1, @Fecha, @Observacion, 1, @IdTipoActividad, @IdCultivo, 1, @IdCiclo, 12.5, 80, 100);
""", ("@Fecha", hoy.AddHours(10)), ("@Observacion", marca + "-siembra"),
                ("@IdTipoActividad", idTipoActividad), ("@IdCultivo", idCultivo), ("@IdCiclo", idCiclo));

            idAdjuntoPropio = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (1, N'siembra', @IdSiembra, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE(), N'test');
""", ("@IdSiembra", idSiembra), ("@Nombre", marca + "-propia.jpg"));

            // Otro adjunto para la misma operación pero de la licencia 2: el query filter no debe asociarlo.
            idAdjuntoAjeno = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (2, N'siembra', @IdSiembra, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE(), N'otro');
""", ("@IdSiembra", idSiembra), ("@Nombre", marca + "-ajena.jpg"));

            idGastoPropio = await ScalarLongAsync(admin, """
INSERT INTO dbo.Gastos (TipoGasto, Observacion, Fecha, Costo, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (1, @Observacion, @Fecha, 25, 1, 1, 1);
""", ("@Observacion", marca + "-gasto"), ("@Fecha", hoy));

            idGastoViejo = await ScalarLongAsync(admin, """
INSERT INTO dbo.Gastos (TipoGasto, Observacion, Fecha, Costo, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (1, @Observacion, @Fecha, 15, 1, 1, 1);
""", ("@Observacion", marca + "-viejo"), ("@Fecha", hoy.AddDays(-10)));

            idCampaniaTemporal = await ScalarLongAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (1, 1, @Nombre, GETDATE());
""", ("@Nombre", marca + "-campania"));

            idGastoOtraCampania = await ScalarLongAsync(admin, """
INSERT INTO dbo.Gastos (TipoGasto, Observacion, Fecha, Costo, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (1, @Observacion, @Fecha, 35, 1, @IdCampania, 1);
""", ("@Observacion", marca + "-otracampania"), ("@Fecha", hoy), ("@IdCampania", idCampaniaTemporal));

            idGastoAjeno = await ScalarLongAsync(admin, """
INSERT INTO dbo.Gastos (TipoGasto, Observacion, Fecha, Costo, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (1, @Observacion, @Fecha, 45, 1, 2, 2);
""", ("@Observacion", marca + "-ajeno"), ("@Fecha", hoy));

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "recientes-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var servicio = new OfflineRecentService(
                    new UnitOfWork(context),
                    NullLogger<OfflineRecentService>.Instance,
                    CrearUserContext(1, 1),
                    new ConfigurationBuilder().Build());

                var result = await servicio.ObtenerRecientesAsync(1);

                Assert.True(result.Success, result.ErrorMessage);
                var siembra = Assert.Single(result.Data!, o => o.Tipo == TiposAdjuntoOperacion.Siembra && o.Id == idSiembra);
                Assert.Equal((int)idTipoActividad, siembra.IdTipoActividad);
                Assert.Equal($"Siembra · Lote propio · {fechaHoy}", siembra.Etiqueta);
                Assert.Equal(fechaHoy, siembra.Fecha);
                Assert.Equal(100m, siembra.Costo);
                Assert.False(siembra.EsDolar);
                Assert.Equal(marca + "-siembra", siembra.Observacion);
                Assert.Equal(1, siembra.IdLote);
                Assert.Equal((int)idCultivo, siembra.IdCultivo);
                Assert.Equal((int)idCiclo, siembra.IdCicloCultivo);
                Assert.Equal((int)idAdjuntoPropio, siembra.IdAdjunto);
                Assert.Equal(12.5m, siembra.DatosEspecificos.Superficie);
                Assert.Equal(80m, siembra.DatosEspecificos.Densidad);
                Assert.Equal((int)idCultivo, siembra.DatosEspecificos.IdCultivo);

                var gasto = Assert.Single(result.Data!, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == idGastoPropio);
                Assert.Null(gasto.IdTipoActividad);
                Assert.Equal($"Gasto · Combustible · {fechaHoy}", gasto.Etiqueta);
                Assert.Equal((int)TipoGastoEnum.Combustible, gasto.TipoGasto);
                Assert.Equal(25m, gasto.Costo);
                Assert.NotNull(gasto.Observacion);
                Assert.Contains(marca, gasto.Observacion);
                Assert.Null(gasto.IdAdjunto);

                Assert.DoesNotContain(result.Data!, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == idGastoViejo);
                Assert.DoesNotContain(result.Data!, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == idGastoOtraCampania);
                Assert.DoesNotContain(result.Data!, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == idGastoAjeno);
            }

            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(2, 2, 2, "recientes-it-2", esSuperAdmin: false)))
            {
                await using var context2 = CrearContexto(accessor2);
                var servicio2 = new OfflineRecentService(
                    new UnitOfWork(context2),
                    NullLogger<OfflineRecentService>.Instance,
                    CrearUserContext(2, 2, "recientes-it-2"),
                    new ConfigurationBuilder().Build());

                var result2 = await servicio2.ObtenerRecientesAsync(2);

                Assert.True(result2.Success, result2.ErrorMessage);
                Assert.Contains(result2.Data!, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == idGastoAjeno);
                Assert.DoesNotContain(result2.Data!, o => o.Tipo == TiposAdjuntoOperacion.Siembra && o.Id == idSiembra);
                Assert.DoesNotContain(result2.Data!, o => o.Tipo == TiposAdjuntoOperacion.Gasto && o.Id == idGastoPropio);
            }
        }
        finally
        {
            await ExecuteAsync(admin,
                "DELETE FROM dbo.AdjuntoOperacion WHERE NombreArchivo LIKE @Patron OR IdEntidad = @IdSiembra AND TipoEntidad = N'siembra';",
                ("@Patron", marca + "%"), ("@IdSiembra", idSiembra));
            await ExecuteAsync(admin,
                "DELETE FROM dbo.Gastos WHERE Observacion LIKE @Patron OR Id IN (@G1, @G2, @G3, @G4);",
                ("@Patron", marca + "%"), ("@G1", idGastoPropio), ("@G2", idGastoViejo),
                ("@G3", idGastoOtraCampania), ("@G4", idGastoAjeno));
            if (idCampaniaTemporal > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Campanias WHERE Id = @Id;", ("@Id", idCampaniaTemporal));
            if (idSiembra > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Siembras WHERE Id = @Id;", ("@Id", idSiembra));
            if (idCiclo > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.CicloCultivos WHERE Id = @Id;", ("@Id", idCiclo));
            if (idTipoActividad > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.TiposActividad WHERE Id = @Id;", ("@Id", idTipoActividad));
        }
    }
}
