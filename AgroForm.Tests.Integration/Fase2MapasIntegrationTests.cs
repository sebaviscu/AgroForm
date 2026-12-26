using System.Text;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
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
public sealed class Fase2MapasIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2MapasIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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
        await using var command = CrearComando(connection, sql, parametros);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> EscalarAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        var valor = await command.ExecuteScalarAsync();
        return valor is null or DBNull ? 0 : Convert.ToInt64(valor);
    }

    private static async Task<int> InsertarAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static SqlCommand CrearComando(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return command;
    }

    private AppDbContext CrearContexto(TenantScopeAccessor accessor)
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
        mock.SetupGet(u => u.UserName).Returns("it-mapas");
        mock.SetupGet(u => u.IsAuthenticated).Returns(true);
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.User).Returns(new UserAuth
        {
            UserName = "it-mapas",
            IdLicencia = licencia,
            IdCampaña = campania,
            IdUsuario = 1,
            IdRol = Roles.Administrador,
            Moneda = Monedas.Peso
        });
        return mock.Object;
    }

    private async Task AsegurarCatalogosAsync(SqlConnection admin)
    {
        await EjecutarAsync(admin, """
IF NOT EXISTS (SELECT 1 FROM dbo.Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.Monedas ON;
    INSERT INTO dbo.Monedas (Id, Codigo, Nombre, Simbolo, TipoCambioReferencia)
    VALUES (1, 'ARS', 'Peso', '$', 1000);
    SET IDENTITY_INSERT dbo.Monedas OFF;
END
""");
    }

    [Fact]
    public async Task ImportacionMapa_CsvReal_PersisteAisladaPorLicenciaYRespetaRls()
    {
        var marca = "itmap-" + Guid.NewGuid().ToString("N")[..12];
        await using var admin = await AbrirAdminSistemaAsync();
        await AsegurarCatalogosAsync(admin);

        var idLote = await InsertarAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (1, @Nombre, 1, 1);
""", ("@Nombre", marca + "-Lote"));

        try
        {
            var csv = $"lote;rendimiento;superficie;cultivo;fecha;observacion\r\n" +
                      $"{marca}-Lote;8,75;12,5;Soja;20/12/2026;mapa real\r\n" +
                      $"Lote ajeno;6,0;8;Maíz;2026-12-21;ajeno\r\n";

            var accessor = new TenantScopeAccessor();
            int idImportacion;
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "it-mapas", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var service = new ImportacionMapaService(
                    new UnitOfWork(context),
                    CrearUserContext(1, 1),
                    new ConfigurationBuilder().Build(),
                    NullLogger<ImportacionMapaService>.Instance);

                var result = await service.ProcesarCsvAsync(marca + "-mapa.csv", Encoding.UTF8.GetBytes(csv));

                Assert.True(result.Success, result.ErrorMessage);
                Assert.Equal("Listo", result.Data!.Estado);
                Assert.Equal(1, result.Data.Importadas);
                Assert.Equal(1, result.Data.Omitidas);
                idImportacion = result.Data.IdImportacionMapa;
            }

            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(1, 1, 1, "it-mapas", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);
                var importacion = await context.ImportacionesMapa
                    .Include(i => i.Resumenes)
                    .SingleAsync(i => i.Id == idImportacion);
                Assert.Equal(1, importacion.IdLicencia);
                Assert.Equal(1, importacion.IdCampania);
                Assert.Equal("CSV", importacion.Formato);
                Assert.Equal("Listo", importacion.Estado);
                Assert.Equal(2, importacion.FilasProcesadas);
                var resumen = Assert.Single(importacion.Resumenes);
                Assert.Equal(1, resumen.IdLicencia);
                Assert.Equal(idLote, resumen.IdLote);
                Assert.Equal(8.75m, resumen.RendimientoPorHa);
                Assert.Equal(12.5m, resumen.Superficie);
                Assert.Equal("Soja", resumen.Cultivo);
                Assert.Equal(new DateOnly(2026, 12, 20), resumen.Fecha);
            }

            // RLS directo: la licencia 2 no ve las filas de la licencia 1.
            await using (var app1 = await AbrirAppAsync(1))
            {
                Assert.Equal(1, await EscalarAsync(app1,
                    "SELECT COUNT(*) FROM dbo.ImportacionesMapa WHERE Id = @Id", ("@Id", idImportacion)));
                Assert.Equal(1, await EscalarAsync(app1,
                    "SELECT COUNT(*) FROM dbo.MapasLoteResumen WHERE IdImportacionMapa = @Id", ("@Id", idImportacion)));
            }

            await using (var app2 = await AbrirAppAsync(2))
            {
                Assert.Equal(0, await EscalarAsync(app2,
                    "SELECT COUNT(*) FROM dbo.ImportacionesMapa WHERE Id = @Id", ("@Id", idImportacion)));
                Assert.Equal(0, await EscalarAsync(app2,
                    "SELECT COUNT(*) FROM dbo.MapasLoteResumen WHERE IdImportacionMapa = @Id", ("@Id", idImportacion)));
                await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(app2, """
INSERT INTO dbo.ImportacionesMapa (IdLicencia, IdCampania, NombreArchivo, Formato, Estado, IdUsuario, FilasProcesadas)
VALUES (1, 1, N'cruzado.csv', N'CSV', N'Listo', 1, 0);
"""));
            }

            await using (var appSinScope = await AbrirAppAsync(null))
            {
                Assert.Equal(0, await EscalarAsync(appSinScope,
                    "SELECT COUNT(*) FROM dbo.ImportacionesMapa WHERE Id = @Id", ("@Id", idImportacion)));
            }

            // Licencia 2 con EF: no ve la importación.
            var accessorAjeno = new TenantScopeAccessor();
            using (accessorAjeno.BeginScope(new TenantScope(2, 2, 2, "it-mapas", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorAjeno);
                var serviceAjeno = new ImportacionMapaService(
                    new UnitOfWork(context),
                    CrearUserContext(2, 2),
                    new ConfigurationBuilder().Build(),
                    NullLogger<ImportacionMapaService>.Instance);
                var listado = await serviceAjeno.ListarAsync();
                Assert.True(listado.Success);
                Assert.DoesNotContain(listado.Data!, i => i.Id == idImportacion);
                var obtenido = await serviceAjeno.ObtenerAsync(idImportacion);
                Assert.False(obtenido.Success);
                Assert.Equal("NOT_FOUND", obtenido.ErrorCode);
            }
        }
        finally
        {
            await using var limpieza = await AbrirAdminSistemaAsync();
            await EjecutarAsync(limpieza, """
DELETE FROM dbo.MapasLoteResumen WHERE IdLote = @Lote;
DELETE FROM dbo.ImportacionesMapa WHERE NombreArchivo LIKE @Patron;
DELETE FROM dbo.Lotes WHERE Nombre LIKE @Patron;
""", ("@Lote", idLote), ("@Patron", marca + "%"));
        }
    }

    [Fact]
    public async Task ExportContable_ConDatosReales_IncluyeSenasaRemitoYVentasSinFugaEntreLicencias()
    {
        var marca = "itexp-" + Guid.NewGuid().ToString("N")[..12];
        await using var admin = await AbrirAdminSistemaAsync();
        await AsegurarCatalogosAsync(admin);

        var idCultivo = (int)await EscalarAsync(admin,
            "SELECT TOP 1 Id FROM dbo.Cultivos ORDER BY Id;");
        if (idCultivo == 0)
        {
            idCultivo = await InsertarAsync(admin, """
INSERT INTO dbo.Cultivos (Nombre, Activo)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1);
""", ("@Nombre", marca + "-Cultivo"));
        }

        var idDeposito = await InsertarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (1, @Nombre, 1, 0);
""", ("@Nombre", marca + "-Deposito"));

        var idProducto = await InsertarAsync(admin, """
INSERT INTO dbo.Productos
    (IdLicencia, Nombre, Tipo, RegistroSENASA, PrincipioActivo, CarenciaDias, PeriodoReingresoHoras, Activo)
OUTPUT INSERTED.Id
VALUES (1, @Nombre, 1, N'SENASA-IT-1', N'Glifosato', 7, 24, 1);
""", ("@Nombre", marca + "-Producto"));

        var idGasto = await InsertarAsync(admin, """
INSERT INTO dbo.Gastos
    (TipoGasto, Observacion, Fecha, Costo, CostoARS, CostoUSD, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (5, @Obs, '2026-12-10', 100, 100, 0.1, 1, 1, 1);
""", ("@Obs", marca + "-Gasto"));

        var idCompra = await InsertarAsync(admin, """
INSERT INTO dbo.ComprasProducto
    (IdLicencia, Fecha, Proveedor, NumeroComprobante, NumeroRemito, FechaRemito,
     Total, TotalARS, TotalUSD, IdMoneda, IdCampania, IdDeposito, IdGasto)
OUTPUT INSERTED.Id
VALUES (1, '2026-12-11', @Proveedor, N'A-IT', N'REM-IT-1', '2026-12-12',
        100, 100, 0.1, 1, 1, @Deposito, @Gasto);
""", ("@Proveedor", marca + "-Proveedor"), ("@Deposito", idDeposito), ("@Gasto", idGasto));

        await EjecutarAsync(admin, """
INSERT INTO dbo.CompraProductoDetalle
    (IdLicencia, IdCompraProducto, IdProducto, Cantidad, PrecioUnitario, Subtotal)
VALUES (1, @Compra, @Producto, 2, 50, 100);
""", ("@Compra", idCompra), ("@Producto", idProducto));

        var idVenta = await InsertarAsync(admin, """
INSERT INTO dbo.VentasGrano
    (IdLicencia, Fecha, IdCampania, IdCultivo, IdLote, Cantidad, Unidad, CantidadToneladas,
     PrecioTonelada, TipoCambio, PrecioToneladaARS, PrecioToneladaUSD, TotalARS, TotalUSD,
     IdMoneda, Comprador, Anulada)
OUTPUT INSERTED.Id
VALUES (1, '2026-12-13', 1, @Cultivo, 1, 10, 1, 10,
        100, 1000, 100000, 100, 1000, 100, 1, @Comprador, 0);
""", ("@Cultivo", idCultivo), ("@Comprador", marca + "-Comprador"));

        var idGastoAjeno = await InsertarAsync(admin, """
INSERT INTO dbo.Gastos
    (TipoGasto, Observacion, Fecha, Costo, CostoARS, CostoUSD, IdMoneda, IdCampania, IdLicencia)
OUTPUT INSERTED.Id
VALUES (5, @Obs, '2026-12-10', 999, 999, 0.999, 1, 2, 2);
""", ("@Obs", marca + "-GastoAjeno"));

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "it-mapas", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var service = new ExportContableService(
                    new UnitOfWork(context),
                    NullLogger<ExportContableService>.Instance,
                    CrearUserContext(1, 1));

                var result = await service.GenerarCsvAsync(1);

                Assert.True(result.Success, result.ErrorMessage);
                var csv = Encoding.UTF8.GetString(
                    result.Data!.Contenido, 3, result.Data.Contenido.Length - 3);
                Assert.Contains(marca + "-Gasto", csv);
                Assert.Contains(marca + "-Proveedor", csv);
                Assert.Contains("REM-IT-1", csv);
                Assert.Contains("SENASA-IT-1", csv);
                Assert.Contains("Glifosato", csv);
                Assert.Contains(marca + "-Comprador", csv);
                Assert.DoesNotContain(marca + "-GastoAjeno", csv);
            }
        }
        finally
        {
            await using var limpieza = await AbrirAdminSistemaAsync();
            await EjecutarAsync(limpieza, """
DELETE FROM dbo.CompraProductoDetalle WHERE IdCompraProducto = @Compra;
DELETE FROM dbo.ComprasProducto WHERE Id = @Compra;
DELETE FROM dbo.VentasGrano WHERE Id = @Venta;
DELETE FROM dbo.Gastos WHERE Id = @Gasto OR Id = @GastoAjeno;
DELETE FROM dbo.Productos WHERE Id = @Producto;
DELETE FROM dbo.Depositos WHERE Id = @Deposito;
""", ("@Compra", idCompra), ("@Venta", idVenta), ("@Gasto", idGasto),
            ("@GastoAjeno", idGastoAjeno), ("@Producto", idProducto), ("@Deposito", idDeposito));
        }
    }
}
