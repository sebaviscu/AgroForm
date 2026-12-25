using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Tenancy;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class TransaccionesRetryIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public TransaccionesRetryIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
""");
        return connection;
    }

    private static async Task ExecuteAsync(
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

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    private static async Task AsegurarCatalogosGlobalesAsync(SqlConnection admin)
    {
        await ExecuteAsync(admin, """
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

    private sealed record Seed(
        int IdLicencia,
        int IdCampania,
        int IdCampo,
        int IdLote,
        int IdCultivo,
        int IdCiclo,
        int IdDeposito,
        int IdDeposito2,
        int IdProducto);

    private async Task<Seed> SembrarAsync(SqlConnection admin, string sufijo)
    {
        await AsegurarCatalogosGlobalesAsync(admin);
        var idLicencia = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", $"Retry trans {sufijo}"));
        var idCampania = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", idLicencia), ("@Nombre", $"Campaña {sufijo}"));
        var idCampo = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", idLicencia), ("@Nombre", $"Campo {sufijo}"));
        var idLote = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, @Campo, @Campania);
""", ("@L", idLicencia), ("@Nombre", $"Lote {sufijo}"), ("@Campo", idCampo), ("@Campania", idCampania));
        var idCultivo = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Cultivos (IdLicencia, Nombre, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1);
""", ("@L", idLicencia), ("@Nombre", $"Cultivo {sufijo}"));
        var idCiclo = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, @Lote, @Cultivo, @Campania, GETDATE());
""", ("@L", idLicencia), ("@Lote", idLote), ("@Cultivo", idCultivo), ("@Campania", idCampania));
        var idDeposito = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 1);
""", ("@L", idLicencia), ("@Nombre", $"Principal {sufijo}"));
        var idDeposito2 = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 0);
