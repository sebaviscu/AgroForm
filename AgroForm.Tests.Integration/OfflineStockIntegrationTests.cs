using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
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
public sealed class OfflineStockIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public OfflineStockIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private static async Task EjecutarAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> EscalarAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private async Task<SqlConnection> AbrirAdminSistemaAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await EjecutarAsync(connection,
            "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;");
        return connection;
    }

    private static async Task AsegurarCatalogosGlobalesAsync(SqlConnection admin)
    {
        await EjecutarAsync(admin, """
IF NOT EXISTS (SELECT 1 FROM dbo.Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.Monedas ON;
    INSERT INTO dbo.Monedas (Id, Codigo, Nombre, Simbolo, TipoCambioReferencia)
    VALUES (1, 'ARS', 'Peso', '$', 1000);
    SET IDENTITY_INSERT dbo.Monedas OFF;
END
IF NOT EXISTS (SELECT 1 FROM dbo.TiposActividad WHERE Id = 2)
BEGIN
    SET IDENTITY_INSERT dbo.TiposActividad ON;
    INSERT INTO dbo.TiposActividad (Id, Nombre, Icono, ColorIcono)
    VALUES (2, 'Siembra', 'siembra', '#4CAF50');
    SET IDENTITY_INSERT dbo.TiposActividad OFF;
END
""");
    }

    private async Task<int> CrearLicenciaAsync(SqlConnection admin, string nombre)
        => (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", nombre));

    private async Task<int> CrearCampaniaAsync(SqlConnection admin, int idLicencia, string nombre)
        => (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, 1, @Nombre, GETDATE());
""", ("@IdLicencia", idLicencia), ("@Nombre", nombre));

    private async Task<int> CrearDepositoAsync(SqlConnection admin, int idLicencia, string nombre)
        => (int)await EscalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 1, 1);
""", ("@IdLicencia", idLicencia), ("@Nombre", nombre));

    private async Task<int> CrearProductoAsync(SqlConnection admin, int idLicencia, string nombre)
        => (int)await EscalarAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, CostoReferencia, Activo)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 1, 100, 1);
""", ("@IdLicencia", idLicencia), ("@Nombre", nombre));

    private async Task LimpiarLicenciaAsync(int idLicencia)
    {
        await using var admin = await AbrirAdminSistemaAsync();
        await EjecutarAsync(admin, """
DELETE FROM dbo.MovimientosStock WHERE IdLicencia = @L;
DELETE FROM dbo.CompraProductoDetalle WHERE IdLicencia = @L;
DELETE FROM dbo.ComprasProducto WHERE IdLicencia = @L;
DELETE FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;
DELETE FROM dbo.Siembras WHERE IdLicencia = @L;
DELETE FROM dbo.Pulverizaciones WHERE IdLicencia = @L;
DELETE FROM dbo.Fertilizaciones WHERE IdLicencia = @L;
DELETE FROM dbo.Productos WHERE IdLicencia = @L;
DELETE FROM dbo.Depositos WHERE IdLicencia = @L;
DELETE FROM dbo.Gastos WHERE IdLicencia = @L;
DELETE FROM dbo.CicloCultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Lotes WHERE IdLicencia = @L;
DELETE FROM dbo.Campos WHERE IdLicencia = @L;
DELETE FROM dbo.Cultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Campanias WHERE IdLicencia = @L;
DELETE FROM dbo.Licencias WHERE Id = @L;
""", ("@L", idLicencia));
    }

    private AppDbContext CrearContexto(TenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext(int idLicencia, int idCampania)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
        mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("it-stock-offline");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.IsAuthenticated).Returns(true);
        mock.SetupGet(u => u.User).Returns(new UserAuth
        {
            UserName = "it-stock-offline",
            IdLicencia = idLicencia,
            IdCampaña = idCampania,
            IdUsuario = 1,
            IdRol = Roles.Administrador,
            Moneda = Monedas.Peso
        });
        return mock.Object;
    }

    private sealed record Seed(
        int IdLicencia,
        int IdCampania,
        int IdCampo,
        int IdLote,
        int IdCultivo,
        int IdCiclo,
        int IdDeposito,
        int IdProducto);

    private async Task<Seed> SembrarAsync(SqlConnection admin, string sufijo)
    {
        await AsegurarCatalogosGlobalesAsync(admin);
        var idLicencia = await CrearLicenciaAsync(admin, $"Offline stock {sufijo}");
        var idCampania = await CrearCampaniaAsync(admin, idLicencia, $"Campaña {sufijo}");
        var idCampo = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", idLicencia), ("@Nombre", $"Campo {sufijo}"));
        var idLote = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, @Campo, @Campania);
""", ("@L", idLicencia), ("@Nombre", $"Lote {sufijo}"), ("@Campo", idCampo), ("@Campania", idCampania));
        var idCultivo = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Cultivos (IdLicencia, Nombre, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1);
