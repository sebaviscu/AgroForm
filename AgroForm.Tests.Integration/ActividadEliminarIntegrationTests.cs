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
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class ActividadEliminarIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public ActividadEliminarIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
""";
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private static async Task<int> ExecuteAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext()
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(1);
        mock.SetupGet(u => u.IdCampaña).Returns(1);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("eliminar-it");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        return mock.Object;
    }

    private sealed record SiembraSembrada(long IdSiembra, long IdCiclo, long IdTipoActividad);

    private async Task<SiembraSembrada> SembrarSiembraAsync(SqlConnection admin, string marca)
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
        var idTipo = await ScalarLongAsync(admin, """
INSERT INTO dbo.TiposActividad (Nombre, Icono, ColorIcono)
OUTPUT INSERTED.Id
VALUES (N'Siembra', N'siembra', N'#4CAF50');
""");
        var idCultivo = await ScalarLongAsync(admin, """
SELECT TOP 1 Id FROM dbo.Cultivos WHERE Nombre = N'Cultivo global';
""");
        var idCiclo = await ScalarLongAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (1, 1, @IdCultivo, 1, GETDATE());
""", ("@IdCultivo", idCultivo));
        var idSiembra = await ScalarLongAsync(admin, """
INSERT INTO dbo.Siembras
    (IdCampania, IdLicencia, Fecha, Observacion, IdLote, IdTipoActividad, IdCultivo, IdMoneda, IdCicloCultivo)
OUTPUT INSERTED.Id
VALUES (1, 1, GETDATE(), @Observacion, 1, @IdTipo, @IdCultivo, 1, @IdCiclo);
""", ("@Observacion", marca), ("@IdTipo", idTipo), ("@IdCultivo", idCultivo), ("@IdCiclo", idCiclo));
        return new SiembraSembrada(idSiembra, idCiclo, idTipo);
    }

    private async Task LimpiarSiembraAsync(SqlConnection admin, SiembraSembrada sembrada)
    {
        if (sembrada.IdSiembra > 0)
            await ExecuteAsync(admin, "DELETE FROM dbo.Siembras WHERE Id = @Id;", ("@Id", sembrada.IdSiembra));
        if (sembrada.IdCiclo > 0)
            await ExecuteAsync(admin, "DELETE FROM dbo.CicloCultivos WHERE Id = @Id;", ("@Id", sembrada.IdCiclo));
        if (sembrada.IdTipoActividad > 0)
            await ExecuteAsync(admin, "DELETE FROM dbo.TiposActividad WHERE Id = @Id;", ("@Id", sembrada.IdTipoActividad));
    }

    [Fact]
    public async Task EliminarActividadAsync_NoExiste_ConSqlReal_DevuelveNotFoundYRevierteTransaccion()
    {
        var accessor = new TenantScopeAccessor();
        using var scope = accessor.BeginScope(new TenantScope(1, 1, 1, "eliminar-it", esSuperAdmin: false));
        await using var context = CrearContexto(accessor);
        var servicio = new ActividadService(
            NullLogger<ActividadService>.Instance,
            CrearUserContext(),
            new UnitOfWork(context),
            context,
            new Mock<IStockService>().Object);

        var result = await servicio.EliminarActividadAsync(999999, TipoActividadEnum.Siembra);

        Assert.False(result.Success);
        Assert.Equal("NOT_FOUND", result.ErrorCode);
    }

    [Fact]
    public async Task EliminarActividadAsync_ConSqlReal_CubreReversionFallidaExitoYExcepcion()
    {
        var marca = "elim-" + Guid.NewGuid().ToString("N")[..8];
        await using var admin = await OpenAdminAsync();
        var sembrada = await SembrarSiembraAsync(admin, marca);
        try
        {
            // 1. Reversión de stock falla: rollback y la labor sigue existiendo.
            var stockFalla = new Mock<IStockService>();
            stockFalla.Setup(s => s.RevertirConsumoLaborAsync((int)sembrada.IdSiembra, (int)TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.Failure("No reversible", "VALIDATION_ERROR"));
            var accessor1 = new TenantScopeAccessor();
            using (accessor1.BeginScope(new TenantScope(1, 1, 1, "eliminar-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor1);
                var servicio = new ActividadService(
                    NullLogger<ActividadService>.Instance,
                    CrearUserContext(),
                    new UnitOfWork(context),
                    context,
                    stockFalla.Object);

                var fallo = await servicio.EliminarActividadAsync(
                    (int)sembrada.IdSiembra, TipoActividadEnum.Siembra);

                Assert.False(fallo.Success);
                Assert.Equal("VALIDATION_ERROR", fallo.ErrorCode);
            }
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE Id = @Id;", ("@Id", sembrada.IdSiembra)));

            // 2. Excepción durante la reversión: rollback controlado y la labor sigue existiendo.
            var stockExcepcion = new Mock<IStockService>();
            stockExcepcion.Setup(s => s.RevertirConsumoLaborAsync((int)sembrada.IdSiembra, (int)TipoActividadEnum.Siembra))
                .ThrowsAsync(new InvalidOperationException("fallo stock"));
            var accessor2 = new TenantScopeAccessor();
            using (accessor2.BeginScope(new TenantScope(1, 1, 1, "eliminar-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor2);
                var servicio = new ActividadService(
                    NullLogger<ActividadService>.Instance,
                    CrearUserContext(),
                    new UnitOfWork(context),
                    context,
                    stockExcepcion.Object);

                var fallo = await servicio.EliminarActividadAsync(
                    (int)sembrada.IdSiembra, TipoActividadEnum.Siembra);

                Assert.False(fallo.Success);
                Assert.Equal("DATABASE_ERROR", fallo.ErrorCode);
            }
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE Id = @Id;", ("@Id", sembrada.IdSiembra)));

            // 3. Éxito: elimina y confirma la transacción.
            var stockOk = new Mock<IStockService>();
            stockOk.Setup(s => s.RevertirConsumoLaborAsync((int)sembrada.IdSiembra, (int)TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.SuccessResult());
            var accessor3 = new TenantScopeAccessor();
            using (accessor3.BeginScope(new TenantScope(1, 1, 1, "eliminar-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor3);
                var servicio = new ActividadService(
                    NullLogger<ActividadService>.Instance,
                    CrearUserContext(),
                    new UnitOfWork(context),
                    context,
                    stockOk.Object);

                var exito = await servicio.EliminarActividadAsync(
                    (int)sembrada.IdSiembra, TipoActividadEnum.Siembra);

                Assert.True(exito.Success, exito.ErrorMessage);
            }
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE Id = @Id;", ("@Id", sembrada.IdSiembra)));
        }
        finally
        {
            await LimpiarSiembraAsync(admin, sembrada);
        }
    }

    [Fact]
    public async Task EliminarActividadAsync_ConTransaccionExistente_NoIniciaNiConfirmaPropia()
    {
        var marca = "elim-tx-" + Guid.NewGuid().ToString("N")[..8];
        await using var admin = await OpenAdminAsync();
        var sembrada = await SembrarSiembraAsync(admin, marca);
        try
        {
            var stockOk = new Mock<IStockService>();
            stockOk.Setup(s => s.RevertirConsumoLaborAsync((int)sembrada.IdSiembra, (int)TipoActividadEnum.Siembra))
                .ReturnsAsync(OperationResult.SuccessResult());
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "eliminar-it", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                await using var transaccion = await context.Database.BeginTransactionAsync();
                var servicio = new ActividadService(
                    NullLogger<ActividadService>.Instance,
                    CrearUserContext(),
                    new UnitOfWork(context),
                    context,
                    stockOk.Object);

                var resultado = await servicio.EliminarActividadAsync(
                    (int)sembrada.IdSiembra, TipoActividadEnum.Siembra);

                Assert.True(resultado.Success, resultado.ErrorMessage);
                await transaccion.RollbackAsync();
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE Id = @Id;", ("@Id", sembrada.IdSiembra)));
        }
        finally
        {
            await LimpiarSiembraAsync(admin, sembrada);
        }
    }
}
