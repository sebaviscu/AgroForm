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

[Collection("SqlServerFase2")]
public sealed class Fase2OrdenTrabajoMultiProductoIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2OrdenTrabajoMultiProductoIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private sealed record Escenario(
        int Licencia,
        int Campania,
        int Campo,
        int Lote,
        int Ciclo,
        int DepositoA,
        int DepositoB,
        int ProductoA,
        int ProductoB,
        int Usuario);

    private async Task<SqlConnection> AbrirAdminSistemaAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await EjecutarAsync(connection,
            "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;");
        return connection;
    }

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
        var resultado = await command.ExecuteScalarAsync();
        return resultado is null or DBNull ? 0 : Convert.ToInt64(resultado);
    }

    private static async Task AsegurarCatalogosLaborAsync(SqlConnection admin)
    {
        await EjecutarAsync(admin, """
IF NOT EXISTS (SELECT 1 FROM dbo.Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.Monedas ON;
    INSERT INTO dbo.Monedas (Id, Codigo, Nombre, Simbolo, TipoCambioReferencia)
    VALUES (1, 'ARS', 'Peso', '$', 1000);
    SET IDENTITY_INSERT dbo.Monedas OFF;
END
IF NOT EXISTS (SELECT 1 FROM dbo.TiposActividad WHERE Id = 3)
BEGIN
    SET IDENTITY_INSERT dbo.TiposActividad ON;
    INSERT INTO dbo.TiposActividad (Id, Nombre, Icono, ColorIcono)
    VALUES (3, 'Pulverizacion', 'ph-spray-bottle', '#FF9800');
    SET IDENTITY_INSERT dbo.TiposActividad OFF;
END
""");
    }

    private static async Task<Escenario> SembrarEscenarioAsync(
        SqlConnection admin,
        int licencia,
        string sufijo)
    {
        await AsegurarCatalogosLaborAsync(admin);
        var campania = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", licencia), ("@Nombre", "Camp Multi " + sufijo));
        var campo = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", licencia), ("@Nombre", "Campo Multi " + sufijo));
        var lote = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania, SuperficieHectareas)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, @Campo, @Campania, 100);
""", ("@L", licencia), ("@Nombre", "Lote Multi " + sufijo),
            ("@Campo", campo), ("@Campania", campania));
        var cultivo = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Cultivos (IdLicencia, Nombre, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1);
""", ("@L", licencia), ("@Nombre", "Cultivo Multi " + sufijo));
        var ciclo = (int)await EscalarAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, @Lote, @Cultivo, @Campania, GETDATE());
""", ("@L", licencia), ("@Lote", lote), ("@Cultivo", cultivo), ("@Campania", campania));
        var depositoA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 1);
""", ("@L", licencia), ("@Nombre", "Dep A " + sufijo));
        var depositoB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 0);
""", ("@L", licencia), ("@Nombre", "Dep B " + sufijo));
        var productoA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, CostoReferencia, RegistroSENASA, PrincipioActivo, CarenciaDias, PeriodoReingresoHoras, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 100, N'SENASA-IT-A', N'Glifosato', 14, 24, 1);
""", ("@L", licencia), ("@Nombre", "Prod A " + sufijo));
        var productoB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, CostoReferencia, RegistroSENASA, PrincipioActivo, CarenciaDias, PeriodoReingresoHoras, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 150, N'SENASA-IT-B', N'Atrazina', 7, 12, 1);
