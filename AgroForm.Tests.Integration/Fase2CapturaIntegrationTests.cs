using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Externos.WhatsApp;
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
public sealed class Fase2CapturaIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2CapturaIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private static string NuevoSufijo() => Guid.NewGuid().ToString("N")[..8];

    private async Task<SqlConnection> OpenAdminAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection,
            "EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;");
        return connection;
    }

    private async Task<SqlConnection> OpenAppAsync(int? idLicencia)
    {
        var connection = new SqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await ExecuteAsync(connection, """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = @IdLicencia, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 0, @read_only = 0;
""", ("@IdLicencia", idLicencia));
        return connection;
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

    private static async Task<int> InsertScalarAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
        => Convert.ToInt32(await ScalarLongAsync(connection, sql, parametros));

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

    private static async Task AsegurarDatosGlobalesAsync(SqlConnection admin)
    {
        await ExecuteAsync(admin, """
IF NOT EXISTS (SELECT 1 FROM dbo.Monedas WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT dbo.Monedas ON;
    INSERT INTO dbo.Monedas (Id, Codigo, Nombre, Simbolo, TipoCambioReferencia)
    VALUES (1, N'ARS', N'Peso Argentino', N'$', 1000);
    SET IDENTITY_INSERT dbo.Monedas OFF;
END
IF NOT EXISTS (SELECT 1 FROM dbo.TiposActividad WHERE Id = 3)
BEGIN
    SET IDENTITY_INSERT dbo.TiposActividad ON;
    INSERT INTO dbo.TiposActividad (Id, Nombre, Icono, ColorIcono)
    VALUES (3, N'Pulverizacion', N'pulverizacion', N'#4CAF50');
    SET IDENTITY_INSERT dbo.TiposActividad OFF;
END
IF NOT EXISTS (SELECT 1 FROM dbo.UnidadesMedida WHERE Categoria = 5)
    INSERT INTO dbo.UnidadesMedida (Nombre, Sigla, Categoria, DimensionBase, FactorConversion, Activo)
    VALUES (N'Litro por Hecta', N'Lt/Ha', 5, 5, 1, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.UnidadesMedida WHERE Categoria = 4)
    INSERT INTO dbo.UnidadesMedida (Nombre, Sigla, Categoria, DimensionBase, FactorConversion, Activo)
    VALUES (N'Kilogramo por Hecta', N'Kg/Ha', 4, 4, 1, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.UnidadesMedida WHERE Categoria = 3)
    INSERT INTO dbo.UnidadesMedida (Nombre, Sigla, Categoria, DimensionBase, FactorConversion, Activo)
    VALUES (N'Litro', N'Lt', 3, 3, 1, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.UnidadesMedida WHERE Categoria = 2)
    INSERT INTO dbo.UnidadesMedida (Nombre, Sigla, Categoria, DimensionBase, FactorConversion, Activo)
    VALUES (N'Kilogramo', N'Kg', 2, 1, 1, 1);
IF NOT EXISTS (SELECT 1 FROM dbo.UnidadesMedida WHERE Categoria = 1)
    INSERT INTO dbo.UnidadesMedida (Nombre, Sigla, Categoria, DimensionBase, FactorConversion, Activo)
    VALUES (N'Hectarea', N'Ha', 1, 2, 1, 1);
""");
    }

    private sealed record SeedFase2(
        int IdLicencia,
        int IdCampania,
        int IdCampo,
        int IdLote,
        int IdCultivo,
        int IdCiclo,
        int IdUsuario,
        int IdCatalogo,
        int IdDeposito,
        int IdProducto,
        string Sufijo);

    private async Task<SeedFase2> SembrarAsync(SqlConnection admin, string sufijo, bool crearCiclo = true)
    {
        await AsegurarDatosGlobalesAsync(admin);
        var idLicencia = await InsertScalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", $"Fase2 captura {sufijo}"));
        var idUsuario = await InsertScalarAsync(admin, """
INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
OUTPUT INSERTED.Id
VALUES (@L, N'Usuario Fase2', @Email, 0, 1, N'hash', 0x00, 0);
""", ("@L", idLicencia), ("@Email", $"fase2-{sufijo}@test.local"));
        var idCampania = await InsertScalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", idLicencia), ("@Nombre", $"Campaña {sufijo}"));
        var idCampo = await InsertScalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", idLicencia), ("@Nombre", $"Campo {sufijo}"));
        var idLote = await InsertScalarAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, SuperficieHectareas, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (@L, N'Lote 3', 10, @Campo, @Campania);
""", ("@L", idLicencia), ("@Campo", idCampo), ("@Campania", idCampania));
        var idCultivo = await InsertScalarAsync(admin, """
INSERT INTO dbo.Cultivos (IdLicencia, Nombre, Activo)
OUTPUT INSERTED.Id
VALUES (@L, N'Soja', 1);
""", ("@L", idLicencia));
        var idCiclo = 0;
        if (crearCiclo)
        {
            idCiclo = await InsertScalarAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, @Lote, @Cultivo, @Campania, GETDATE());
""", ("@L", idLicencia), ("@Lote", idLote), ("@Cultivo", idCultivo), ("@Campania", idCampania));
        }

        var idCatalogo = await InsertScalarAsync(admin, """
INSERT INTO dbo.Catalogos (Tipo, Nombre, IdLicencia, Activo)
OUTPUT INSERTED.Id
VALUES (22, N'Glifosato', @L, 1);
""", ("@L", idLicencia));
        var idDeposito = await InsertScalarAsync(admin, """
INSERT INTO dbo.Depositos (IdLicencia, Nombre, Activo, EsPredeterminado)
OUTPUT INSERTED.Id
VALUES (@L, N'Principal', 1, 1);
""", ("@L", idLicencia));
        var idProducto = await InsertScalarAsync(admin, """
INSERT INTO dbo.Productos (IdLicencia, Nombre, Tipo, IdCatalogo, Activo)
OUTPUT INSERTED.Id
VALUES (@L, N'Glifosato', 1, @Catalogo, 1);
""", ("@L", idLicencia), ("@Catalogo", idCatalogo));

        return new SeedFase2(idLicencia, idCampania, idCampo, idLote, idCultivo, idCiclo,
            idUsuario, idCatalogo, idDeposito, idProducto, sufijo);
    }

    private async Task LimpiarLicenciaAsync(SqlConnection admin, int idLicencia)
    {
        await ExecuteAsync(admin, """
DELETE FROM dbo.MovimientosStock WHERE IdLicencia = @L;
DELETE FROM dbo.StockProductoDeposito WHERE IdLicencia = @L;
DELETE FROM dbo.Pulverizaciones WHERE IdLicencia = @L;
DELETE FROM dbo.Fertilizaciones WHERE IdLicencia = @L;
DELETE FROM dbo.Siembras WHERE IdLicencia = @L;
DELETE FROM dbo.Gastos WHERE IdLicencia = @L;
DELETE FROM dbo.CapturasEntrantes WHERE IdLicencia = @L;
DELETE FROM dbo.VinculosWhatsApp WHERE IdLicencia = @L;
DELETE FROM dbo.ConsumosServicio WHERE IdLicencia = @L;
DELETE FROM dbo.OperacionesIdempotentes WHERE IdLicencia = @L;
DELETE FROM dbo.AdjuntoOperacion WHERE IdLicencia = @L;
DELETE FROM dbo.Productos WHERE IdLicencia = @L;
DELETE FROM dbo.Depositos WHERE IdLicencia = @L;
DELETE FROM dbo.CicloCultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Lotes WHERE IdLicencia = @L;
DELETE FROM dbo.Campos WHERE IdLicencia = @L;
DELETE FROM dbo.Cultivos WHERE IdLicencia = @L;
DELETE FROM dbo.Catalogos WHERE IdLicencia = @L;
DELETE FROM dbo.Campanias WHERE IdLicencia = @L;
DELETE FROM dbo.Usuarios WHERE IdLicencia = @L;
DELETE FROM dbo.Licencias WHERE Id = @L;
""", ("@L", idLicencia));
    }

    // ============================================================
    // Esquema / índices
    // ============================================================

    [Fact]
    public async Task Esquema_TablasIndicesUnicosYFksDeCaptura()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = NuevoSufijo();
        var seed = await SembrarAsync(admin, sufijo);
        try
        {
            foreach (var tabla in new[] { "VinculosWhatsApp", "CapturasEntrantes", "ConsumosServicio" })
            {
                Assert.Equal(1, await ScalarLongAsync(admin,
                    $"SELECT CASE WHEN OBJECT_ID(N'dbo.{tabla}', N'U') IS NULL THEN 0 ELSE 1 END;"));
            }

            // Índice único por licencia+teléfono activo (filtrado).
            await ExecuteAsync(admin, """
INSERT INTO dbo.VinculosWhatsApp (IdLicencia, IdUsuario, TelefonoNormalizado, Estado, Activo)
VALUES (@L, @U, N'5491155551234', 2, 1);
""", ("@L", seed.IdLicencia), ("@U", seed.IdUsuario));
            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(admin, """
INSERT INTO dbo.VinculosWhatsApp (IdLicencia, IdUsuario, TelefonoNormalizado, Estado, Activo)
VALUES (@L, @U, N'5491155551234', 2, 1);
""", ("@L", seed.IdLicencia), ("@U", seed.IdUsuario)));
            // Mismo teléfono inactivo permitido.
            await ExecuteAsync(admin, """
INSERT INTO dbo.VinculosWhatsApp (IdLicencia, IdUsuario, TelefonoNormalizado, Estado, Activo)
VALUES (@L, @U, N'5491155551234', 3, 0);
""", ("@L", seed.IdLicencia), ("@U", seed.IdUsuario));
            // Mismo teléfono en otra licencia permitido por índice (la app lo bloquea).
            var idOtraLicencia = await InsertScalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id VALUES (N'Otra', 1, 0, 0);