""", ("@L", idLicencia), ("@Nombre", $"Sucursal {sufijo}"));
        var idProducto = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, CostoReferencia, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 100, 1);
""", ("@L", idLicencia), ("@Nombre", $"Producto {sufijo}"));
        return new Seed(idLicencia, idCampania, idCampo, idLote, idCultivo, idCiclo,
            idDeposito, idDeposito2, idProducto);
    }

    private async Task LimpiarLicenciaAsync(int idLicencia)
    {
        await using var admin = await OpenAdminAsync();
        await ExecuteAsync(admin, """
DELETE FROM dbo.AdjuntoOperacion WHERE IdLicencia = @L;
DELETE FROM dbo.MovimientosStock WHERE IdLicencia = @L;
DELETE FROM dbo.CompraProductoDetalle WHERE IdLicencia = @L;
DELETE FROM dbo.ComprasProducto WHERE IdLicencia = @L;
DELETE FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;
DELETE FROM dbo.Siembras WHERE IdLicencia = @L;
DELETE FROM dbo.Pulverizaciones WHERE IdLicencia = @L;
DELETE FROM dbo.Fertilizaciones WHERE IdLicencia = @L;
DELETE FROM dbo.Gastos WHERE IdLicencia = @L;
DELETE FROM dbo.Productos WHERE IdLicencia = @L;
DELETE FROM dbo.Depositos WHERE IdLicencia = @L;
DELETE FROM dbo.CicloCultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Lotes WHERE IdLicencia = @L;
DELETE FROM dbo.Campos WHERE IdLicencia = @L;
DELETE FROM dbo.Cultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Campanias WHERE IdLicencia = @L;
DELETE FROM dbo.Usuarios WHERE IdLicencia = @L;
DELETE FROM dbo.Licencias WHERE Id = @L;
""", ("@L", idLicencia));
    }

    private AppDbContext CrearContextoRetry(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString, sql =>
                sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(30), null))
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private sealed class TransientTestException : Exception
    {
    }

    private sealed class ExceptionCaptureLogger<T> : ILogger<T>
    {
        public Exception? LastException { get; private set; }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
            => NullLogger.Instance.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (exception != null)
                LastException = exception;
        }
    }

    private sealed class ReintentarUnaVezStrategy : ExecutionStrategy
    {
        private int _reintentos;

        public ReintentarUnaVezStrategy(ExecutionStrategyDependencies dependencies)
            : base(dependencies, maxRetryCount: 2, maxRetryDelay: TimeSpan.FromSeconds(1))
        {
        }

        protected override bool ShouldRetryOn(Exception exception)
            => exception is TransientTestException && _reintentos++ == 0;

        protected override TimeSpan? GetNextDelay(Exception lastException) => TimeSpan.Zero;
    }

    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        private readonly int _fallarEn;
        private int _llamadas;

        public FailingSaveInterceptor(int fallarEn) => _fallarEn = fallarEn;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            _llamadas++;
            if (_llamadas == _fallarEn)
                throw new TransientTestException();

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private AppDbContext CrearContextoReintento(
        ITenantScopeAccessor accessor,
        FailingSaveInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString, sql =>
                sql.ExecutionStrategy(d => new ReintentarUnaVezStrategy(d)))
            .AddInterceptors(
                new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString),
                interceptor)
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private sealed class FailingCommitInterceptor : DbTransactionInterceptor
    {
        private readonly int _fallarEn;
        private int _commits;

        public FailingCommitInterceptor(int fallarEn) => _fallarEn = fallarEn;

        public int Commits => _commits;

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction,
            TransactionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            _commits++;
            if (_commits == _fallarEn)
                throw new TransientTestException();

            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }
    }

    private AppDbContext CrearContextoConCommitFallido(
        ITenantScopeAccessor accessor,
        FailingCommitInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString, sql =>
                sql.ExecutionStrategy(d => new ReintentarUnaVezStrategy(d)))
            .AddInterceptors(
                new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString),
                interceptor)
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IPlanLicenciaService CrearPlanService(IUnitOfWork uow, IUserContext user)
        => new PlanLicenciaService(uow, NullLogger<PlanLicenciaService>.Instance, user);

    private static IUserContext CrearUserContext(int idLicencia, int idCampania)
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
        mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("retry-it");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.IsAuthenticated).Returns(true);
        mock.SetupGet(u => u.User).Returns(new UserAuth
        {
            UserName = "retry-it",
            IdLicencia = idLicencia,
            IdCampaña = idCampania,
            IdUsuario = 1,
            IdRol = Roles.Administrador,
            Moneda = Monedas.Peso
        });
        return mock.Object;
    }

    private static IMonedaService CrearMonedaService()
    {
        var mock = new Mock<IMonedaService>();
        mock.Setup(s => s.ObtenerTipoCambioActualAsync())
            .ReturnsAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = 1000m });
        return mock.Object;
    }

    private static Siembra CrearSiembra(Seed seed, bool conStock)
        => new()
        {
            IdCampania = seed.IdCampania,
            IdLote = seed.IdLote,
            IdCultivo = seed.IdCultivo,
            IdCicloCultivo = seed.IdCiclo,
            IdTipoActividad = 2,
            IdMoneda = (int)Monedas.Peso,
            Fecha = TimeHelper.GetArgentinaTime(),
            Observacion = "Siembra retry",
            IdProductoStock = conStock ? seed.IdProducto : null,
            CantidadProductoStock = conStock ? 5m : null,
            IdDepositoStock = conStock ? seed.IdDeposito : null
        };

    private static (StockService Stock, DepositoService Deposito) CrearStockService(
        IUnitOfWork uow, IUserContext user)
    {
        var deposito = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
        var stock = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, deposito);
        return (stock, deposito);
    }

    [Fact]
    public async Task GastoService_DeleteAsync_ConRetry_EliminaGastoYAdjuntoYRespetaOtraLicencia()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);
        var idLicenciaAjena = (int)await ScalarLongAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", $"Retry ajena {sufijo}"));

        try
        {
            var idGasto = await ScalarLongAsync(admin, """
INSERT INTO dbo.Gastos (TipoGasto, Observacion, Fecha, Costo, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (1, @Obs, GETDATE(), 25, 1, @Campania, @Licencia);
""", ("@Obs", sufijo + "-gasto"), ("@Campania", seed.IdCampania), ("@Licencia", seed.IdLicencia));
            var idAdjuntoPropio = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate)
