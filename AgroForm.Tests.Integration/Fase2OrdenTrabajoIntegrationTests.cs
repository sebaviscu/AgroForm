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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServerFase2")]
public sealed class Fase2OrdenTrabajoIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2OrdenTrabajoIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> AbrirAdminSistemaAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await EjecutarAsync(connection,
            "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;");
        return connection;
    }

    private async Task<SqlConnection> AbrirAppAsync(int? idLicencia)
    {
        var connection = new SqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await EjecutarAsync(connection, """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 0, @read_only = 0;
""", ("@IdLicencia", idLicencia));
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

    private static async Task<bool> TablaExisteAsync(SqlConnection connection, string tabla)
        => await EscalarAsync(connection,
            "SELECT CASE WHEN OBJECT_ID(@Tabla, N'U') IS NULL THEN 0 ELSE 1 END;",
            ("@Tabla", "dbo." + tabla)) == 1;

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

    [Fact]
    public async Task ColumnasSENASAYRemito_PersistenEnProductoYCompra()
    {
        await using var admin = await AbrirAdminSistemaAsync();
        await AsegurarCatalogosLaborAsync(admin);
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var licencia = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", "IT SENASA " + sufijo));

        try
        {
            var campania = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", licencia), ("@Nombre", "Camp IT " + sufijo));
            var deposito = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 1);
""", ("@L", licencia), ("@Nombre", "Dep IT " + sufijo));
            var producto = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Productos
    (IdLicencia, Nombre, Tipo, RegistroSENASA, PrincipioActivo, CarenciaDias, PeriodoReingresoHoras, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, N'SENASA-IT-1', N'Glifosato sal potásica', 14, 24, 1);
""", ("@L", licencia), ("@Nombre", "Prod IT " + sufijo));
            var compra = (int)await EscalarAsync(admin, """
INSERT INTO dbo.ComprasProducto
    (IdLicencia, Fecha, Proveedor, NumeroComprobante, NumeroRemito, FechaRemito, Total, TotalARS, TotalUSD,
     IdMoneda, IdCampania, IdDeposito)
OUTPUT INSERTED.Id
VALUES (@L, '2026-12-22', N'Agro', N'A-1', N'R-IT-1', '2026-12-21', 100, 100, 0.1, 1, @C, @D);
""", ("@L", licencia), ("@C", campania), ("@D", deposito));

            var registro = (string?)null;
            var principio = (string?)null;
            var carencia = 0L;
            var reingreso = 0L;
            await using (var cmd = admin.CreateCommand())
            {
                cmd.CommandText = """
SELECT RegistroSENASA, PrincipioActivo, CarenciaDias, PeriodoReingresoHoras
FROM dbo.Productos WHERE Id = @P;
""";
                cmd.Parameters.AddWithValue("@P", producto);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                registro = reader.GetString(0);
                principio = reader.GetString(1);
                carencia = reader.GetInt32(2);
                reingreso = reader.GetInt32(3);
            }
            Assert.Equal("SENASA-IT-1", registro);
            Assert.Equal("Glifosato sal potásica", principio);
            Assert.Equal(14, carencia);
            Assert.Equal(24, reingreso);

            var remito = (string?)null;
            await using (var cmd = admin.CreateCommand())
            {
                cmd.CommandText = "SELECT NumeroRemito FROM dbo.ComprasProducto WHERE Id = @Id;";
                cmd.Parameters.AddWithValue("@Id", compra);
                remito = (string?)await cmd.ExecuteScalarAsync();
            }
            Assert.Equal("R-IT-1", remito);
        }
        finally
        {
            await LimpiarLicenciaAsync(admin, licencia);
        }
    }

    [Fact]
    public async Task OrdenesTrabajo_AislamientoIndiceUnicoYFlujoTokenConfirmarLabor()
    {
        await using var admin = await AbrirAdminSistemaAsync();
        Assert.True(await TablaExisteAsync(admin, "OrdenesTrabajo"), "Falta la tabla dbo.OrdenesTrabajo en los scripts SQL.");
        Assert.True(await TablaExisteAsync(admin, "OrdenesTrabajoDetalle"), "Falta la tabla dbo.OrdenesTrabajoDetalle en los scripts SQL.");
        Assert.True(await TablaExisteAsync(admin, "EnlacesOrdenTrabajo"), "Falta la tabla dbo.EnlacesOrdenTrabajo en los scripts SQL.");

        await AsegurarCatalogosLaborAsync(admin);
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var licenciaA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", "IT OT A " + sufijo));
        var licenciaB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", "IT OT B " + sufijo));

        try
        {
            var campaniaA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", licenciaA), ("@Nombre", "Camp A " + sufijo));
            var campoA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", licenciaA), ("@Nombre", "Campo A " + sufijo));
            var loteA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, @Campo, @Campania);
""", ("@L", licenciaA), ("@Nombre", "Lote A " + sufijo), ("@Campo", campoA), ("@Campania", campaniaA));
            var cultivoA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Cultivos (IdLicencia, Nombre, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1);
""", ("@L", licenciaA), ("@Nombre", "Cultivo A " + sufijo));
            var cicloA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, @Lote, @Cultivo, @Campania, GETDATE());
