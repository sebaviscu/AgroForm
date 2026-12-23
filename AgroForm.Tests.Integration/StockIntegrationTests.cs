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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration
{
    [Collection("SqlServer")]
    public sealed class StockIntegrationTests
    {
        private readonly SqlServerFixture _fixture;

        public StockIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

        private static async Task EjecutarAsync(SqlConnection connection, string sql, params (string Nombre, object? Valor)[] parametros)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 120;
            foreach (var (nombre, valor) in parametros)
                command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
            await command.ExecuteNonQueryAsync();
        }

        private static async Task<long> EscalarAsync(SqlConnection connection, string sql, params (string Nombre, object? Valor)[] parametros)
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

        private async Task<SqlConnection> AbrirAppAsync(int idLicencia)
        {
            var connection = new SqlConnection(_fixture.AppConnectionString);
            await connection.OpenAsync();
            await EjecutarAsync(connection, """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 0, @read_only = 0;
""", ("@IdLicencia", idLicencia));
            return connection;
        }

        private async Task AsegurarCatalogosGlobalesAsync(SqlConnection admin)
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
        {
            return (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", nombre));
        }

        private async Task<int> CrearCampaniaAsync(SqlConnection admin, int idLicencia, string nombre)
        {
            return (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, 1, @Nombre, GETDATE());
""", ("@IdLicencia", idLicencia), ("@Nombre", nombre));
        }

        private async Task<int> CrearDepositoAsync(SqlConnection admin, int idLicencia, string nombre, bool predeterminado)
        {
            return (int)await EscalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 1, @Predeterminado);
""", ("@IdLicencia", idLicencia), ("@Nombre", nombre), ("@Predeterminado", predeterminado));
        }

        private async Task<int> CrearProductoAsync(SqlConnection admin, int idLicencia, string nombre, decimal costo)
        {
            return (int)await EscalarAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, CostoReferencia, Activo)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 1, @Costo, 1);
""", ("@IdLicencia", idLicencia), ("@Nombre", nombre), ("@Costo", costo));
        }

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

        private AppDbContext CrearContexto(TenantScopeAccessor accessor, params IInterceptor[] interceptors)
        {
            var connectionString = new SqlConnectionStringBuilder(_fixture.AppConnectionString)
            {
                PersistSecurityInfo = true
            }.ConnectionString;
            var builder = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(connectionString)
                .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString));
            foreach (var interceptor in interceptors)
                builder.AddInterceptors(interceptor);

            return new AppDbContext(builder.Options, NullLogger<AppDbContext>.Instance, accessor);
        }

        private static IUserContext CrearUserContext(int idLicencia, int idCampania)
        {
            var mock = new Mock<IUserContext>();
            mock.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            mock.SetupGet(u => u.IdCampaña).Returns(idCampania);
            mock.SetupGet(u => u.IdUsuario).Returns(1);
            mock.SetupGet(u => u.UserName).Returns("it-stock");
            mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            mock.SetupGet(u => u.IsAuthenticated).Returns(true);
            mock.SetupGet(u => u.User).Returns(new UserAuth
            {
                UserName = "it-stock",
                IdLicencia = idLicencia,
                IdCampaña = idCampania,
                IdUsuario = 1,
                IdRol = Roles.Administrador,
                Moneda = Monedas.Peso
            });
            return mock.Object;
        }

        private static IMonedaService CrearMonedaService(decimal tasa = 1000m)
        {
            var mock = new Mock<IMonedaService>();
            mock.Setup(s => s.ObtenerTipoCambioActualAsync())
                .ReturnsAsync(new Moneda { Id = 1, Codigo = "ARS", Nombre = "Peso", TipoCambioReferencia = tasa });
            return mock.Object;
        }

        private sealed class FailingMovimientoInterceptor : SaveChangesInterceptor
        {
            public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
                DbContextEventData eventData,
                InterceptionResult<int> result,
                CancellationToken cancellationToken = default)
            {
                if (eventData.Context!.ChangeTracker.Entries<MovimientoStock>()
                    .Any(e => e.State == EntityState.Added))
                {
                    throw new InvalidOperationException("Falla simulada al guardar movimiento de stock");
                }

                return base.SavingChangesAsync(eventData, result, cancellationToken);
            }
        }

        // ============================================================
        // RLS / FKs
        // ============================================================

        [Fact]
        public async Task EsquemaNuevo_RlsFiltraPorLicenciaYRechazaEscriturasCruzadas()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            await AsegurarCatalogosGlobalesAsync(admin);

            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var licenciaA = await CrearLicenciaAsync(admin, $"RLS stock A {sufijo}");
            var licenciaB = await CrearLicenciaAsync(admin, $"RLS stock B {sufijo}");

            try
            {
                async Task<int> SembrarAsync(int idLicencia, string marca)
                {
                    var campania = await CrearCampaniaAsync(admin, idLicencia, $"Campaña {marca}");
                    var deposito = await CrearDepositoAsync(admin, idLicencia, $"Dép {marca}", true);
                    var producto = await CrearProductoAsync(admin, idLicencia, $"Prod {marca}", 10);
                    await EjecutarAsync(admin, """
