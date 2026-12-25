using Microsoft.Data.SqlClient;
using Xunit;

namespace AgroForm.Tests.Integration;

/// <summary>
/// Casos dinámicos de RLS con el login real de aplicación (agroform_app) y el
/// login de sistema del fixture para las tablas de tenancy nuevas/sensibles.
/// Cada test crea sus propias filas/dependencias con un sufijo único y las
/// limpia en finally: no depende de datos preexistentes del fixture.
/// Licencia y EmailEnviado (globales sensibles) están cubiertas por
/// RlsGlobalesSensiblesIntegrationTests.
/// </summary>
[Collection("SqlServer")]
public sealed class RlsTablasSensiblesIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public RlsTablasSensiblesIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private static string NuevoSufijo() => Guid.NewGuid().ToString("N")[..8];

    private async Task<SqlConnection> OpenAsync(string connectionString, int? idLicencia, bool sistema)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, idLicencia, sistema);
        return connection;
    }

    private Task<SqlConnection> OpenAdminAsync() => OpenAsync(_fixture.AdminConnectionString, null, sistema: true);

    private Task<SqlConnection> OpenSystemAsync() => OpenAsync(_fixture.SystemConnectionString, null, sistema: true);

    private Task<SqlConnection> OpenAppAsync(int? idLicencia) => OpenAsync(_fixture.AppConnectionString, idLicencia, sistema: false);

    private static async Task SetContextAsync(SqlConnection connection, int? idLicencia, bool sistema)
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

    private static SqlCommand CrearComando(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        return command;
    }

    private static async Task<long> ScalarLongAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? 0 : Convert.ToInt64(value);
    }

    private static async Task<int> ExecuteAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> InsertScalarAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = CrearComando(connection, sql, parametros);
        var value = await command.ExecuteScalarAsync();
        return Convert.ToInt32(value);
    }

    private sealed record DependenciasLote(int IdCampo, int IdCampania, int IdLote);

    private sealed record DependenciasStock(
        int IdMoneda,
        int IdCampania1,
        int IdDeposito1,
        int IdProducto1,
        int IdCompraProducto1,
        int IdCampania2,
        int IdDeposito2,
        int IdProducto2,
        int IdCompraProducto2);

    private static async Task<DependenciasLote> CrearDependenciasLoteAsync(
        SqlConnection admin, int idLicencia, string sufijo)
    {
        var idCampo = await InsertScalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 0, 0);
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Campo RLS {sufijo}-{idLicencia}"));

        var idCampania = await InsertScalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, 1, @Nombre, GETDATE());
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Campania RLS {sufijo}-{idLicencia}"));

        var idLote = await InsertScalarAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, @IdCampo, @IdCampania);
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Lote RLS {sufijo}-{idLicencia}"),
            ("@IdCampo", idCampo), ("@IdCampania", idCampania));

        return new DependenciasLote(idCampo, idCampania, idLote);
    }

    private static async Task LimpiarDependenciasLoteAsync(
        SqlConnection admin, DependenciasLote d1, DependenciasLote d2)
    {
        await ExecuteAsync(admin,
            "DELETE FROM dbo.IndicesSatelitales WHERE IdLote IN (@L1, @L2);",
            ("@L1", d1.IdLote), ("@L2", d2.IdLote));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.LotesGeometria WHERE IdLote IN (@L1, @L2);",
            ("@L1", d1.IdLote), ("@L2", d2.IdLote));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.Lotes WHERE Id IN (@L1, @L2);",
            ("@L1", d1.IdLote), ("@L2", d2.IdLote));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.Campos WHERE Id IN (@C1, @C2);",
            ("@C1", d1.IdCampo), ("@C2", d2.IdCampo));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.Campanias WHERE Id IN (@K1, @K2);",
            ("@K1", d1.IdCampania), ("@K2", d2.IdCampania));
    }

    private static async Task<DependenciasStock> CrearDependenciasStockAsync(
        SqlConnection admin, string sufijo)
    {
        var idMoneda = await InsertScalarAsync(admin, """
INSERT INTO dbo.Monedas (Codigo, Nombre, Simbolo)
OUTPUT INSERTED.Id
VALUES (@Codigo, @Nombre, N'$');
""", ("@Codigo", $"T{sufijo}"), ("@Nombre", $"Moneda RLS {sufijo}"));

        async Task<(int Campania, int Deposito, int Producto, int Compra)> CrearPorLicencia(int idLicencia)
        {
            var idCampania = await InsertScalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, 1, @Nombre, GETDATE());
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Campania Stock RLS {sufijo}-{idLicencia}"));

            var idDeposito = await InsertScalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre);
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Deposito RLS {sufijo}-{idLicencia}"));

            var idProducto = await InsertScalarAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Nombre, 99);