""", ("@L", licenciaA), ("@Lote", loteA), ("@Cultivo", cultivoA), ("@Campania", campaniaA));
            var depositoA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 1);
""", ("@L", licenciaA), ("@Nombre", "Dep A " + sufijo));
            var productoA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, CostoReferencia, RegistroSENASA, PrincipioActivo, CarenciaDias, PeriodoReingresoHoras, Activo)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 1, 100, N'SENASA-IT', N'Glifosato', 14, 24, 1);
""", ("@L", licenciaA), ("@Nombre", "Prod A " + sufijo));
            var usuarioA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
OUTPUT INSERTED.Id
VALUES (@L, N'Usuario IT', @Email, 2, 1, 'hash', 0x00, 0);
""", ("@L", licenciaA), ("@Email", $"it-{sufijo}@test.local"));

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
            userContextMock.SetupGet(u => u.IdLicencia).Returns(licenciaA);
            userContextMock.SetupGet(u => u.IdCampaña).Returns(campaniaA);
            userContextMock.SetupGet(u => u.IdUsuario).Returns(usuarioA);
            userContextMock.SetupGet(u => u.UserName).Returns("it-orden");
            userContextMock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContextMock.SetupGet(u => u.IsAuthenticated).Returns(true);
            userContextMock.SetupGet(u => u.User).Returns(new UserAuth
            {
                UserName = "it-orden",
                IdLicencia = licenciaA,
                IdCampaña = campaniaA,
                IdUsuario = usuarioA,
                IdRol = Roles.Administrador,
                Moneda = Monedas.Peso
            });
            var userContext = userContextMock.Object;

            string token;
            int idOrden;
            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var uow = new UnitOfWork(context);
                var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, userContext);
                var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, userContext, depositoService);
                var actividadService = new ActividadService(NullLogger<ActividadService>.Instance, userContext, uow, context, stockService);
                var service = new OrdenTrabajoService(
                    uow,
                    NullLogger<ServiceBase<OrdenTrabajo>>.Instance,
                    userContext,
                    accessor,
                    config,
                    actividadService);

                using (accessor.BeginScope(new TenantScope(licenciaA, campaniaA, usuarioA, "it-orden", false)))
                {
                    var creada = await service.CrearAsync(new OrdenTrabajoInputDto
                    {
                        IdCampo = campoA,
                        IdLote = loteA,
                        TipoLabor = TipoActividadEnum.Pulverizacion,
                        FechaPlanificada = new DateOnly(2026, 12, 26),
                        Observaciones = "Aplicación integración",
                        CondicionesTecnicas = "Viento 5 km/h",
                        Detalles = new List<OrdenTrabajoDetalleDto>
                        {
                            new()
                            {
                                IdProducto = productoA,
                                Dosis = 2.5m,
                                Unidad = "L",
                                IdDeposito = depositoA
                            }
                        }
                    });
                    Assert.True(creada.Success, creada.ErrorMessage);
                    idOrden = creada.Data!.Id;

                    var enlace = await service.CrearEnlaceAsync(idOrden, true, 15);
                    Assert.True(enlace.Success, enlace.ErrorMessage);
                    token = enlace.Data!.Token;
                }

                var confirmada = await service.ConfirmarAsync(token, new ConfirmarOrdenTrabajoRequest
                {
                    FechaReal = new DateOnly(2026, 12, 27),
                    Observaciones = "Confirmada por contratista"
                });
                Assert.True(confirmada.Success, confirmada.ErrorMessage);
                Assert.True(confirmada.Data!.IdLaborGenerada > 0);
                Assert.False(confirmada.Data.YaConfirmada);

                var reintento = await service.ConfirmarAsync(token, null);
                Assert.True(reintento.Success);
                Assert.True(reintento.Data!.YaConfirmada);

                using (accessor.BeginScope(new TenantScope(licenciaA, campaniaA, usuarioA, "it-orden", false)))
                {
                    var ordenDb = await context.OrdenesTrabajo.AsNoTracking().FirstAsync(o => o.Id == idOrden);
                    Assert.Equal(EstadoOrdenTrabajo.Confirmada, ordenDb.Estado);
                    Assert.Equal(confirmada.Data.IdLaborGenerada, ordenDb.IdLaborGenerada);
                    Assert.Equal(1, await context.EnlacesOrdenTrabajo.CountAsync());
                }
            }

            // Aislamiento RLS y flujo persistido verificados con SQL directo (sistema).
            Assert.Equal(1, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.OrdenesTrabajo WHERE IdLicencia = @L;", ("@L", licenciaA)));
            Assert.Equal(0, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.OrdenesTrabajo WHERE IdLicencia = @L;", ("@L", licenciaB)));
            Assert.Equal(1, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.Pulverizaciones WHERE IdLicencia = @L;", ("@L", licenciaA)));
            Assert.Equal(1, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.MovimientosStock WHERE IdLicencia = @L AND Cantidad < 0;", ("@L", licenciaA)));
            Assert.Equal(1, await EscalarAsync(admin, """
SELECT COUNT(*) FROM dbo.EnlacesOrdenTrabajo WHERE IdLicencia = @L AND Revocado = 0;
""", ("@L", licenciaA)));

            // Índice único de TokenHash.
            Assert.Equal(1, await EscalarAsync(admin, """
SELECT is_unique FROM sys.indexes
WHERE object_id = OBJECT_ID(N'dbo.EnlacesOrdenTrabajo')
  AND name = N'UX_EnlacesOrdenTrabajo_TokenHash';
"""));

            // RLS: una licencia no ve filas de otra por conexión de aplicación.
            var campaniaB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", licenciaB), ("@Nombre", "Camp B " + sufijo));
            var campoB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", licenciaB), ("@Nombre", "Campo B " + sufijo));
            await EjecutarAsync(admin, """
INSERT INTO dbo.OrdenesTrabajo
    (IdLicencia, IdCampania, IdCampo, IdLote, TipoLabor, FechaPlanificada, Estado, IdUsuarioResponsable)
VALUES (@L, @C, @Campo, NULL, 3, '2026-12-26', 1, 1);
""", ("@L", licenciaB), ("@C", campaniaB), ("@Campo", campoB));

            await using (var app = await AbrirAppAsync(licenciaA))
            {
                Assert.Equal(1, await EscalarAsync(app, "SELECT COUNT(*) FROM dbo.OrdenesTrabajo;"));
                Assert.Equal(1, await EscalarAsync(app,
                    "SELECT COUNT(*) FROM dbo.OrdenesTrabajo WHERE IdLicencia = @L;", ("@L", licenciaA)));
                Assert.Equal(0, await EscalarAsync(app,
                    "SELECT COUNT(*) FROM dbo.OrdenesTrabajo WHERE IdLicencia = @L;", ("@L", licenciaB)));
                await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(app, """
INSERT INTO dbo.OrdenesTrabajo
    (IdLicencia, IdCampania, IdCampo, IdLote, TipoLabor, FechaPlanificada, Estado, IdUsuarioResponsable)
VALUES (@L, @C, @Campo, NULL, 3, '2026-12-26', 1, 1);
""", ("@L", licenciaB), ("@C", campaniaB), ("@Campo", campoB)));
            }
        }
        finally
        {
            await LimpiarLicenciaAsync(admin, licenciaA);
            await LimpiarLicenciaAsync(admin, licenciaB);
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