""");
            try
            {
                var idOtraUsuario = await InsertScalarAsync(admin, """
INSERT INTO dbo.Usuarios (IdLicencia, Nombre, Email, Rol, Activo, PasswordHash, PasswordSalt, SuperAdmin)
OUTPUT INSERTED.Id VALUES (@L, N'Otro', @Email, 0, 1, N'h', 0x00, 0);
""", ("@L", idOtraLicencia), ("@Email", $"otro-{sufijo}@test.local"));
                await ExecuteAsync(admin, """
INSERT INTO dbo.VinculosWhatsApp (IdLicencia, IdUsuario, TelefonoNormalizado, Estado, Activo)
VALUES (@L, @U, N'5491155551234', 2, 1);
""", ("@L", idOtraLicencia), ("@U", idOtraUsuario));
            }
            finally
            {
                await ExecuteAsync(admin, "DELETE FROM dbo.VinculosWhatsApp WHERE IdLicencia = @L;", ("@L", idOtraLicencia));
                await ExecuteAsync(admin, "DELETE FROM dbo.Usuarios WHERE IdLicencia = @L;", ("@L", idOtraLicencia));
                await ExecuteAsync(admin, "DELETE FROM dbo.Licencias WHERE Id = @L;", ("@L", idOtraLicencia));
            }

            // ProveedorMessageId único global.
            await ExecuteAsync(admin, """