""", ("@IdLicencia", idLicencia), ("@Nombre", $"Producto RLS {sufijo}-{idLicencia}"));

            var idCompra = await InsertScalarAsync(admin, """
INSERT INTO dbo.ComprasProducto
    (IdLicencia, Fecha, Total, TotalARS, TotalUSD, IdMoneda, IdCampania, IdDeposito)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, CAST(GETDATE() AS DATE), 1, 1, 0, @IdMoneda, @IdCampania, @IdDeposito);
""", ("@IdLicencia", idLicencia), ("@IdMoneda", idMoneda),
                ("@IdCampania", idCampania), ("@IdDeposito", idDeposito));

            return (idCampania, idDeposito, idProducto, idCompra);
        }

        var l1 = await CrearPorLicencia(1);
        var l2 = await CrearPorLicencia(2);

        return new DependenciasStock(
            idMoneda,
            l1.Campania, l1.Deposito, l1.Producto, l1.Compra,
            l2.Campania, l2.Deposito, l2.Producto, l2.Compra);
    }

    private static async Task LimpiarDependenciasStockAsync(SqlConnection admin, DependenciasStock d)
    {
        var campanias = new[] { d.IdCampania1, d.IdCampania2 };
        var depositos = new[] { d.IdDeposito1, d.IdDeposito2 };
        var productos = new[] { d.IdProducto1, d.IdProducto2 };
        var compras = new[] { d.IdCompraProducto1, d.IdCompraProducto2 };

        await ExecuteAsync(admin, """
DELETE FROM dbo.MovimientosStock
WHERE IdCampania IN (@C1, @C2)
   OR IdProducto IN (@P1, @P2)
   OR IdDeposito IN (@D1, @D2)
   OR IdCompraProducto IN (@K1, @K2);
""", ("@C1", campanias[0]), ("@C2", campanias[1]),
            ("@P1", productos[0]), ("@P2", productos[1]),
            ("@D1", depositos[0]), ("@D2", depositos[1]),
            ("@K1", compras[0]), ("@K2", compras[1]));

        await ExecuteAsync(admin, """
DELETE FROM dbo.CompraProductoDetalle
WHERE IdCompraProducto IN (@K1, @K2)
   OR IdProducto IN (@P1, @P2);