""", ("@L", idLicencia), ("@Nombre", $"Cultivo {sufijo}"));
        var idCiclo = (int)await EscalarAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, @Lote, @Cultivo, @Campania, GETDATE());
""", ("@L", idLicencia), ("@Lote", idLote), ("@Cultivo", idCultivo), ("@Campania", idCampania));
        var idDeposito = await CrearDepositoAsync(admin, idLicencia, "Principal");
        var idProducto = await CrearProductoAsync(admin, idLicencia, "Semilla");
        return new Seed(idLicencia, idCampania, idCampo, idLote, idCultivo, idCiclo, idDeposito, idProducto);
    }

    private static Siembra CrearSiembra(Seed seed) => new()
    {
        IdCampania = seed.IdCampania,
        IdLote = seed.IdLote,
        IdCultivo = seed.IdCultivo,
        IdCicloCultivo = seed.IdCiclo,
        IdTipoActividad = 2,
        IdMoneda = (int)Monedas.Peso,
        Fecha = TimeHelper.GetArgentinaTime(),
        Observacion = "Siembra offline",
        IdProductoStock = seed.IdProducto,
        CantidadProductoStock = 5m,
        IdDepositoStock = seed.IdDeposito
    };

    [Fact]
    public async Task EditarSiembraSinIdCicloCultivo_ConservaCicloYActualizaCampo()
    {
        await using var admin = await AbrirAdminSistemaAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessorAlta = new TenantScopeAccessor();
            using (accessorAlta.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using var context = CrearContexto(accessorAlta);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                var actividadService = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);

                var siembra = CrearSiembra(seed);
                siembra.IdProductoStock = null;
                siembra.CantidadProductoStock = null;
                siembra.IdDepositoStock = null;
                var alta = await actividadService.SaveActividadAsync(new List<ILabor> { siembra });
                Assert.True(alta.Success, alta.ErrorMessage);
            }

            int laborId;
            var accessorLeer = new TenantScopeAccessor();
            using (accessorLeer.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using var context = CrearContexto(accessorLeer);
                laborId = (await context.Siembras.AsNoTracking().SingleAsync()).Id;
            }

            var accessorEdicion = new TenantScopeAccessor();
            using (accessorEdicion.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using var context = CrearContexto(accessorEdicion);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                var actividadService = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);

                var cambios = CrearSiembra(seed);
                cambios.Id = laborId;
                cambios.IdCicloCultivo = 0;
                cambios.IdProductoStock = null;
                cambios.CantidadProductoStock = null;
                cambios.IdDepositoStock = null;
                cambios.Observacion = "Siembra editada sin ciclo";
                var edicion = await actividadService.UpdateActividadAsync(cambios);
                Assert.True(edicion.Success, edicion.ErrorMessage);
            }

            var accessorVerificacion = new TenantScopeAccessor();
            using (accessorVerificacion.BeginScope(
                       new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using var verificacion = CrearContexto(accessorVerificacion);
                var siembra = await verificacion.Siembras.AsNoTracking().SingleAsync(s => s.Id == laborId);
                Assert.Equal(seed.IdCiclo, siembra.IdCicloCultivo);
                Assert.Equal("Siembra editada sin ciclo", siembra.Observacion);
            }
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task EditarLaborRecienteConStockDesdeOffline_NoGeneraMovimientosNuevos()
    {
        await using var admin = await AbrirAdminSistemaAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessorAlta = new TenantScopeAccessor();
            using (accessorAlta.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using var context = CrearContexto(accessorAlta);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                var actividadService = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);

                var alta = await actividadService.SaveActividadAsync(new List<ILabor> { CrearSiembra(seed) });
                Assert.True(alta.Success, alta.ErrorMessage);
            }

            int laborId;
            var accessorLeer = new TenantScopeAccessor();
            using (accessorLeer.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using var context = CrearContexto(accessorLeer);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var recientesService = new OfflineRecentService(
                    new UnitOfWork(context),
                    NullLogger<OfflineRecentService>.Instance,
                    user,
                    new ConfigurationBuilder().Build());
                var recientes = await recientesService.ObtenerRecientesAsync(seed.IdCampania);
                Assert.True(recientes.Success, recientes.ErrorMessage);
                var dto = Assert.Single(recientes.Data!, o => o.Tipo == TiposAdjuntoOperacion.Siembra);
                laborId = dto.Id;
                Assert.Equal(seed.IdProducto, dto.DatosEspecificos.IdProductoStock);
                Assert.Equal(5m, dto.DatosEspecificos.CantidadProductoStock);
                Assert.Equal(seed.IdDeposito, dto.DatosEspecificos.IdDepositoStock);
            }

            var accessorEdicion = new TenantScopeAccessor();
            using (accessorEdicion.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using (var contextLectura = CrearContexto(accessorEdicion))
                {
                    var siembraActual = await contextLectura.Siembras.AsNoTracking().SingleAsync(s => s.Id == laborId);
                    Assert.Equal(seed.IdProducto, siembraActual.IdProductoStock);
                    Assert.Equal(5m, siembraActual.CantidadProductoStock);
                    Assert.Equal(seed.IdDeposito, siembraActual.IdDepositoStock);
                }

                await using var context = CrearContexto(accessorEdicion);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                var actividadService = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);

                var cambios = CrearSiembra(seed);
                cambios.Id = laborId;
                cambios.Observacion = "Siembra offline editada";
                var edicion = await actividadService.UpdateActividadAsync(cambios);
                Assert.True(edicion.Success, edicion.ErrorMessage);
            }

            var accessorVerificacion = new TenantScopeAccessor();
            using (accessorVerificacion.BeginScope(
                       new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock-offline", false)))
            {
                await using var verificacion = CrearContexto(accessorVerificacion);
                Assert.Equal(1, await verificacion.MovimientosStock.CountAsync());
                Assert.Equal(-5m, (await verificacion.StocksProductoDeposito.AsNoTracking().SingleAsync()).Cantidad);
                var siembra = await verificacion.Siembras.AsNoTracking().SingleAsync(s => s.Id == laborId);
                Assert.Equal("Siembra offline editada", siembra.Observacion);
                Assert.Equal(seed.IdProducto, siembra.IdProductoStock);
                Assert.Equal(5m, siembra.CantidadProductoStock);
                Assert.Equal(seed.IdDeposito, siembra.IdDepositoStock);
            }
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }
}