INSERT INTO dbo.CapturasEntrantes (IdLicencia, IdUsuario, Canal, ProveedorMessageId, TipoMensaje, Estado)
VALUES (@L, @U, 1, @Msg, 1, 1);
""", ("@L", seed.IdLicencia), ("@U", seed.IdUsuario), ("@Msg", "wamid-" + sufijo));
            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(admin, """
INSERT INTO dbo.CapturasEntrantes (IdLicencia, IdUsuario, Canal, ProveedorMessageId, TipoMensaje, Estado)
VALUES (@L, @U, 1, @Msg, 1, 1);
""", ("@L", seed.IdLicencia), ("@U", seed.IdUsuario), ("@Msg", "wamid-" + sufijo)));

            // ConsumosServicio único por licencia/servicio/periodo.
            await ExecuteAsync(admin, """
INSERT INTO dbo.ConsumosServicio (IdLicencia, Servicio, Periodo, Cantidad, TokensEntrada, TokensSalida, CostoEstimadoUsd)
VALUES (@L, N'WhatsApp', N'202612', 1, 0, 0, 0);
""", ("@L", seed.IdLicencia));
            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(admin, """
INSERT INTO dbo.ConsumosServicio (IdLicencia, Servicio, Periodo, Cantidad, TokensEntrada, TokensSalida, CostoEstimadoUsd)
VALUES (@L, N'WhatsApp', N'202612', 1, 0, 0, 0);
""", ("@L", seed.IdLicencia)));
        }
        finally
        {
            await LimpiarLicenciaAsync(admin, seed.IdLicencia);
        }
    }

    // ============================================================
    // RLS
    // ============================================================

    [Fact]
    public async Task Rls_AislaLecturaYBbloqueaEscrituraEntreLicencias()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = NuevoSufijo();
        var seedA = await SembrarAsync(admin, sufijo + "a");
        var seedB = await SembrarAsync(admin, sufijo + "b");
        try
        {
            await ExecuteAsync(admin, """