""", ("@K1", compras[0]), ("@K2", compras[1]),
            ("@P1", productos[0]), ("@P2", productos[1]));

        await ExecuteAsync(admin,
            "DELETE FROM dbo.ComprasProducto WHERE Id IN (@K1, @K2);",
            ("@K1", compras[0]), ("@K2", compras[1]));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.Productos WHERE Id IN (@P1, @P2);",
            ("@P1", productos[0]), ("@P2", productos[1]));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.Depositos WHERE Id IN (@D1, @D2);",
            ("@D1", depositos[0]), ("@D2", depositos[1]));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.Campanias WHERE Id IN (@C1, @C2);",
            ("@C1", campanias[0]), ("@C2", campanias[1]));
        await ExecuteAsync(admin,
            "DELETE FROM dbo.Monedas WHERE Id = @IdMoneda;",
            ("@IdMoneda", d.IdMoneda));
    }

    /// <summary>
    /// Ciclo completo de aislamiento para una tabla estricta con IdLicencia e Id:
    /// lectura propia/ajena/sin contexto/sistema, alta/update/delete propios y
    /// rechazo de alta/update/delete ajenos. El callback inserta una fila válida
    /// (con sus FKs de licencia) y devuelve el Id generado.
    /// </summary>
    private async Task VerificarCicloTablaEstrictaAsync(
        string tabla,
        string sufijo,
        Func<SqlConnection, int, string, Task<int>> insertarAsync)
    {
        await using var admin = await OpenAdminAsync();
        int? id1 = null;
        int? id2 = null;
        int? id3 = null;

        try
        {
            id1 = await insertarAsync(admin, 1, sufijo + "-1");
            id2 = await insertarAsync(admin, 2, sufijo + "-2");
            Assert.True(id1 > 0 && id2 > 0, $"No se pudieron crear filas de prueba en dbo.{tabla}.");

            await using (var app1 = await OpenAppAsync(1))
            {
                // Lectura: ve la propia y no la ajena.
                Assert.Equal(1, await ScalarLongAsync(app1,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE Id IN (@Id1, @Id2);",
                    ("@Id1", id1), ("@Id2", id2)));
                Assert.Equal(1, await ScalarLongAsync(app1,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE Id = @Id1;", ("@Id1", id1)));
                Assert.Equal(0, await ScalarLongAsync(app1,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE Id = @Id2;", ("@Id2", id2)));

                // Update propio permitido.
                Assert.Equal(1, await ExecuteAsync(app1,
                    $"UPDATE dbo.{tabla} SET IdLicencia = IdLicencia WHERE Id = @Id;", ("@Id", id1)));

                // Alta propia permitida; luego update/delete propios.
                id3 = await insertarAsync(app1, 1, sufijo + "-app");
                Assert.True(id3 > 0);
                Assert.Equal(1, await ScalarLongAsync(app1,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE Id = @Id;", ("@Id", id3)));
                Assert.Equal(1, await ExecuteAsync(app1,
                    $"UPDATE dbo.{tabla} SET IdLicencia = IdLicencia WHERE Id = @Id;", ("@Id", id3)));
                Assert.Equal(1, await ExecuteAsync(app1,
                    $"DELETE FROM dbo.{tabla} WHERE Id = @Id;", ("@Id", id3)));
                id3 = null;

                // Alta ajena rechazada por BLOCK de la política (las FKs son válidas para licencia 2).
                await Assert.ThrowsAsync<SqlException>(() => insertarAsync(app1, 2, sufijo + "-ajeno"));

                // Update/delete ajenos: el FILTER oculta la fila (0 filas) o el BLOCK lanza error.
                try
                {
                    var afectadas = await ExecuteAsync(app1,
                        $"UPDATE dbo.{tabla} SET IdLicencia = IdLicencia WHERE Id = @Id;", ("@Id", id2));
                    Assert.Equal(0, afectadas);
                }
                catch (SqlException)
                {
                    // Bloqueado por la política: resultado seguro.
                }

                try
                {
                    var afectadas = await ExecuteAsync(app1,
                        $"DELETE FROM dbo.{tabla} WHERE Id = @Id;", ("@Id", id2));
                    Assert.Equal(0, afectadas);
                }
                catch (SqlException)
                {
                    // Bloqueado por la política: resultado seguro.
                }
            }

            // Sin contexto: fail-closed (0 filas).
            await using (var appSinContexto = await OpenAppAsync(null))
            {
                Assert.Equal(0, await ScalarLongAsync(appSinContexto,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE Id IN (@Id1, @Id2);",
                    ("@Id1", id1), ("@Id2", id2)));
            }

            // System scope ve ambas y puede escribir.
            await using (var system = await OpenSystemAsync())
            {
                Assert.Equal(2, await ScalarLongAsync(system,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE Id IN (@Id1, @Id2);",
                    ("@Id1", id1), ("@Id2", id2)));
                Assert.Equal(1, await ExecuteAsync(system,
                    $"UPDATE dbo.{tabla} SET IdLicencia = IdLicencia WHERE Id = @Id;", ("@Id", id1)));
            }
        }
        finally
        {
            foreach (var id in new[] { id1, id2, id3 }.Where(i => i.HasValue).Select(i => i!.Value).Distinct())
            {
                await ExecuteAsync(admin, $"DELETE FROM dbo.{tabla} WHERE Id = @Id;", ("@Id", id));
            }
        }
    }

    // ============================================================
    // Tablas estrictas nuevas/sensibles (sin FKs de negocio)
    // ============================================================

    [Fact]
    public async Task AdjuntoOperacion_RlsAislaPorLicencia()
    {
        await VerificarCicloTablaEstrictaAsync("AdjuntoOperacion", NuevoSufijo(), async (conn, lic, s) =>
        {
            var idEntidad = (int)((uint)(s + lic).GetHashCode() & 0x7FFFFFFF);
            return await InsertScalarAsync(conn, """