""", ("@L", licencia), ("@Nombre", "Prod B " + sufijo));
        var usuario = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
OUTPUT INSERTED.Id
VALUES (@L, N'Usuario IT Multi', @Email, 2, 1, 'hash', 0x00, 0);
""", ("@L", licencia), ("@Email", $"it-multi-{sufijo}@test.local"));

        return new Escenario(
            licencia, campania, campo, lote, ciclo,
            depositoA, depositoB, productoA, productoB, usuario);
    }

    private async Task<OperationResult<ConfirmarOrdenTrabajoDto>> ConfirmarDosProductosAsync(
        Escenario escenario,
        Func<StockService, IStockService>? envolverStock = null)
    {
        var accessor = new TenantScopeAccessor();
        var connectionString = new SqlConnectionStringBuilder(_fixture.AppConnectionString)
        {
            PersistSecurityInfo = true
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new[]
            {
                new KeyValuePair<string, string?>("App:PublicBaseUrl", "https://app.test"),
                new KeyValuePair<string, string?>("OrdenTrabajo:ExpiracionDias", "15")
            })
            .Build();

        var userContextMock = new Mock<IUserContext>();
        userContextMock.SetupGet(u => u.IdLicencia).Returns(escenario.Licencia);
        userContextMock.SetupGet(u => u.IdCampaña).Returns(escenario.Campania);
        userContextMock.SetupGet(u => u.IdUsuario).Returns(escenario.Usuario);
        userContextMock.SetupGet(u => u.UserName).Returns("it-multi");
        userContextMock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        userContextMock.SetupGet(u => u.IsAuthenticated).Returns(true);
        userContextMock.SetupGet(u => u.User).Returns(new UserAuth
        {
            UserName = "it-multi",
            IdLicencia = escenario.Licencia,
            IdCampaña = escenario.Campania,
            IdUsuario = escenario.Usuario,
            IdRol = Roles.Administrador,
            Moneda = Monedas.Peso
        });
        var userContext = userContextMock.Object;

        await using var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
        var uow = new UnitOfWork(context);
        var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, userContext);
        var stockService = new StockService(
            uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, userContext, depositoService);
        var stockParaActividad = envolverStock != null ? envolverStock(stockService) : stockService;
        var actividadService = new ActividadService(
            NullLogger<ActividadService>.Instance, userContext, uow, context, stockParaActividad);
        var service = new OrdenTrabajoService(
            uow,
            NullLogger<ServiceBase<OrdenTrabajo>>.Instance,
            userContext,
            accessor,
            config,
            actividadService);

        string token;
        using (accessor.BeginScope(new TenantScope(
                   escenario.Licencia, escenario.Campania, escenario.Usuario, "it-multi", false)))
        {
            var creada = await service.CrearAsync(new OrdenTrabajoInputDto
            {
                IdCampo = escenario.Campo,
                IdLote = escenario.Lote,
                TipoLabor = TipoActividadEnum.Pulverizacion,
                FechaPlanificada = new DateOnly(2026, 12, 26),
                Observaciones = "Aplicación multi integración",
                CondicionesTecnicas = "Viento 5 km/h",
                Detalles = new List<OrdenTrabajoDetalleDto>
                {
                    new()
                    {
                        IdProducto = escenario.ProductoA,
                        Dosis = 2.5m,
                        Unidad = "L",
                        IdDeposito = escenario.DepositoA
                    },
                    new()
                    {
                        IdProducto = escenario.ProductoB,
                        Dosis = 4m,
                        Unidad = "L",
                        IdDeposito = escenario.DepositoB
                    }
                }
            });
            Assert.True(creada.Success, creada.ErrorMessage);
            var enlace = await service.CrearEnlaceAsync(creada.Data!.Id, true, 15);
            Assert.True(enlace.Success, enlace.ErrorMessage);
            token = enlace.Data!.Token;
        }

        return await service.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
        {
            FechaReal = new DateOnly(2026, 12, 27),
            Observaciones = "Confirmada multi"
        });
    }

    [Fact]
    public async Task ConfirmacionMultiProducto_ConSqlReal_GeneraDosLaboresYMovimientosCoherentes()
    {
        await using var admin = await AbrirAdminSistemaAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var licencia = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", "IT Multi OK " + sufijo));

        try
        {
            var esc = await SembrarEscenarioAsync(admin, licencia, sufijo);

            var resultado = await ConfirmarDosProductosAsync(esc);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.False(resultado.Data!.YaConfirmada);
            Assert.Equal(EstadoOrdenTrabajo.Confirmada, resultado.Data.Estado);
            Assert.True(resultado.Data.IdLaborGenerada > 0);

            Assert.Equal(2, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Pulverizaciones WHERE IdLicencia = @L;", ("@L", licencia)));
            Assert.Equal(2, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L AND Cantidad < 0;",
                ("@L", licencia)));
            Assert.Equal(1, await EscalarAsync(admin, """
SELECT COUNT(*) FROM dbo.MovimientosStock
WHERE IdLicencia = @L AND IdProducto = @P AND IdDeposito = @D AND Cantidad = -2.5;
""", ("@L", licencia), ("@P", esc.ProductoA), ("@D", esc.DepositoA)));
            Assert.Equal(1, await EscalarAsync(admin, """
SELECT COUNT(*) FROM dbo.MovimientosStock
WHERE IdLicencia = @L AND IdProducto = @P AND IdDeposito = @D AND Cantidad = -4;
""", ("@L", licencia), ("@P", esc.ProductoB), ("@D", esc.DepositoB)));
            Assert.Equal(2, await EscalarAsync(admin, """
SELECT COUNT(*) FROM dbo.StockProductoDeposito
WHERE IdLicencia = @L AND Cantidad < 0;
""", ("@L", licencia)));

            var idPrimeraLabor = await EscalarAsync(admin,
                "SELECT MIN(Id) FROM dbo.Pulverizaciones WHERE IdLicencia = @L;", ("@L", licencia));
            Assert.Equal(idPrimeraLabor, await EscalarAsync(admin,
                "SELECT IdLaborGenerada FROM dbo.OrdenesTrabajo WHERE IdLicencia = @L;", ("@L", licencia)));
            Assert.Equal(1, await EscalarAsync(admin, """
SELECT COUNT(*) FROM dbo.OrdenesTrabajo
WHERE IdLicencia = @L AND Estado = 3 AND IdLaborGenerada = @Labor;
""", ("@L", licencia), ("@Labor", idPrimeraLabor)));
        }
        finally
        {
            await LimpiarLicenciaAsync(admin, licencia);
        }
    }

    [Fact]
    public async Task ConfirmacionMultiProducto_SiFallaLaSegundaSincronizacion_RollbackTotalYNoConfirma()
    {
        await using var admin = await AbrirAdminSistemaAsync();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var licencia = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", "IT Multi Rollback " + sufijo));

        try
        {
            var esc = await SembrarEscenarioAsync(admin, licencia, sufijo);
            var sincronizaciones = 0;

            var resultado = await ConfirmarDosProductosAsync(esc, realStock =>
            {
                var mock = new Mock<IStockService>();
                mock.Setup(s => s.ValidarConsumoLaborAsync(It.IsAny<ILabor>()))
                    .Returns((ILabor labor) => realStock.ValidarConsumoLaborAsync(labor));
                mock.Setup(s => s.SincronizarConsumoLaborAsync(It.IsAny<ILabor>()))
                    .Returns((ILabor labor) =>
                    {
                        var numero = Interlocked.Increment(ref sincronizaciones);
                        if (numero == 2)
                        {
                            return Task.FromResult(OperationResult.Failure(
                                "Fallo simulado de stock", "DATABASE_ERROR"));
                        }

                        return realStock.SincronizarConsumoLaborAsync(labor);
                    });
                return mock.Object;
            });

            Assert.False(resultado.Success);
            Assert.Contains("Fallo simulado de stock", resultado.ErrorMessage);
            Assert.Equal(2, sincronizaciones);

            Assert.Equal(0, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Pulverizaciones WHERE IdLicencia = @L;", ("@L", licencia)));
            Assert.Equal(0, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L;", ("@L", licencia)));
            Assert.Equal(0, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;", ("@L", licencia)));
            Assert.Equal(1, await EscalarAsync(admin, """
SELECT COUNT(*) FROM dbo.OrdenesTrabajo
WHERE IdLicencia = @L AND Estado = 2 AND IdLaborGenerada IS NULL;
""", ("@L", licencia)));
        }
        finally
        {
            await LimpiarLicenciaAsync(admin, licencia);
        }
    }

    private static async Task LimpiarLicenciaAsync(SqlConnection admin, int idLicencia)
    {
        await using var command = admin.CreateCommand();
        command.CommandTimeout = 120;
        command.CommandText = """
IF OBJECT_ID(N'dbo.MovimientosStock', N'U') IS NOT NULL DELETE FROM dbo.MovimientosStock WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.StockProductoDeposito', N'U') IS NOT NULL DELETE FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.Pulverizaciones', N'U') IS NOT NULL DELETE FROM dbo.Pulverizaciones WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.Fertilizaciones', N'U') IS NOT NULL DELETE FROM dbo.Fertilizaciones WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.Siembras', N'U') IS NOT NULL DELETE FROM dbo.Siembras WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.EnlacesOrdenTrabajo', N'U') IS NOT NULL DELETE FROM dbo.EnlacesOrdenTrabajo WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo', N'U') IS NOT NULL DELETE FROM dbo.AdjuntosOrdenTrabajo WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.OrdenesTrabajoDetalle', N'U') IS NOT NULL DELETE FROM dbo.OrdenesTrabajoDetalle WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL DELETE FROM dbo.OrdenesTrabajo WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.CompraProductoDetalle', N'U') IS NOT NULL DELETE FROM dbo.CompraProductoDetalle WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.ComprasProducto', N'U') IS NOT NULL DELETE FROM dbo.ComprasProducto WHERE IdLicencia = @L;
DELETE FROM dbo.CicloCultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Productos WHERE IdLicencia = @L;
DELETE FROM dbo.Depositos WHERE IdLicencia = @L;
DELETE FROM dbo.Lotes WHERE IdLicencia = @L;
DELETE FROM dbo.Campos WHERE IdLicencia = @L;
DELETE FROM dbo.Cultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Gastos WHERE IdLicencia = @L;
DELETE FROM dbo.Campanias WHERE IdLicencia = @L;
DELETE FROM dbo.Usuarios WHERE IdLicencia = @L;
DELETE FROM dbo.Licencias WHERE Id = @L;
""";
        command.Parameters.AddWithValue("@L", idLicencia);
        await command.ExecuteNonQueryAsync();
    }
}