INSERT INTO dbo.StockProductoDeposito (IdLicencia, IdProducto, IdDeposito, Cantidad)
VALUES (@L, @P, @D, 5);
INSERT INTO dbo.MovimientosStock
    (IdLicencia, IdProducto, IdDeposito, Tipo, Cantidad, IdMoneda, IdCampania, Fecha, Observacion)
VALUES (@L, @P, @D, 1, 5, 1, @C, '2026-12-23', @Obs);
DECLARE @Compra INT;
INSERT INTO dbo.ComprasProducto
    (IdLicencia, Fecha, Total, TotalARS, TotalUSD, IdMoneda, IdCampania, IdDeposito)
VALUES (@L, '2026-12-23', 10, 10, 0.01, 1, @C, @D);
SET @Compra = SCOPE_IDENTITY();
INSERT INTO dbo.CompraProductoDetalle
    (IdLicencia, IdCompraProducto, IdProducto, Cantidad, PrecioUnitario, Subtotal)
VALUES (@L, @Compra, @P, 1, 10, 10);
""", ("@L", idLicencia), ("@P", producto), ("@D", deposito), ("@C", campania), ("@Obs", marca));
                    return producto;
                }

                await SembrarAsync(licenciaA, "A");
                await SembrarAsync(licenciaB, "B");

                await using (var app = await AbrirAppAsync(licenciaA))
                {
                    Assert.Equal(1, await EscalarAsync(app, "SELECT COUNT(*) FROM dbo.Depositos"));
                    Assert.Equal(1, await EscalarAsync(app, "SELECT COUNT(*) FROM dbo.Productos"));
                    Assert.Equal(1, await EscalarAsync(app, "SELECT COUNT(*) FROM dbo.StockProductoDeposito"));
                    Assert.Equal(1, await EscalarAsync(app, "SELECT COUNT(*) FROM dbo.MovimientosStock"));
                    Assert.Equal(1, await EscalarAsync(app, "SELECT COUNT(*) FROM dbo.ComprasProducto"));
                    Assert.Equal(1, await EscalarAsync(app, "SELECT COUNT(*) FROM dbo.CompraProductoDetalle"));
                    Assert.Equal(1, await EscalarAsync(app,
                        "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L", ("@L", licenciaA)));
                    Assert.Equal(0, await EscalarAsync(app,
                        "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L", ("@L", licenciaB)));

                    await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(app, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, Activo)
VALUES (@L, 'Cruzado', 1, 1);
""", ("@L", licenciaB)));

                    try
                    {
                        await EjecutarAsync(app,
                            "DELETE FROM dbo.Productos WHERE IdLicencia = @L;", ("@L", licenciaB));
                    }
                    catch (SqlException)
                    {
                        // Bloqueado por RLS.
                    }
                }

                await using var adminCheck = await AbrirAdminSistemaAsync();
                Assert.Equal(1, await EscalarAsync(adminCheck,
                    "SELECT COUNT(*) FROM dbo.Productos WHERE IdLicencia = @L", ("@L", licenciaB)));
            }
            finally
            {
                await LimpiarLicenciaAsync(licenciaA);
                await LimpiarLicenciaAsync(licenciaB);
            }
        }

        [Fact]
        public async Task FkCompuesta_ProductoDeOtraLicencia_EsRechazada()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            await AsegurarCatalogosGlobalesAsync(admin);

            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var licenciaA = await CrearLicenciaAsync(admin, $"FK stock A {sufijo}");
            var licenciaB = await CrearLicenciaAsync(admin, $"FK stock B {sufijo}");

            try
            {
                var depositoA = await CrearDepositoAsync(admin, licenciaA, "Dép A", true);
                var productoB = await CrearProductoAsync(admin, licenciaB, "Prod B", 10);

                await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(admin, """
INSERT INTO dbo.StockProductoDeposito (IdLicencia, IdProducto, IdDeposito, Cantidad)
VALUES (@LA, @P, @D, 1);
""", ("@LA", licenciaA), ("@P", productoB), ("@D", depositoA)));

                var campaniaA = await CrearCampaniaAsync(admin, licenciaA, "Campaña A");
                await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(admin, """
INSERT INTO dbo.MovimientosStock
    (IdLicencia, IdProducto, IdDeposito, Tipo, Cantidad, IdMoneda, IdCampania, Fecha)
VALUES (@LA, @P, @D, 1, 1, 1, @C, '2026-12-23');
""", ("@LA", licenciaA), ("@P", productoB), ("@D", depositoA), ("@C", campaniaA)));
            }
            finally
            {
                await LimpiarLicenciaAsync(licenciaA);
                await LimpiarLicenciaAsync(licenciaB);
            }
        }

        // ============================================================
        // Transacciones de compra y consumo
        // ============================================================

        [Fact]
        public async Task CompraYDevolucion_EnSql_ActualizaStockGastoYMovimientos()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            await AsegurarCatalogosGlobalesAsync(admin);

            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var idLicencia = await CrearLicenciaAsync(admin, $"Compra SQL {sufijo}");
            var idCampania = await CrearCampaniaAsync(admin, idLicencia, $"Campaña {sufijo}");
            var deposito1 = await CrearDepositoAsync(admin, idLicencia, "Principal", true);
            var producto1 = await CrearProductoAsync(admin, idLicencia, "Glifosato SQL", 100);
            var producto2 = await CrearProductoAsync(admin, idLicencia, "Urea SQL", 50);

            try
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-stock", false)))
                {
                    await using var context = CrearContexto(accessor);
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(idLicencia, idCampania);
                    var depositoService = new DepositoService(
                        uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    var stockService = new StockService(
                        uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                    var compraService = new CompraProductoService(
                        uow,
                        NullLogger<ServiceBase<CompraProducto>>.Instance,
                        user,
                        CrearMonedaService(),
                        stockService);

                    var creada = await compraService.CreateAsync(new CompraProducto
                    {
                        Fecha = new DateOnly(2026, 12, 23),
                        Proveedor = "Proveedor SQL",
                        NumeroComprobante = "F-1",
                        Observacion = "Compra integración",
                        IdMoneda = (int)Monedas.Peso,
                        IdDeposito = deposito1,
                        IdCampania = 99999,
                        Detalles = new List<CompraProductoDetalle>
                        {
                            new() { IdProducto = producto1, Cantidad = 3, PrecioUnitario = 100 },
                            new() { IdProducto = producto2, Cantidad = 2, PrecioUnitario = 50 }
                        }
                    });

                    Assert.True(creada.Success, creada.ErrorMessage);
                    var compra = creada.Data!;
                    Assert.Equal(idCampania, compra.IdCampania);
                    Assert.NotNull(compra.IdGasto);

                    await using (var verificacion = CrearContexto(accessor))
                    {
                        var gasto = await verificacion.Gastos.AsNoTracking().SingleAsync(g => g.Id == compra.IdGasto);
                        Assert.Equal(TipoGastoEnum.Insumos, gasto.TipoGasto);
                        Assert.Equal(400m, gasto.Costo);
                        Assert.Equal(400m, gasto.CostoARS);
                        Assert.Equal(0.4m, gasto.CostoUSD);
                        Assert.Equal(idCampania, gasto.IdCampania);
                        Assert.Equal(1, await verificacion.ComprasProducto.CountAsync());
                        Assert.Equal(2, await verificacion.ComprasProductoDetalle.CountAsync());
                        Assert.Equal(2, await verificacion.MovimientosStock.CountAsync());
                        var stock1 = await verificacion.StocksProductoDeposito.AsNoTracking()
                            .SingleAsync(s => s.IdProducto == producto1);
                        var stock2 = await verificacion.StocksProductoDeposito.AsNoTracking()
                            .SingleAsync(s => s.IdProducto == producto2);
                        Assert.Equal(3m, stock1.Cantidad);
                        Assert.Equal(2m, stock2.Cantidad);
                    }

                    var eliminada = await compraService.DeleteAsync(compra.Id);
                    Assert.True(eliminada.Success, eliminada.ErrorMessage);

                    await using (var verificacion = CrearContexto(accessor))
                    {
                        Assert.Equal(0, await verificacion.ComprasProducto.CountAsync());
                        Assert.Equal(0, await verificacion.ComprasProductoDetalle.CountAsync());
                        Assert.Equal(0, await verificacion.Gastos.CountAsync());
                        var stock = await verificacion.StocksProductoDeposito.AsNoTracking().ToListAsync();
                        Assert.All(stock, s => Assert.Equal(0m, s.Cantidad));
                        var movimientos = await verificacion.MovimientosStock.AsNoTracking()
                            .OrderBy(m => m.Id).ToListAsync();
                        Assert.Equal(4, movimientos.Count);
                        Assert.Equal(2, movimientos.Count(m => m.Tipo == TipoMovimientoStockEnum.Compra));
                        Assert.Equal(2, movimientos.Count(m => m.Tipo == TipoMovimientoStockEnum.Devolucion));
                        Assert.All(movimientos.Where(m => m.Tipo == TipoMovimientoStockEnum.Devolucion),
                            m => Assert.True(m.Cantidad < 0));
                    }
                }
            }
            finally
            {
                await LimpiarLicenciaAsync(idLicencia);
            }
        }

        [Fact]
        public async Task Compra_FallaAlGuardarMovimiento_RevierteTransaccionCompleta()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            await AsegurarCatalogosGlobalesAsync(admin);

            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var idLicencia = await CrearLicenciaAsync(admin, $"Compra rollback {sufijo}");
            var idCampania = await CrearCampaniaAsync(admin, idLicencia, $"Campaña {sufijo}");
            var deposito = await CrearDepositoAsync(admin, idLicencia, "Principal", true);
            var producto = await CrearProductoAsync(admin, idLicencia, "Glifosato rollback", 100);

            try
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "it-stock", false)))
                {
                    await using var context = CrearContexto(accessor, new FailingMovimientoInterceptor());
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(idLicencia, idCampania);
                    var depositoService = new DepositoService(
                        uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    var stockService = new StockService(
                        uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                    var compraService = new CompraProductoService(
                        uow,
                        NullLogger<ServiceBase<CompraProducto>>.Instance,
                        user,
                        CrearMonedaService(),
                        stockService);

                    var resultado = await compraService.CreateAsync(new CompraProducto
                    {
                        Fecha = new DateOnly(2026, 12, 23),
                        IdMoneda = (int)Monedas.Peso,
                        IdDeposito = deposito,
                        Detalles = new List<CompraProductoDetalle>
                        {
                            new() { IdProducto = producto, Cantidad = 2, PrecioUnitario = 100 }
                        }
                    });

                    Assert.False(resultado.Success);
                    Assert.Equal("DATABASE_ERROR", resultado.ErrorCode);
                }

                await using var verificacionAdmin = await AbrirAdminSistemaAsync();
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.Gastos WHERE IdLicencia = @L", ("@L", idLicencia)));
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.ComprasProducto WHERE IdLicencia = @L", ("@L", idLicencia)));
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.CompraProductoDetalle WHERE IdLicencia = @L", ("@L", idLicencia)));
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L", ("@L", idLicencia)));
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.StockProductoDeposito WHERE IdLicencia = @L", ("@L", idLicencia)));
            }
            finally
            {
                await LimpiarLicenciaAsync(idLicencia);
            }
        }

        [Fact]
        public async Task OfflineIdempotente_LaborConConsumo_EnSql_CreaUnaSolaVezYReintentoEsIdempotente()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var seed = await SembrarLaborAsync(admin, sufijo);
            var clave = $"offline-{sufijo}";

            try
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false)))
                {
                    await using (var context = CrearContexto(accessor))
                    {
                        var uow = new UnitOfWork(context);
                        var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                        var depositoService = new DepositoService(
                            uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                        var stockService = new StockService(
                            uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                        var actividadService = new ActividadService(
                            NullLogger<ActividadService>.Instance,
                            user,
                            uow,
                            context,
                            stockService);
                        var idempotente = new OperacionIdempotenteService(
                            uow, NullLogger<OperacionIdempotenteService>.Instance, user);

                        var primera = await idempotente.EjecutarConIdempotenciaAsync(
                            clave,
                            TiposOperacionIdempotente.Labor,
                            () => actividadService.SaveActividadAsync(new List<ILabor> { CrearSiembra(seed) }));

                        Assert.True(primera.Success, primera.ErrorMessage);
                        Assert.False(primera.Data!.YaSincronizada);
                    }

                    // Reintento de la misma clave (PWA offline): no duplica labor ni consumo.
                    await using (var context = CrearContexto(accessor))
                    {
                        var uow = new UnitOfWork(context);
                        var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                        var depositoService = new DepositoService(
                            uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                        var stockService = new StockService(
                            uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                        var actividadService = new ActividadService(
                            NullLogger<ActividadService>.Instance,
                            user,
                            uow,
                            context,
                            stockService);
                        var idempotente = new OperacionIdempotenteService(
                            uow, NullLogger<OperacionIdempotenteService>.Instance, user);

                        var reintento = await idempotente.EjecutarConIdempotenciaAsync(
                            clave,
                            TiposOperacionIdempotente.Labor,
                            () => actividadService.SaveActividadAsync(new List<ILabor> { CrearSiembra(seed) }));

                        Assert.True(reintento.Success, reintento.ErrorMessage);
                        Assert.True(reintento.Data!.YaSincronizada);
                    }

                    await using (var verificacion = CrearContexto(accessor))
                    {
                        Assert.Equal(1, await verificacion.Siembras.CountAsync());
                        Assert.Equal(1, await verificacion.MovimientosStock.CountAsync());
                        Assert.Equal(1, await verificacion.OperacionesIdempotentes.CountAsync());
                        var stock = await verificacion.StocksProductoDeposito.AsNoTracking().SingleAsync();
                        Assert.Equal(-5m, stock.Cantidad);
                    }
                }
            }
            finally
            {
                await LimpiarLicenciaAsync(seed.IdLicencia);
            }
        }

        [Fact]
        public async Task AjustesConcurrentes_EnSql_CreanFilaYNoPierdenActualizaciones()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var seed = await SembrarLaborAsync(admin, sufijo);

            try
            {
                var tareas = Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
                {
                    var accessor = new TenantScopeAccessor();
                    using var scope = accessor.BeginScope(
                        new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false));
                    await using var context = CrearContexto(accessor);
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                    var depositoService = new DepositoService(
                        uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    var stockService = new StockService(
                        uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);

                    var resultado = await stockService.RegistrarAjusteAsync(
                        seed.IdProducto, seed.IdDeposito, 1m, "Ajuste concurrente");
                    return resultado;
                })).ToList();

                var resultados = await Task.WhenAll(tareas);
                Assert.All(resultados, r => Assert.True(r.Success, r.ErrorMessage));

                var accessorVerificacion = new TenantScopeAccessor();
                using var scopeVerificacion = accessorVerificacion.BeginScope(
                    new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false));
                await using var verificacion = CrearContexto(accessorVerificacion);
                var stock = await verificacion.StocksProductoDeposito.AsNoTracking().SingleAsync();
                Assert.Equal(5m, stock.Cantidad);
                Assert.Equal(5, await verificacion.MovimientosStock.CountAsync());
            }
            finally
            {
                await LimpiarLicenciaAsync(seed.IdLicencia);
            }
        }

        [Fact]
        public async Task TransferenciasCruzadasConcurrentes_EnSql_NoPierdenSaldoNiDeadlock()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var seed = await SembrarLaborAsync(admin, sufijo);
            var deposito2 = await CrearDepositoAsync(admin, seed.IdLicencia, "Sucursal concurrencia", false);

            try
            {
                var accessorBase = new TenantScopeAccessor();
                using (accessorBase.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false)))
                {
                    await using var context = CrearContexto(accessorBase);
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                    var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);

                    Assert.True((await stockService.RegistrarAjusteAsync(seed.IdProducto, seed.IdDeposito, 10m, "Inicial A")).Success);
                    Assert.True((await stockService.RegistrarAjusteAsync(seed.IdProducto, deposito2, 10m, "Inicial B")).Success);
                }

                var tareas = new List<Task<OperationResult<List<MovimientoStock>>>>();
                for (var i = 0; i < 3; i++)
                {
                    tareas.Add(Task.Run(async () =>
                    {
                        var accessor = new TenantScopeAccessor();
                        using var scope = accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false));
                        await using var context = CrearContexto(accessor);
                        var uow = new UnitOfWork(context);
                        var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                        var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                        var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                        return await stockService.RegistrarTransferenciaAsync(seed.IdProducto, seed.IdDeposito, deposito2, 1m, "Ida");
                    }));
                    tareas.Add(Task.Run(async () =>
                    {
                        var accessor = new TenantScopeAccessor();
                        using var scope = accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false));
                        await using var context = CrearContexto(accessor);
                        var uow = new UnitOfWork(context);
                        var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                        var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                        var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                        return await stockService.RegistrarTransferenciaAsync(seed.IdProducto, deposito2, seed.IdDeposito, 1m, "Vuelta");
                    }));
                }

                var resultados = await Task.WhenAll(tareas);
                Assert.All(resultados, r => Assert.True(r.Success, r.ErrorMessage));

                var accessorVerificacion = new TenantScopeAccessor();
                using var scopeVerificacion = accessorVerificacion.BeginScope(
                    new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false));
                await using var verificacion = CrearContexto(accessorVerificacion);
                var stocks = await verificacion.StocksProductoDeposito.AsNoTracking().ToListAsync();
                Assert.Equal(10m, stocks.Single(s => s.IdDeposito == seed.IdDeposito).Cantidad);
                Assert.Equal(10m, stocks.Single(s => s.IdDeposito == deposito2).Cantidad);
            }
            finally
            {
                await LimpiarLicenciaAsync(seed.IdLicencia);
            }
        }

        [Fact]
        public async Task DepositoPredeterminadoConcurrente_EnSql_CreaUnoSolo()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var idLicencia = await CrearLicenciaAsync(admin, $"Depósito concurrente {sufijo}");
            var idCampania = await CrearCampaniaAsync(admin, idLicencia, $"Campaña {sufijo}");

            try
            {
                var tareas = Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
                {
                    var accessor = new TenantScopeAccessor();
                    using var scope = accessor.BeginScope(
                        new TenantScope(idLicencia, idCampania, 1, "it-stock", false));
                    await using var context = CrearContexto(accessor);
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(idLicencia, idCampania);
                    var service = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    return await service.ObtenerDepositoPredeterminadoAsync();
                })).ToList();

                var resultados = await Task.WhenAll(tareas);
                Assert.All(resultados, r => Assert.True(r.Success, r.ErrorMessage));
                Assert.Single(resultados.Select(r => r.Data!.Id).Distinct());

                await using var verificacionAdmin = await AbrirAdminSistemaAsync();
                Assert.Equal(1, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.Depositos WHERE IdLicencia = @L", ("@L", idLicencia)));
            }
            finally
            {
                await LimpiarLicenciaAsync(idLicencia);
            }
        }

        [Fact]
        public async Task FkMovimientosStock_CompraDeOtraLicencia_EsRechazada()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            await AsegurarCatalogosGlobalesAsync(admin);
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var licenciaA = await CrearLicenciaAsync(admin, $"FK mov A {sufijo}");
            var licenciaB = await CrearLicenciaAsync(admin, $"FK mov B {sufijo}");

            try
            {
                var campaniaA = await CrearCampaniaAsync(admin, licenciaA, $"Campaña A {sufijo}");
                var campaniaB = await CrearCampaniaAsync(admin, licenciaB, $"Campaña B {sufijo}");
                var depositoA = await CrearDepositoAsync(admin, licenciaA, "Dep A", true);
                var depositoB = await CrearDepositoAsync(admin, licenciaB, "Dep B", true);
                var productoA = await CrearProductoAsync(admin, licenciaA, "Prod A", 10);
                var productoB = await CrearProductoAsync(admin, licenciaB, "Prod B", 10);

                var compraB = (int)await EscalarAsync(admin, """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.ComprasProducto (IdLicencia, Fecha, Total, TotalARS, TotalUSD, IdMoneda, IdCampania, IdDeposito)
OUTPUT INSERTED.Id
VALUES (@L, '2026-12-23', 10, 10, 0.01, 1, @C, @D);
""", ("@L", licenciaB), ("@C", campaniaB), ("@D", depositoB));
                var detalleB = (int)await EscalarAsync(admin, """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.CompraProductoDetalle (IdLicencia, IdCompraProducto, IdProducto, Cantidad, PrecioUnitario, Subtotal)
OUTPUT INSERTED.Id
VALUES (@L, @Compra, @P, 1, 10, 10);
""", ("@L", licenciaB), ("@Compra", compraB), ("@P", productoB));

                // Movimiento de licencia A apuntando a compra/detalle de licencia B: rechazado por FK compuesta.
                await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(admin, """
INSERT INTO dbo.MovimientosStock
    (IdLicencia, IdProducto, IdDeposito, Tipo, Cantidad, IdMoneda, IdCampania, IdCompraProducto, IdCompraProductoDetalle, Fecha)
VALUES (@L, @P, @D, 1, 1, 1, @C, @Compra, @Detalle, '2026-12-23');
""", ("@L", licenciaA), ("@P", productoA), ("@D", depositoA), ("@C", campaniaA),
                    ("@Compra", compraB), ("@Detalle", detalleB)));

                // Movimiento válido de B y luego borrado de compra: la FK ON DELETE SET NULL limpia los IDs.
                var movimientoB = (int)await EscalarAsync(admin, """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.MovimientosStock
    (IdLicencia, IdProducto, IdDeposito, Tipo, Cantidad, IdMoneda, IdCampania, IdCompraProducto, IdCompraProductoDetalle, Fecha)
OUTPUT INSERTED.Id
VALUES (@L, @P, @D, 1, 1, 1, @C, @Compra, @Detalle, '2026-12-23');
""", ("@L", licenciaB), ("@P", productoB), ("@D", depositoB), ("@C", campaniaB),
                    ("@Compra", compraB), ("@Detalle", detalleB));

                await EjecutarAsync(admin, """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
UPDATE dbo.MovimientosStock SET IdCompraProducto = NULL, IdCompraProductoDetalle = NULL WHERE Id = @Mov;
DELETE FROM dbo.CompraProductoDetalle WHERE Id = @Detalle;
DELETE FROM dbo.ComprasProducto WHERE Id = @Compra;
""", ("@Mov", movimientoB), ("@Detalle", detalleB), ("@Compra", compraB));

                Assert.Equal(1, await EscalarAsync(admin,
                    "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE Id = @Mov AND IdCompraProducto IS NULL AND IdCompraProductoDetalle IS NULL",
                    ("@Mov", movimientoB)));
            }
            finally
            {
                await LimpiarLicenciaAsync(licenciaA);
                await LimpiarLicenciaAsync(licenciaB);
            }
        }

        private async Task<(int IdLicencia, int IdCampania, int IdCampo, int IdLote, int IdCultivo, int IdCiclo, int IdDeposito, int IdProducto)>
            SembrarLaborAsync(SqlConnection admin, string sufijo)
        {
            await AsegurarCatalogosGlobalesAsync(admin);
            var idLicencia = await CrearLicenciaAsync(admin, $"Labor SQL {sufijo}");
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
            var idDeposito = await CrearDepositoAsync(admin, idLicencia, "Principal", true);
            var idProducto = await CrearProductoAsync(admin, idLicencia, "Glifosato labor", 100);
            return (idLicencia, idCampania, idCampo, idLote, idCultivo, idCiclo, idDeposito, idProducto);
        }

        private static Siembra CrearSiembra(
            (int IdLicencia, int IdCampania, int IdCampo, int IdLote, int IdCultivo, int IdCiclo, int IdDeposito, int IdProducto) seed)
            => new()
            {
                IdCampania = seed.IdCampania,
                IdLote = seed.IdLote,
                IdCultivo = seed.IdCultivo,
                IdCicloCultivo = seed.IdCiclo,
                IdTipoActividad = 2,
                IdMoneda = (int)Monedas.Peso,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Siembra SQL",
                IdProductoStock = seed.IdProducto,
                CantidadProductoStock = 5m,
                IdDepositoStock = seed.IdDeposito
            };

        [Fact]
        public async Task ConsumoLabor_EnSql_DescuentaStockYPermiteNegativoYRevierteAlEliminar()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var seed = await SembrarLaborAsync(admin, sufijo);

            try
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false)))
                {
                    await using var context = CrearContexto(accessor);
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                    var depositoService = new DepositoService(
                        uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    var stockService = new StockService(
                        uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                    var actividadService = new ActividadService(
                        NullLogger<ActividadService>.Instance,
                        user,
                        uow,
                        context,
                        stockService);

                    var result = await actividadService.SaveActividadAsync(new List<ILabor> { CrearSiembra(seed) });
                    Assert.True(result.Success, result.ErrorMessage);

                    int laborId;
                    await using (var verificacion = CrearContexto(accessor))
                    {
                        var siembra = await verificacion.Siembras.AsNoTracking().SingleAsync();
                        laborId = siembra.Id;
                        var movimiento = await verificacion.MovimientosStock.AsNoTracking().SingleAsync();
                        Assert.Equal(TipoMovimientoStockEnum.Consumo, movimiento.Tipo);
                        Assert.Equal(-5m, movimiento.Cantidad);
                        Assert.Equal(laborId, movimiento.IdLabor);
                        Assert.Equal(-5m, (await verificacion.StocksProductoDeposito.AsNoTracking().SingleAsync()).Cantidad);
                    }

                    await actividadService.DeteleActividadAsync(laborId, TipoActividadEnum.Siembra);

                    await using (var verificacion = CrearContexto(accessor))
                    {
                        Assert.Equal(0, await verificacion.Siembras.CountAsync());
                        var movimientos = await verificacion.MovimientosStock.AsNoTracking()
                            .OrderBy(m => m.Id).ToListAsync();
                        Assert.Equal(2, movimientos.Count);
                        Assert.Equal(TipoMovimientoStockEnum.Devolucion, movimientos[1].Tipo);
                        Assert.Equal(5m, movimientos[1].Cantidad);
                        Assert.Equal(0m, (await verificacion.StocksProductoDeposito.AsNoTracking().SingleAsync()).Cantidad);
                    }
                }
            }
            finally
            {
                await LimpiarLicenciaAsync(seed.IdLicencia);
            }
        }

        [Fact]
        public async Task AjusteTransferenciaYEdicionLabor_EnSql_CommitenTransacciones()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var seed = await SembrarLaborAsync(admin, sufijo);
            var deposito2 = await CrearDepositoAsync(admin, seed.IdLicencia, "Sucursal", false);

            try
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false)))
                {
                    await using var context = CrearContexto(accessor);
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                    var depositoService = new DepositoService(
                        uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    var stockService = new StockService(
                        uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                    var actividadService = new ActividadService(
                        NullLogger<ActividadService>.Instance,
                        user,
                        uow,
                        context,
                        stockService);

                    var ajuste = await stockService.RegistrarAjusteAsync(seed.IdProducto, seed.IdDeposito, 10m, "Inicial");
                    Assert.True(ajuste.Success, ajuste.ErrorMessage);

                    var transferencia = await stockService.RegistrarTransferenciaAsync(
                        seed.IdProducto, seed.IdDeposito, deposito2, 4m, "Mover");
                    Assert.True(transferencia.Success, transferencia.ErrorMessage);

                    var alta = await actividadService.SaveActividadAsync(new List<ILabor> { CrearSiembra(seed) });
                    Assert.True(alta.Success, alta.ErrorMessage);

                    int laborId;
                    await using (var verificacion = CrearContexto(accessor))
                    {
                        laborId = (await verificacion.Siembras.AsNoTracking().SingleAsync()).Id;
                        var stocks = await verificacion.StocksProductoDeposito.AsNoTracking().ToListAsync();
                        Assert.Equal(1m, stocks.Single(s => s.IdDeposito == seed.IdDeposito).Cantidad);
                        Assert.Equal(4m, stocks.Single(s => s.IdDeposito == deposito2).Cantidad);
                    }

                    var cambios = CrearSiembra(seed);
                    cambios.Id = laborId;
                    cambios.CantidadProductoStock = 2m;
                    var edicion = await actividadService.UpdateActividadAsync(cambios);
                    Assert.True(edicion.Success, edicion.ErrorMessage);

                    await using (var verificacion = CrearContexto(accessor))
                    {
                        var stock = await verificacion.StocksProductoDeposito.AsNoTracking()
                            .SingleAsync(s => s.IdDeposito == seed.IdDeposito);
                        Assert.Equal(4m, stock.Cantidad);
                        var movimientos = await verificacion.MovimientosStock.AsNoTracking().ToListAsync();
                        Assert.Equal(5, movimientos.Count);
                        var ajusteConsumo = movimientos.Single(m => m.IdLabor == laborId
                            && m.Tipo == TipoMovimientoStockEnum.Ajuste);
                        Assert.Equal(3m, ajusteConsumo.Cantidad);
                    }
                }
            }
            finally
            {
                await LimpiarLicenciaAsync(seed.IdLicencia);
            }
        }

        [Fact]
        public async Task ConsumoLabor_FallaAlGuardarMovimiento_RevierteLaborYStock()
        {
            await using var admin = await AbrirAdminSistemaAsync();
            var sufijo = Guid.NewGuid().ToString("N")[..8];
            var seed = await SembrarLaborAsync(admin, sufijo);

            try
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(seed.IdLicencia, seed.IdCampania, 1, "it-stock", false)))
                {
                    await using var context = CrearContexto(accessor, new FailingMovimientoInterceptor());
                    var uow = new UnitOfWork(context);
                    var user = CrearUserContext(seed.IdLicencia, seed.IdCampania);
                    var depositoService = new DepositoService(
                        uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                    var stockService = new StockService(
                        uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                    var actividadService = new ActividadService(
                        NullLogger<ActividadService>.Instance,
                        user,
                        uow,
                        context,
                        stockService);

                    var result = await actividadService.SaveActividadAsync(new List<ILabor> { CrearSiembra(seed) });

                    Assert.False(result.Success);
                    Assert.Equal("DATABASE_ERROR", result.ErrorCode);
                }

                await using var verificacionAdmin = await AbrirAdminSistemaAsync();
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.Siembras WHERE IdLicencia = @L", ("@L", seed.IdLicencia)));
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L", ("@L", seed.IdLicencia)));
                Assert.Equal(0, await EscalarAsync(verificacionAdmin,
                    "SELECT COUNT(*) FROM dbo.StockProductoDeposito WHERE IdLicencia = @L", ("@L", seed.IdLicencia)));
            }
            finally
            {
                await LimpiarLicenciaAsync(seed.IdLicencia);
            }
        }
    }
}