OUTPUT INSERTED.Id
VALUES (@L, N'gasto', @Id, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE());
""", ("@L", seed.IdLicencia), ("@Id", idGasto), ("@Nombre", sufijo + "-propia.jpg"));
            var idAdjuntoAjeno = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate)
OUTPUT INSERTED.Id
VALUES (@L, N'gasto', @Id, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE());
""", ("@L", idLicenciaAjena), ("@Id", idGasto), ("@Nombre", sufijo + "-ajena.jpg"));

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessor);
                var service = new GastoService(
                    new UnitOfWork(context), NullLogger<GastoService>.Instance,
                    CrearUserContext(seed.IdLicencia, seed.IdCampania));

                var result = await service.DeleteAsync((int)idGasto);

                Assert.True(result.Success, result.ErrorMessage);
            }

            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE Id = @Id;", ("@Id", idGasto)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoPropio)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoAjeno)));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
            await LimpiarLicenciaAsync(idLicenciaAjena);
        }
    }

    [Fact]
    public async Task ActividadService_ConRetry_CreaConStockEliminaLaborAdjuntoYRevierteStock()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            long idSiembra;
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessor);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var service = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);
                var siembra = CrearSiembra(seed, conStock: true);

                var alta = await service.SaveActividadAsync(new List<ILabor> { siembra });

                Assert.True(alta.Success, alta.ErrorMessage);
                Assert.True(siembra.Id > 0);
                idSiembra = siembra.Id;
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));
            Assert.Equal(-5m, await ScalarDecimalAsync(admin,
                "SELECT TOP 1 Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));

            await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate)
OUTPUT INSERTED.Id
VALUES (@L, N'siembra', @Id, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE());
""", ("@L", seed.IdLicencia), ("@Id", idSiembra), ("@Nombre", sufijo + "-siembra.jpg"));

            var accessorEliminar = new TenantScopeAccessor();
            using (accessorEliminar.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessorEliminar);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var service = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);

                var baja = await service.EliminarActividadAsync((int)idSiembra, TipoActividadEnum.Siembra);

                Assert.True(baja.Success, baja.ErrorMessage);
            }

            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE Id = @Id;", ("@Id", idSiembra)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE IdLicencia = @L AND IdEntidad = @Id AND TipoEntidad = N'siembra';",
                ("@L", seed.IdLicencia), ("@Id", idSiembra)));
            Assert.Equal(2, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));
            Assert.Equal(0m, await ScalarDecimalAsync(admin,
                "SELECT TOP 1 Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task ActividadService_UpdateAsync_ConRetry_PreservaIdCicloCultivo()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var idSiembra = await ScalarLongAsync(admin, """
INSERT INTO dbo.Siembras
    (IdCampania, IdLicencia, Fecha, Observacion, IdLote, IdTipoActividad, IdCultivo, IdMoneda, IdCicloCultivo, Superficie)
OUTPUT INSERTED.Id
VALUES (@Campania, @L, GETDATE(), @Obs, @Lote, 2, @Cultivo, 1, @Ciclo, 10);
""", ("@Campania", seed.IdCampania), ("@L", seed.IdLicencia), ("@Obs", sufijo + "-siembra"),
                ("@Lote", seed.IdLote), ("@Cultivo", seed.IdCultivo), ("@Ciclo", seed.IdCiclo));

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessor);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var service = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);
                var cambios = CrearSiembra(seed, conStock: false);
                cambios.Id = (int)idSiembra;
                cambios.IdCicloCultivo = 0;
                cambios.Observacion = sufijo + "-editada";

                var edicion = await service.UpdateActividadAsync(cambios);

                Assert.True(edicion.Success, edicion.ErrorMessage);
            }

            Assert.Equal(seed.IdCiclo, await ScalarLongAsync(admin,
                "SELECT IdCicloCultivo FROM dbo.Siembras WHERE Id = @Id;", ("@Id", idSiembra)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE Id = @Id AND Observacion = @Obs;",
                ("@Id", idSiembra), ("@Obs", sufijo + "-editada")));

            var accessorNoExiste = new TenantScopeAccessor();
            using (accessorNoExiste.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessorNoExiste);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var service = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);
                var inexistente = CrearSiembra(seed, conStock: false);
                inexistente.Id = 999999;

                var noExiste = await service.UpdateActividadAsync(inexistente);

                Assert.False(noExiste.Success);
                Assert.Equal("NOT_FOUND", noExiste.ErrorCode);
            }

            var accessorAmbiente = new TenantScopeAccessor();
            using (accessorAmbiente.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessorAmbiente);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var service = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);
                var strategy = context.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    await using var transaccion = await context.Database.BeginTransactionAsync();
                    var cambiosAmbiente = CrearSiembra(seed, conStock: false);
                    cambiosAmbiente.Id = (int)idSiembra;
                    cambiosAmbiente.IdCicloCultivo = 0;
                    cambiosAmbiente.Observacion = sufijo + "-ambiente";

                    var enAmbiente = await service.UpdateActividadAsync(cambiosAmbiente);

                    Assert.True(enAmbiente.Success, enAmbiente.ErrorMessage);
                    await transaccion.RollbackAsync();
                    return true;
                });
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE Id = @Id AND Observacion = @Obs;",
                ("@Id", idSiembra), ("@Obs", sufijo + "-editada")));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task StockService_ConRetry_RegistraAjusteYTransferencia()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessor);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);

                var ajuste = await stockService.RegistrarAjusteAsync(
                    seed.IdProducto, seed.IdDeposito, 10m, "Inicial");
                Assert.True(ajuste.Success, ajuste.ErrorMessage);

                var transferencia = await stockService.RegistrarTransferenciaAsync(
                    seed.IdProducto, seed.IdDeposito, seed.IdDeposito2, 4m, "Mover");
                Assert.True(transferencia.Success, transferencia.ErrorMessage);
                Assert.Equal(2, transferencia.Data!.Count);
            }

            Assert.Equal(3, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(6m, await ScalarDecimalAsync(admin,
                "SELECT Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L AND IdDeposito = @D;",
                ("@L", seed.IdLicencia), ("@D", seed.IdDeposito)));
            Assert.Equal(4m, await ScalarDecimalAsync(admin,
                "SELECT Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L AND IdDeposito = @D;",
                ("@L", seed.IdLicencia), ("@D", seed.IdDeposito2)));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task CompraProductoService_ConRetry_CreaYEliminaCompra()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            int idCompra;
            int idGastoCompra;
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessor);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var compraService = new CompraProductoService(
                    uow, NullLogger<ServiceBase<CompraProducto>>.Instance, user,
                    CrearMonedaService(), stockService);
                var compra = new CompraProducto
                {
                    Fecha = new DateOnly(2026, 12, 23),
                    Proveedor = "Proveedor retry",
                    IdMoneda = (int)Monedas.Peso,
                    IdDeposito = seed.IdDeposito,
                    Detalles = new List<CompraProductoDetalle>
                    {
                        new() { IdProducto = seed.IdProducto, Cantidad = 3m, PrecioUnitario = 100m }
                    }
                };

                var alta = await compraService.CreateAsync(compra);

                Assert.True(alta.Success, alta.ErrorMessage);
                Assert.True(compra.Id > 0);
                Assert.NotNull(compra.IdGasto);
                idCompra = compra.Id;
                idGastoCompra = compra.IdGasto.Value;
            }

            var idAdjuntoGasto = await ScalarLongAsync(admin, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationDate)
OUTPUT INSERTED.Id
VALUES (@L, N'gasto', @Id, @Nombre, N'image/jpeg', 3, 0xFFD8FF, GETDATE());
""", ("@L", seed.IdLicencia), ("@Id", idGastoCompra), ("@Nombre", sufijo + "-compra.jpg"));

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ComprasProducto WHERE Id = @Id;", ("@Id", idCompra)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(3m, await ScalarDecimalAsync(admin,
                "SELECT TOP 1 Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));

            var accessorEliminar = new TenantScopeAccessor();
            using (accessorEliminar.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoRetry(accessorEliminar);
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var compraService = new CompraProductoService(
                    uow, NullLogger<ServiceBase<CompraProducto>>.Instance, user,
                    CrearMonedaService(), stockService);

                var baja = await compraService.DeleteAsync(idCompra);

                Assert.True(baja.Success, baja.ErrorMessage);
            }

            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ComprasProducto WHERE Id = @Id;", ("@Id", idCompra)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(0, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntoOperacion WHERE Id = @Id;", ("@Id", idAdjuntoGasto)));
            Assert.Equal(2, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(0m, await ScalarDecimalAsync(admin,
                "SELECT TOP 1 Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task ActividadService_SaveAsync_ConReintentoTransitorio_ReinsertaSinDuplicar()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoReintento(accessor, new FailingSaveInterceptor(fallarEn: 2));
                var loggerActividad = new ExceptionCaptureLogger<ActividadService>();
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var service = new ActividadService(
                    loggerActividad, user, uow, context, stockService);
                var siembra = CrearSiembra(seed, conStock: true);

                var alta = await service.SaveActividadAsync(new List<ILabor> { siembra });

                Assert.True(alta.Success, loggerActividad.LastException?.ToString() ?? alta.ErrorMessage);
                Assert.True(siembra.Id > 0);
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Siembras WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(-5m, await ScalarDecimalAsync(admin,
                "SELECT TOP 1 Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task CompraProductoService_CreateAsync_ConReintentoTransitorio_NoDuplicaGastoNiCompra()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                await using var context = CrearContextoReintento(accessor, new FailingSaveInterceptor(fallarEn: 2));
                var uow = new UnitOfWork(context);
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                var (stockService, _) = CrearStockService(uow, user);
                var loggerCompra = new ExceptionCaptureLogger<ServiceBase<CompraProducto>>();
                var compraService = new CompraProductoService(
                    uow, loggerCompra, user,
                    CrearMonedaService(), stockService);
                var compra = new CompraProducto
                {
                    Fecha = new DateOnly(2026, 12, 23),
                    Proveedor = "Proveedor retry transitorio",
                    IdMoneda = (int)Monedas.Peso,
                    IdDeposito = seed.IdDeposito,
                    Detalles = new List<CompraProductoDetalle>
                    {
                        new() { IdProducto = seed.IdProducto, Cantidad = 3m, PrecioUnitario = 100m }
                    }
                };

                var alta = await compraService.CreateAsync(compra);

                Assert.True(alta.Success, loggerCompra.LastException?.ToString() ?? alta.ErrorMessage);
                Assert.True(compra.Id > 0);
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Gastos WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ComprasProducto WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;", ("@L", seed.IdLicencia)));
            Assert.Equal(3m, await ScalarDecimalAsync(admin,
                "SELECT TOP 1 Cantidad FROM dbo.StockProductoDeposito WHERE IdLicencia = @L AND IdDeposito = @D;",
                ("@L", seed.IdLicencia), ("@D", seed.IdDeposito)));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task CampoService_CreateAsyncYCreateRangeAsync_ConFalloTransitorioEnCommit_ReinsertaSinDuplicar()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);

                var interceptorAlta = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorAlta))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var campoService = new CampoService(
                        uow, NullLogger<ServiceBase<Campo>>.Instance, user, plan);
                    var campo = new Campo
                    {
                        Nombre = $"{sufijo}-campo-nested",
                        SuperficieHectareas = 100m,
                        Latitud = -34,
                        Longitud = -58,
                        Lotes = new List<Lote>
                        {
                            new()
                            {
                                Nombre = $"{sufijo}-lote-nested",
                                SuperficieHectareas = 50m
                            }
                        }
                    };

                    var alta = await campoService.CreateAsync(campo);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.True(campo.Id > 0);
                    Assert.All(campo.Lotes, l => Assert.True(l.Id > 0));
                    Assert.Equal(2, interceptorAlta.Commits);
                }

                var interceptorRango = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorRango))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var campoService = new CampoService(
                        uow, NullLogger<ServiceBase<Campo>>.Instance, user, plan);
                    var campos = new List<Campo>
                    {
                        new()
                        {
                            Nombre = $"{sufijo}-campo-rango-1",
                            Latitud = -34,
                            Longitud = -58,
                            Lotes = new List<Lote>
                            {
                                new() { Nombre = $"{sufijo}-lote-rango-1" }
                            }
                        },
                        new()
                        {
                            Nombre = $"{sufijo}-campo-rango-2",
                            Latitud = -34,
                            Longitud = -58,
                            Lotes = new List<Lote>
                            {
                                new() { Nombre = $"{sufijo}-lote-rango-2" }
                            }
                        }
                    };

                    var alta = await campoService.CreateRangeAsync(campos);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.All(campos, c => Assert.True(c.Id > 0));
                    Assert.All(campos.SelectMany(c => c.Lotes), l => Assert.True(l.Id > 0));
                    Assert.Equal(2, interceptorRango.Commits);
                }
            }

            Assert.Equal(3, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Campos WHERE IdLicencia = @L AND Nombre LIKE @P;",
                ("@L", seed.IdLicencia), ("@P", sufijo + "-campo%")));
            Assert.Equal(3, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @L AND Nombre LIKE @P;",
                ("@L", seed.IdLicencia), ("@P", sufijo + "-lote%")));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task LoteService_CreateAsyncCreateRangeYCreateRangeForCampania_ConFalloTransitorioEnCommit_ReinsertaSinDuplicar()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);

                var interceptorAlta = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorAlta))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var loteService = new LoteService(
                        uow, NullLogger<LoteService>.Instance, user, plan);
                    var lote = new Lote
                    {
                        Nombre = $"{sufijo}-lote-single",
                        IdCampo = seed.IdCampo,
                        IdCampania = seed.IdCampania,
                        SuperficieHectareas = 10m
                    };

                    var alta = await loteService.CreateAsync(lote);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.True(lote.Id > 0);
                    Assert.Equal(2, interceptorAlta.Commits);
                }

                var interceptorRango = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorRango))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var loteService = new LoteService(
                        uow, NullLogger<LoteService>.Instance, user, plan);
                    var lotes = new List<Lote>
                    {
                        new()
                        {
                            Nombre = $"{sufijo}-lote-rango-1",
                            IdCampo = seed.IdCampo,
                            IdCampania = seed.IdCampania,
                            SuperficieHectareas = 11m
                        },
                        new()
                        {
                            Nombre = $"{sufijo}-lote-rango-2",
                            IdCampo = seed.IdCampo,
                            IdCampania = seed.IdCampania,
                            SuperficieHectareas = 12m
                        }
                    };

                    var alta = await loteService.CreateRangeAsync(lotes);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.All(lotes, l => Assert.True(l.Id > 0));
                    Assert.Equal(2, interceptorRango.Commits);
                }

                var interceptorCampania = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorCampania))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var loteService = new LoteService(
                        uow, NullLogger<LoteService>.Instance, user, plan);
                    var lotes = new List<Lote>
                    {
                        new()
                        {
                            Nombre = $"{sufijo}-lote-campania-1",
                            IdCampo = seed.IdCampo,
                            SuperficieHectareas = 13m
                        },
                        new()
                        {
                            Nombre = $"{sufijo}-lote-campania-2",
                            IdCampo = seed.IdCampo,
                            SuperficieHectareas = 14m
                        }
                    };

                    var alta = await loteService.CreateRangeForCampaniaAsync(lotes, seed.IdCampania);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.All(lotes, l => Assert.True(l.Id > 0));
                    Assert.All(lotes, l => Assert.Equal(seed.IdCampania, l.IdCampania));
                    Assert.Equal(2, interceptorCampania.Commits);
                }
            }

            Assert.Equal(5, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @L AND Nombre LIKE @P;",
                ("@L", seed.IdLicencia), ("@P", sufijo + "-lote%")));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task UsuarioService_CreateAsyncYCreateRangeAsync_ConFalloTransitorioEnCommit_ReinsertaSinDuplicar()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);
        var emailSingle = $"retry-single-{sufijo}@test.local";
        var emailRango1 = $"retry-rango-1-{sufijo}@test.local";
        var emailRango2 = $"retry-rango-2-{sufijo}@test.local";

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);

                var interceptorAlta = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorAlta))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var usuarioService = new UsuarioService(
                        uow, NullLogger<ServiceBase<Usuario>>.Instance, user, accessor, plan);
                    var usuario = new Usuario
                    {
                        Nombre = "Usuario retry single",
                        Email = emailSingle,
                        Rol = Roles.Operador,
                        Activo = true,
                        PasswordHash = UsuarioService.HashPassword("Password123!")
                    };

                    var alta = await usuarioService.CreateAsync(usuario);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.True(usuario.Id > 0);
                    Assert.Equal(2, interceptorAlta.Commits);
                }

                var interceptorRango = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorRango))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var usuarioService = new UsuarioService(
                        uow, NullLogger<ServiceBase<Usuario>>.Instance, user, accessor, plan);
                    var usuarios = new List<Usuario>
                    {
                        new()
                        {
                            Nombre = "Usuario retry rango 1",
                            Email = emailRango1,
                            Rol = Roles.Operador,
                            Activo = true,
                            PasswordHash = UsuarioService.HashPassword("Password123!")
                        },
                        new()
                        {
                            Nombre = "Usuario retry rango 2",
                            Email = emailRango2,
                            Rol = Roles.Operador,
                            Activo = true,
                            PasswordHash = UsuarioService.HashPassword("Password123!")
                        }
                    };

                    var alta = await usuarioService.CreateRangeAsync(usuarios);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.All(usuarios, u => Assert.True(u.Id > 0));
                    Assert.Equal(2, interceptorRango.Commits);
                }
            }

            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE IdLicencia = @L AND Email = @Email;",
                ("@L", seed.IdLicencia), ("@Email", emailSingle)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE IdLicencia = @L AND Email = @Email;",
                ("@L", seed.IdLicencia), ("@Email", emailRango1)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Usuarios WHERE IdLicencia = @L AND Email = @Email;",
                ("@L", seed.IdLicencia), ("@Email", emailRango2)));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    [Fact]
    public async Task CampaniaService_CreateAsyncYCreateRangeAsync_ConFalloTransitorioEnCommit_ReinsertaSinDuplicar()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var seed = await SembrarAsync(admin, sufijo);

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "retry-it", false)))
            {
                var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);

                var interceptorAlta = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorAlta))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var campaniaService = new CampaniaService(
                        uow, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, plan);
                    var campania = new Campania
                    {
                        Nombre = $"{sufijo}-campania-single",
                        EstadosCampania = EstadosCamapaña.Planificada,
                        FechaInicio = TimeHelper.GetArgentinaTime(),
                        Lotes = new List<Lote>
                        {
                            new()
                            {
                                Nombre = $"{sufijo}-campania-lote-single",
                                IdCampo = seed.IdCampo,
                                SuperficieHectareas = 20m
                            }
                        }
                    };

                    var alta = await campaniaService.CreateAsync(campania);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.True(campania.Id > 0);
                    Assert.All(campania.Lotes, l => Assert.True(l.Id > 0));
                    Assert.Equal(2, interceptorAlta.Commits);
                }

                var interceptorRango = new FailingCommitInterceptor(1);
                await using (var context = CrearContextoConCommitFallido(accessor, interceptorRango))
                {
                    var uow = new UnitOfWork(context);
                    var plan = CrearPlanService(uow, user);
                    var campaniaService = new CampaniaService(
                        uow, NullLogger<ServiceBase<Campania>>.Instance, user, accessor, plan);
                    var campanias = new List<Campania>
                    {
                        new()
                        {
                            Nombre = $"{sufijo}-campania-rango-1",
                            EstadosCampania = EstadosCamapaña.Planificada,
                            FechaInicio = TimeHelper.GetArgentinaTime(),
                            Lotes = new List<Lote>
                            {
                                new()
                                {
                                    Nombre = $"{sufijo}-campania-lote-rango-1",
                                    IdCampo = seed.IdCampo
                                }
                            }
                        },
                        new()
                        {
                            Nombre = $"{sufijo}-campania-rango-2",
                            EstadosCampania = EstadosCamapaña.Planificada,
                            FechaInicio = TimeHelper.GetArgentinaTime(),
                            Lotes = new List<Lote>
                            {
                                new()
                                {
                                    Nombre = $"{sufijo}-campania-lote-rango-2",
                                    IdCampo = seed.IdCampo
                                }
                            }
                        }
                    };

                    var alta = await campaniaService.CreateRangeAsync(campanias);

                    Assert.True(alta.Success, alta.ErrorMessage);
                    Assert.All(campanias, c => Assert.True(c.Id > 0));
                    Assert.All(campanias.SelectMany(c => c.Lotes), l => Assert.True(l.Id > 0));
                    Assert.Equal(2, interceptorRango.Commits);
                }
            }

            Assert.Equal(3, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Campanias WHERE IdLicencia = @L AND Nombre LIKE @P;",
                ("@L", seed.IdLicencia), ("@P", sufijo + "-campania%")));
            Assert.Equal(3, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.Lotes WHERE IdLicencia = @L AND Nombre LIKE @P;",
                ("@L", seed.IdLicencia), ("@P", sufijo + "-campania-lote%")));
        }
        finally
        {
            await LimpiarLicenciaAsync(seed.IdLicencia);
        }
    }

    private static async Task<decimal> ScalarDecimalAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? 0m : Convert.ToDecimal(result);
    }
}