INSERT INTO dbo.VinculosWhatsApp (IdLicencia, IdUsuario, TelefonoNormalizado, Estado, Activo)
VALUES (@LA, @UA, @TelA, 2, 1), (@LB, @UB, @TelB, 2, 1);
INSERT INTO dbo.CapturasEntrantes (IdLicencia, IdUsuario, Canal, ProveedorMessageId, TipoMensaje, Estado)
VALUES (@LA, @UA, 1, @MsgA, 1, 1), (@LB, @UB, 1, @MsgB, 1, 1);
INSERT INTO dbo.ConsumosServicio (IdLicencia, Servicio, Periodo, Cantidad, TokensEntrada, TokensSalida, CostoEstimadoUsd)
VALUES (@LA, N'WhatsApp', N'202612', 1, 0, 0, 0), (@LB, N'WhatsApp', N'202612', 1, 0, 0, 0);
""",
                ("@LA", seedA.IdLicencia), ("@UA", seedA.IdUsuario), ("@LB", seedB.IdLicencia), ("@UB", seedB.IdUsuario),
                ("@TelA", "54911" + sufijo + "a"), ("@TelB", "54911" + sufijo + "b"),
                ("@MsgA", "wamid-" + sufijo + "-a"), ("@MsgB", "wamid-" + sufijo + "-b"));

            await using var appA = await OpenAppAsync(seedA.IdLicencia);
            foreach (var tabla in new[] { "VinculosWhatsApp", "CapturasEntrantes", "ConsumosServicio" })
            {
                Assert.Equal(1, await ScalarLongAsync(appA,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE IdLicencia IN (@A, @B);",
                    ("@A", seedA.IdLicencia), ("@B", seedB.IdLicencia)));
                Assert.Equal(0, await ScalarLongAsync(appA,
                    $"SELECT COUNT(*) FROM dbo.{tabla} WHERE IdLicencia = @B;",
                    ("@B", seedB.IdLicencia)));
            }

            // INSERT de otra licencia bloqueado por RLS.
            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(appA, """
INSERT INTO dbo.CapturasEntrantes (IdLicencia, IdUsuario, Canal, ProveedorMessageId, TipoMensaje, Estado)
VALUES (@LB, @UB, 1, @MsgB2, 1, 1);
""", ("@LB", seedB.IdLicencia), ("@UB", seedB.IdUsuario), ("@MsgB2", "wamid-" + sufijo + "-b2")));
            await Assert.ThrowsAsync<SqlException>(() => ExecuteAsync(appA, """