INSERT INTO dbo.AdjuntoOperacion
    (IdLicencia, TipoEntidad, IdEntidad, NombreArchivo, ContentType, TamanoBytes, Contenido, RegistrationUser)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, N'gasto', @IdEntidad, @Nombre, N'image/jpeg', 1, 0x00, N'rls-test');
""", ("@IdLicencia", lic), ("@IdEntidad", idEntidad), ("@Nombre", $"adjunto-{s}.jpg"));
        });
    }

    [Fact]
    public async Task OperacionIdempotente_RlsAislaPorLicencia()
    {
        await VerificarCicloTablaEstrictaAsync("OperacionesIdempotentes", NuevoSufijo(), async (conn, lic, s) =>
        {
            return await InsertScalarAsync(conn, """
INSERT INTO dbo.OperacionesIdempotentes (IdLicencia, ClaveIdempotencia, Tipo, Fecha)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Clave, N'Gasto', GETDATE());
""", ("@IdLicencia", lic), ("@Clave", $"clave-{s}"));
        });
    }

    [Fact]
    public async Task SuscripcionMercadoPago_RlsAislaPorLicencia()
    {
        await VerificarCicloTablaEstrictaAsync("SuscripcionesMercadoPago", NuevoSufijo(), async (conn, lic, s) =>
        {
            return await InsertScalarAsync(conn, """
INSERT INTO dbo.SuscripcionesMercadoPago
    (IdLicencia, PreapprovalId, ExternalReference, Estado, Monto, Moneda, FrecuenciaMeses)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @Preapproval, @ExternalRef, N'pending', 1, N'ARS', 1);
""", ("@IdLicencia", lic), ("@Preapproval", $"pre-{s}"), ("@ExternalRef", $"ref-{s}"));
        });
    }

    [Fact]
    public async Task PagoSuscripcion_RlsAislaPorLicencia()
    {
        await VerificarCicloTablaEstrictaAsync("PagosSuscripcion", NuevoSufijo(), async (conn, lic, s) =>
        {
            return await InsertScalarAsync(conn, """
INSERT INTO dbo.PagosSuscripcion (IdLicencia, MpPaymentId, Estado, Importe, Moneda)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @MpPaymentId, N'approved', 1, N'ARS');
""", ("@IdLicencia", lic), ("@MpPaymentId", $"pago-{s}"));
        });
    }

    [Fact]
    public async Task LogConsultaSatelital_RlsAislaPorLicencia()
    {
        await VerificarCicloTablaEstrictaAsync("LogsConsultasSatelitales", NuevoSufijo(), async (conn, lic, s) =>
        {
            return await InsertScalarAsync(conn, """
INSERT INTO dbo.LogsConsultasSatelitales
    (IdLicencia, IdLote, FechaConsulta, TipoConsulta, IndiceSolicitado, Exitoso)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, NULL, GETDATE(), N'CURRENT_INDEX', N'NDVI', 1);
""", ("@IdLicencia", lic));
        });
    }

    // ============================================================
    // Tablas satelitales con FK compuesta al Lote
    // ============================================================

    [Fact]
    public async Task IndiceSatelital_RlsAislaPorLicencia()
    {
        var sufijo = NuevoSufijo();
        await using var admin = await OpenAdminAsync();
        var d1 = await CrearDependenciasLoteAsync(admin, 1, sufijo);
        var d2 = await CrearDependenciasLoteAsync(admin, 2, sufijo);

        try
        {
            await VerificarCicloTablaEstrictaAsync("IndicesSatelitales", sufijo, async (conn, lic, s) =>
            {
                var idLote = lic == 1 ? d1.IdLote : d2.IdLote;
                return await InsertScalarAsync(conn, """
INSERT INTO dbo.IndicesSatelitales
    (IdLote, IdLicencia, FechaCaptura, FechaConsulta, Fuente, ResolucionMts, EsValido)