INSERT INTO dbo.ConsumosServicio (IdLicencia, Servicio, Periodo, Cantidad, TokensEntrada, TokensSalida, CostoEstimadoUsd)
VALUES (@LB, N'IA', N'202612', 1, 0, 0, 0);
""", ("@LB", seedB.IdLicencia)));

            // UPDATE/DELETE de filas ajenas no las alcanza (0 filas).
            Assert.Equal(0, await ExecuteAsync(appA,
                "UPDATE dbo.ConsumosServicio SET Cantidad = 99 WHERE IdLicencia = @B;",
                ("@B", seedB.IdLicencia)));
            Assert.Equal(0, await ExecuteAsync(appA,
                "DELETE FROM dbo.VinculosWhatsApp WHERE IdLicencia = @B;",
                ("@B", seedB.IdLicencia)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.VinculosWhatsApp WHERE IdLicencia = @B;",
                ("@B", seedB.IdLicencia)));
        }
        finally
        {
            await LimpiarLicenciaAsync(admin, seedA.IdLicencia);
            await LimpiarLicenciaAsync(admin, seedB.IdLicencia);
        }
    }

    // ============================================================
    // Flujo completo con proveedores falsos y SQL real
    // ============================================================

    private sealed class FakeCloudClient : IWhatsAppCloudClient
    {
        public List<(string Telefono, string Mensaje)> Enviados { get; } = new();
        public Task<OperationResult<WhatsAppMediaDescarga>> DescargarMediaAsync(string mediaId, bool esAudio, CancellationToken cancellationToken = default)
            => Task.FromResult(OperationResult<WhatsAppMediaDescarga>.Failure("no usado", "NOT_USED"));
        public Task<OperationResult> EnviarTextoAsync(string telefonoNormalizado, string mensaje, CancellationToken cancellationToken = default)
        {
            Enviados.Add((telefonoNormalizado, mensaje));
            return Task.FromResult(OperationResult.SuccessResult());
        }
    }

    private sealed class FakeTranscripcion : ITranscripcionAudioService
    {
        public Task<OperationResult<ResultadoTranscripcion>> TranscribirAsync(byte[] audio, string contentType, CancellationToken cancellationToken = default)
            => Task.FromResult(OperationResult<ResultadoTranscripcion>.Failure("no usado", "NOT_USED"));
    }

    private sealed class FakeExtractorReglas : IExtraccionLaborIAService
    {
        public Task<OperationResult<ResultadoExtraccionIA>> ExtraerAsync(ExtraccionLaborRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(OperationResult<ResultadoExtraccionIA>.SuccessResult(new ResultadoExtraccionIA
            {
                Borrador = ReglasExtraccionLabor.Extraer(request),
                TokensEntrada = 15,
                TokensSalida = 5,
                CostoEstimadoUsd = 0.02m,
                Proveedor = "Reglas"
            }));
    }

    private sealed class FakeUserContext : IUserContext
    {
        public int? IdLicencia { get; set; }
        public int? IdCampaña { get; set; }
        public int IdUsuario { get; set; }
        public string UserName { get; set; } = "it-fase2";
        public bool IsAuthenticated { get; set; } = true;
        public bool IsSuperAdmin => false;
        public bool IsSimulating => false;
        public UserAuth User { get; set; } = new();
        public void SetSimulatedLicencia(int? licenciaId) { }
        public void SetSimulatedCampania(int? campaniaId) { }
        public void SetCampaniaActiva(int? campaniaId) { }
        public void ClearSimulation() { }
        public void SetLoginProcess(bool isInLogin) { }
    }

    private AppDbContext CrearContexto(TenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;
        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IConfiguration CrearConfig()
    {
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:Habilitado"] = "true",
            ["WhatsApp:PhoneNumberId"] = "123",
            ["WhatsApp:AccessToken"] = "token",
            ["WhatsApp:AppSecret"] = "secret",
            ["WhatsApp:VerifyToken"] = "verify",
            ["WhatsApp:CodigoExpiracionMinutos"] = "10",
            ["WhatsApp:ExpiracionCapturaHoras"] = "24",
            ["WhatsApp:MaxMensajesPorMinuto"] = "60",
            ["IA:Habilitado"] = "false"
        }).Build();
    }

    [Fact]
    public async Task FlujoWebhookTexto_AConfirmarPulverizacionConStockYConsumos_EnSql()
    {
        await using var admin = await OpenAdminAsync();
        var sufijo = NuevoSufijo();
        var seed = await SembrarAsync(admin, sufijo);
        var digitos = string.Concat(sufijo.Select(c => (char)('0' + ((c % 10 + 10) % 10))));
        var telefono = "54911" + digitos;
        try
        {
            await ExecuteAsync(admin, """
INSERT INTO dbo.VinculosWhatsApp (IdLicencia, IdUsuario, TelefonoNormalizado, Estado, Activo, FechaVerificacion)
VALUES (@L, @U, @Tel, 2, 1, GETDATE());
""", ("@L", seed.IdLicencia), ("@U", seed.IdUsuario), ("@Tel", telefono));

            var payload = JsonSerializer.Serialize(new
            {
                entry = new[]
                {
                    new
                    {
                        changes = new[]
                        {
                            new
                            {
                                value = new
                                {
                                    messages = new object[]
                                    {
                                        new
                                        {
                                            id = "wamid-" + sufijo,
                                            from = telefono,
                                            type = "text",
                                            text = new { body = "Pulvericé el lote 3 con glifosato 2 l/ha" }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            });

            // Fase 1: webhook anónimo (sin scope de tenant; usa system scope acotado para buscar el teléfono).
            var cloud = new FakeCloudClient();
            int idCaptura;
            var accessorWebhook = new TenantScopeAccessor();
            using (var context = CrearContexto(accessorWebhook))
            {
                var uow = new UnitOfWork(context);
                var userAnon = new FakeUserContext();
                var consumo = new ConsumoServicioService(uow, NullLogger<ConsumoServicioService>.Instance, userAnon);
                var whatsApp = new WhatsAppService(
                    uow,
                    NullLogger<WhatsAppService>.Instance,
                    userAnon,
                    accessorWebhook,
                    CrearConfig(),
                    cloud,
                    new FakeTranscripcion(),
                    new FakeExtractorReglas(),
                    consumo);

                var resultado = await whatsApp.ProcesarWebhookAsync(payload);
                Assert.True(resultado.Success, resultado.ErrorMessage);
                Assert.Equal(1, resultado.Data.Procesados);

                var duplicado = await whatsApp.ProcesarWebhookAsync(payload);
                Assert.True(duplicado.Success);
                Assert.Equal(1, duplicado.Data.Duplicados);
            }

            idCaptura = (int)await ScalarLongAsync(admin,
                "SELECT Id FROM dbo.CapturasEntrantes WHERE ProveedorMessageId = @M;",
                ("@M", "wamid-" + sufijo));
            Assert.True(idCaptura > 0);
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.CapturasEntrantes WHERE IdLicencia = @L AND Estado = 1;",
                ("@L", seed.IdLicencia)));
            Assert.Equal(2, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ConsumosServicio WHERE IdLicencia = @L;",
                ("@L", seed.IdLicencia)));
            Assert.Equal(1, await ScalarLongAsync(admin,
                "SELECT COUNT(*) FROM dbo.ConsumosServicio WHERE IdLicencia = @L AND Servicio = N'IA' AND TokensEntrada = 15;",
                ("@L", seed.IdLicencia)));
            Assert.Single(cloud.Enviados);

            // Fase 2: confirmación con servicios reales de actividad y stock.
            var idLabor = 0;
            var accessorConfirm = new TenantScopeAccessor();
            using (accessorConfirm.BeginScope(new TenantScope(
                       seed.IdLicencia, seed.IdCampania, seed.IdUsuario, "it-fase2", false)))
            {
                await using var context = CrearContexto(accessorConfirm);
                var uow = new UnitOfWork(context);
                var user = new FakeUserContext
                {
                    IdLicencia = seed.IdLicencia,
                    IdCampaña = seed.IdCampania,
                    IdUsuario = seed.IdUsuario,
                    User = new UserAuth
                    {
                        UserName = "it-fase2",
                        IdLicencia = seed.IdLicencia,
                        IdCampaña = seed.IdCampania,
                        IdUsuario = seed.IdUsuario,
                        IdRol = Roles.Administrador,
                        Moneda = Monedas.Peso
                    }
                };
                var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                var actividadService = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);
                var idempotente = new OperacionIdempotenteService(uow, NullLogger<OperacionIdempotenteService>.Instance, user);
                var consumo = new ConsumoServicioService(uow, NullLogger<ConsumoServicioService>.Instance, user);
                var moneda = new Mock<IMonedaService>();
                moneda.Setup(m => m.ObtenerTipoCambioActualAsync())
                    .ReturnsAsync(new Moneda { Id = 1, TipoCambioReferencia = 1000m });
                var capturaService = new CapturaService(
                    uow,
                    NullLogger<CapturaService>.Instance,
                    user,
                    consumo,
                    idempotente,
                    actividadService,
                    moneda.Object,
                    CrearConfig());

                var confirmacion = await capturaService.ConfirmarAsync(idCaptura);
                Assert.True(confirmacion.Success, confirmacion.ErrorMessage);
                idLabor = confirmacion.Data;
                Assert.True(idLabor > 0);

                var pulv = await context.Pulverizaciones.AsNoTracking().SingleAsync(p => p.Id == idLabor);
                Assert.Equal(seed.IdLicencia, pulv.IdLicencia);
                Assert.Equal(seed.IdLote, pulv.IdLote);
                Assert.Equal(seed.IdCatalogo, pulv.IdProductoAgroquimico);
                Assert.Equal(2m, pulv.Dosis);
                Assert.Equal(20m, pulv.CantidadProductoStock);
                Assert.Equal(seed.IdDeposito, pulv.IdDepositoStock);

                var captura = await context.CapturasEntrantes.AsNoTracking().SingleAsync(c => c.Id == idCaptura);
                Assert.Equal(EstadoCaptura.Confirmada, captura.Estado);
                Assert.Equal(idLabor, captura.IdOperacionResultado);
                Assert.Equal(1, await context.MovimientosStock.CountAsync(m => m.IdLabor == idLabor));
                Assert.Equal(-20m, (await context.StocksProductoDeposito.AsNoTracking().SingleAsync()).Cantidad);
                // El draft ya tenía ConsumoRegistrado=true del webhook: no se duplica el consumo.
                Assert.Equal(2, await context.ConsumosServicio.CountAsync());
                Assert.Equal(1, await context.OperacionesIdempotentes.CountAsync());
            }

            // Segundo intento de confirmación (nuevo contexto): idempotente.
            var accessorReintento = new TenantScopeAccessor();
            using (accessorReintento.BeginScope(new TenantScope(
                       seed.IdLicencia, seed.IdCampania, seed.IdUsuario, "it-fase2", false)))
            {
                await using var context = CrearContexto(accessorReintento);
                var uow = new UnitOfWork(context);
                var user = new FakeUserContext
                {
                    IdLicencia = seed.IdLicencia,
                    IdCampaña = seed.IdCampania,
                    IdUsuario = seed.IdUsuario,
                    User = new UserAuth
                    {
                        UserName = "it-fase2",
                        IdLicencia = seed.IdLicencia,
                        IdCampaña = seed.IdCampania,
                        IdUsuario = seed.IdUsuario,
                        IdRol = Roles.Administrador,
                        Moneda = Monedas.Peso
                    }
                };
                var depositoService = new DepositoService(uow, NullLogger<ServiceBase<Deposito>>.Instance, user);
                var stockService = new StockService(uow, NullLogger<ServiceBase<MovimientoStock>>.Instance, user, depositoService);
                var actividadService = new ActividadService(
                    NullLogger<ActividadService>.Instance, user, uow, context, stockService);
                var idempotente = new OperacionIdempotenteService(uow, NullLogger<OperacionIdempotenteService>.Instance, user);
                var consumo = new ConsumoServicioService(uow, NullLogger<ConsumoServicioService>.Instance, user);
                var moneda = new Mock<IMonedaService>();
                moneda.Setup(m => m.ObtenerTipoCambioActualAsync())
                    .ReturnsAsync(new Moneda { Id = 1, TipoCambioReferencia = 1000m });
                var capturaService = new CapturaService(
                    uow, NullLogger<CapturaService>.Instance, user, consumo, idempotente,
                    actividadService, moneda.Object, CrearConfig());

                var reintento = await capturaService.ConfirmarAsync(idCaptura);
                Assert.True(reintento.Success, reintento.ErrorMessage);
                Assert.Equal(idLabor, reintento.Data);
                Assert.Equal(1, await context.Pulverizaciones.CountAsync());
                Assert.Equal(1, await context.MovimientosStock.CountAsync());
                Assert.Equal(2, await context.ConsumosServicio.CountAsync());
            }
        }
        finally
        {
            await LimpiarLicenciaAsync(admin, seed.IdLicencia);
        }
    }
}