OUTPUT INSERTED.Id
VALUES (@IdLote, @IdLicencia, CAST(GETDATE() AS DATE), GETDATE(), N'Sentinel-2', 10, 1);
""", ("@IdLote", idLote), ("@IdLicencia", lic));
            });
        }
        finally
        {
            await LimpiarDependenciasLoteAsync(admin, d1, d2);
        }
    }

    [Fact]
    public async Task LotesGeometria_RlsAislaPorLicencia()
    {
        var sufijo = NuevoSufijo();
        await using var admin = await OpenAdminAsync();
        var d1 = await CrearDependenciasLoteAsync(admin, 1, sufijo);
        var d2 = await CrearDependenciasLoteAsync(admin, 2, sufijo);

        try
        {
            await VerificarCicloTablaEstrictaAsync("LotesGeometria", sufijo, async (conn, lic, s) =>
            {
                var idLote = lic == 1 ? d1.IdLote : d2.IdLote;
                return await InsertScalarAsync(conn, """
INSERT INTO dbo.LotesGeometria
    (IdLote, IdLicencia, GeometriaOriginal, GeometriaSimplificada, FechaCalculo)
OUTPUT INSERTED.Id
VALUES (@IdLote, @IdLicencia, N'{"type":"Polygon"}', N'{"type":"Polygon"}', GETDATE());
""", ("@IdLote", idLote), ("@IdLicencia", lic));
            });
        }
        finally
        {
            await LimpiarDependenciasLoteAsync(admin, d1, d2);
        }
    }

    // ============================================================
    // Stock: dependencias propias por licencia (Producto/Deposito/
    // Campania/CompraProducto/Moneda y FKs compuestas)
    // ============================================================

    [Fact]
    public async Task MovimientoStock_RlsAislaPorLicencia()
    {
        var sufijo = NuevoSufijo();
        await using var admin = await OpenAdminAsync();
        var deps = await CrearDependenciasStockAsync(admin, sufijo);

        try
        {
            await VerificarCicloTablaEstrictaAsync("MovimientosStock", sufijo, async (conn, lic, s) =>
            {
                var (idCampania, idDeposito, idProducto) = lic == 1
                    ? (deps.IdCampania1, deps.IdDeposito1, deps.IdProducto1)
                    : (deps.IdCampania2, deps.IdDeposito2, deps.IdProducto2);

                return await InsertScalarAsync(conn, """
INSERT INTO dbo.MovimientosStock
    (IdLicencia, IdProducto, IdDeposito, Tipo, Cantidad, IdMoneda, IdCampania, Fecha)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @IdProducto, @IdDeposito, 1, 1, @IdMoneda, @IdCampania, CAST(GETDATE() AS DATE));
""", ("@IdLicencia", lic), ("@IdProducto", idProducto), ("@IdDeposito", idDeposito),
                    ("@IdMoneda", deps.IdMoneda), ("@IdCampania", idCampania));
            });
        }
        finally
        {
            await LimpiarDependenciasStockAsync(admin, deps);
        }
    }

    [Fact]
    public async Task CompraProductoDetalle_RlsAislaPorLicencia()
    {
        var sufijo = NuevoSufijo();
        await using var admin = await OpenAdminAsync();
        var deps = await CrearDependenciasStockAsync(admin, sufijo);

        try
        {
            await VerificarCicloTablaEstrictaAsync("CompraProductoDetalle", sufijo, async (conn, lic, s) =>
            {
                var (idCompra, idProducto) = lic == 1
                    ? (deps.IdCompraProducto1, deps.IdProducto1)
                    : (deps.IdCompraProducto2, deps.IdProducto2);

                return await InsertScalarAsync(conn, """
INSERT INTO dbo.CompraProductoDetalle
    (IdLicencia, IdCompraProducto, IdProducto, Cantidad, PrecioUnitario, Subtotal)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, @IdCompraProducto, @IdProducto, 1, 1, 1);
""", ("@IdLicencia", lic), ("@IdCompraProducto", idCompra), ("@IdProducto", idProducto));
            });
        }
        finally
        {
            await LimpiarDependenciasStockAsync(admin, deps);
        }
    }
}
