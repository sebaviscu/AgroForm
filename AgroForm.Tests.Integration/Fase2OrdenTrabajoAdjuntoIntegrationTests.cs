using AgroForm.Business.Contracts;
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
public sealed class Fase2OrdenTrabajoAdjuntoIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2OrdenTrabajoAdjuntoIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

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

    private static readonly byte[] JpegValido = new byte[]
    {
        0xFF, 0xD8,
        0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0x10, 0x00, 0x10,
        0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
        0xFF, 0xD9
    };

    private static readonly byte[] PdfValido =
        System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<<>>\nendobj\n%%EOF");

    [Fact]
    public async Task AdjuntosOrdenTrabajo_EsquemaRlsFkCompuestaIndicesYServicioReal()
    {
        await using var admin = await AbrirAdminSistemaAsync();
        Assert.True(await TablaExisteAsync(admin, "AdjuntosOrdenTrabajo"),
            "Falta la tabla dbo.AdjuntosOrdenTrabajo en los scripts SQL.");

        Assert.Equal(2, await EscalarAsync(admin, """
SELECT COUNT(*) FROM sys.indexes
WHERE object_id = OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo')
  AND name IN (N'IX_AdjuntosOrdenTrabajo_IdLicencia', N'IX_AdjuntosOrdenTrabajo_IdOrdenTrabajo');
"""));
        Assert.Equal(1, await EscalarAsync(admin, """
SELECT COUNT(*) FROM sys.foreign_keys
WHERE parent_object_id = OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo')
  AND name = N'FK_AdjuntosOrdenTrabajo_OrdenesTrabajo_Tenant';
"""));

        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var licenciaA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", "IT Adjuntos A " + sufijo));
        var licenciaB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 0, 0);
""", ("@Nombre", "IT Adjuntos B " + sufijo));

        try
        {
            var campaniaA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", licenciaA), ("@Nombre", "Camp A " + sufijo));
            var campaniaB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@L, 1, @Nombre, GETDATE());
""", ("@L", licenciaB), ("@Nombre", "Camp B " + sufijo));
            var campoA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", licenciaA), ("@Nombre", "Campo A " + sufijo));
            var campoB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (@L, @Nombre, 0, 0);
""", ("@L", licenciaB), ("@Nombre", "Campo B " + sufijo));
            var ordenA = (int)await EscalarAsync(admin, """
INSERT INTO dbo.OrdenesTrabajo
    (IdLicencia, IdCampania, IdCampo, IdLote, TipoLabor, FechaPlanificada, Estado, IdUsuarioResponsable)
OUTPUT INSERTED.Id
VALUES (@L, @C, @Campo, NULL, 3, '2026-12-26', 2, 1);
""", ("@L", licenciaA), ("@C", campaniaA), ("@Campo", campoA));
            var ordenB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.OrdenesTrabajo
    (IdLicencia, IdCampania, IdCampo, IdLote, TipoLabor, FechaPlanificada, Estado, IdUsuarioResponsable)
OUTPUT INSERTED.Id
VALUES (@L, @C, @Campo, NULL, 3, '2026-12-26', 2, 1);
""", ("@L", licenciaB), ("@C", campaniaB), ("@Campo", campoB));

            // FK compuesta: no se puede referenciar una orden de otra licencia
            // aunque se use la licencia propia en el adjunto.
            await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(admin, """
INSERT INTO dbo.AdjuntosOrdenTrabajo
    (IdLicencia, IdOrdenTrabajo, Tipo, NombreArchivo, ContentType, TamanoBytes, Contenido)
VALUES (@L, @OrdenAjena, N'croquis', N'cruzado.jpg', N'image/jpeg', 4, 0x01020304);
""", ("@L", licenciaA), ("@OrdenAjena", ordenB)));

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
                    new KeyValuePair<string, string?>("OrdenTrabajo:AdjuntoMaxBytes", "2097152"),
                    new KeyValuePair<string, string?>("OrdenTrabajo:MaxAdjuntosPorOrden", "10")
                })
                .Build();

            var userContextMock = new Mock<IUserContext>();
            userContextMock.SetupGet(u => u.IdLicencia).Returns(licenciaA);
            userContextMock.SetupGet(u => u.IdCampaña).Returns(campaniaA);
            userContextMock.SetupGet(u => u.IdUsuario).Returns(1);
            userContextMock.SetupGet(u => u.UserName).Returns("it-adjuntos");
            userContextMock.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContextMock.SetupGet(u => u.IsAuthenticated).Returns(true);
            userContextMock.SetupGet(u => u.User).Returns(new UserAuth
            {
                UserName = "it-adjuntos",
                IdLicencia = licenciaA,
                IdCampaña = campaniaA,
                IdUsuario = 1,
                IdRol = Roles.Administrador,
                Moneda = Monedas.Peso
            });
            var userContext = userContextMock.Object;

            int idAdjuntoA;
            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var uow = new UnitOfWork(context);
                var service = new OrdenTrabajoAdjuntoService(
                    uow,
                    NullLogger<ServiceBase<AdjuntoOrdenTrabajo>>.Instance,
                    userContext,
                    config);

                using (accessor.BeginScope(new TenantScope(licenciaA, campaniaA, 1, "it-adjuntos", false)))
                {
                    var subida = await service.SubirAsync(
                        ordenA, "croquis", "croquis.jpg", "image/jpeg",
                        new MemoryStream(JpegValido), JpegValido.Length);
                    Assert.True(subida.Success, subida.ErrorMessage);
                    idAdjuntoA = subida.Data!.Id;
                    Assert.Equal("image/jpeg", subida.Data.ContentType);

                    var pdf = await service.SubirAsync(
                        ordenA, "remito", "remito.pdf", "application/pdf",
                        new MemoryStream(PdfValido), PdfValido.Length);
                    Assert.True(pdf.Success, pdf.ErrorMessage);

                    var lista = await service.ListarAsync(ordenA);
                    Assert.True(lista.Success, lista.ErrorMessage);
                    Assert.Equal(2, lista.Data!.Count);

                    var ajena = await service.SubirAsync(
                        ordenB, "croquis", "ajena.jpg", "image/jpeg",
                        new MemoryStream(JpegValido), JpegValido.Length);
                    Assert.False(ajena.Success);
                    Assert.Equal("NOT_FOUND", ajena.ErrorCode);
                }
            }

            // Insertar un adjunto de B vía admin para validar RLS y aislamiento.
            var idAdjuntoB = (int)await EscalarAsync(admin, """
INSERT INTO dbo.AdjuntosOrdenTrabajo
    (IdLicencia, IdOrdenTrabajo, Tipo, NombreArchivo, ContentType, TamanoBytes, Contenido)
OUTPUT INSERTED.Id
VALUES (@L, @Orden, N'foto', N'ajena.jpg', N'image/jpeg', @Tamano, @Contenido);
""", ("@L", licenciaB), ("@Orden", ordenB), ("@Tamano", JpegValido.Length), ("@Contenido", JpegValido));

            // RLS: lectura sólo de la propia licencia.
            await using (var appA = await AbrirAppAsync(licenciaA))
            {
                Assert.Equal(2, await EscalarAsync(appA, "SELECT COUNT(*) FROM dbo.AdjuntosOrdenTrabajo;"));
                Assert.Equal(0, await EscalarAsync(appA,
                    "SELECT COUNT(*) FROM dbo.AdjuntosOrdenTrabajo WHERE IdLicencia = @L;", ("@L", licenciaB)));

                await Assert.ThrowsAsync<SqlException>(() => EjecutarAsync(appA, """
INSERT INTO dbo.AdjuntosOrdenTrabajo
    (IdLicencia, IdOrdenTrabajo, Tipo, NombreArchivo, ContentType, TamanoBytes, Contenido)
VALUES (@L, @Orden, N'foto', N'cruzada.jpg', N'image/jpeg', 4, 0x01020304);
""", ("@L", licenciaB), ("@Orden", ordenB)));

                // Grant UPDATE sobre la tabla para el rol de app.
                await EjecutarAsync(appA, """
UPDATE dbo.AdjuntosOrdenTrabajo SET NombreArchivo = NombreArchivo WHERE Id = @Id;
""", ("@Id", idAdjuntoA));

                // RLS UPDATE/DELETE cross-tenant: debe afectar 0 filas o ser
                // rechazado por el BLOCK predicate, sin tocar la fila ajena.
                try
                {
                    await EjecutarAsync(appA, """
UPDATE dbo.AdjuntosOrdenTrabajo SET NombreArchivo = N'hackeada.jpg' WHERE Id = @Id;
""", ("@Id", idAdjuntoB));
                }
                catch (SqlException)
                {
                    // Rechazado por BLOCK predicate.
                }

                try
                {
                    await EjecutarAsync(appA, """
DELETE FROM dbo.AdjuntosOrdenTrabajo WHERE Id = @Id;
""", ("@Id", idAdjuntoB));
                }
                catch (SqlException)
                {
                    // Rechazado por BLOCK predicate.
                }
            }

            // La fila de licencia B quedó intacta.
            Assert.Equal(1, await EscalarAsync(admin, """
SELECT COUNT(*) FROM dbo.AdjuntosOrdenTrabajo
WHERE Id = @Id AND IdLicencia = @L AND NombreArchivo = N'ajena.jpg';
""", ("@Id", idAdjuntoB), ("@L", licenciaB)));

            await using (var appB = await AbrirAppAsync(licenciaB))
            {
                Assert.Equal(1, await EscalarAsync(appB, "SELECT COUNT(*) FROM dbo.AdjuntosOrdenTrabajo;"));
                Assert.Equal(1, await EscalarAsync(appB,
                    "SELECT COUNT(*) FROM dbo.AdjuntosOrdenTrabajo WHERE Id = @Id;", ("@Id", idAdjuntoB)));
            }

            await using (var context = new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor))
            {
                var uow = new UnitOfWork(context);
                var service = new OrdenTrabajoAdjuntoService(
                    uow,
                    NullLogger<ServiceBase<AdjuntoOrdenTrabajo>>.Instance,
                    userContext,
                    config);

                using (accessor.BeginScope(new TenantScope(licenciaA, campaniaA, 1, "it-adjuntos", false)))
                {
                    var descarga = await service.DescargarAsync(idAdjuntoA);
                    Assert.True(descarga.Success, descarga.ErrorMessage);
                    Assert.Equal(JpegValido, descarga.Data!.Contenido);
                    Assert.Equal("croquis.jpg", descarga.Data.NombreArchivo);

                    var descargaAjena = await service.DescargarAsync(idAdjuntoB);
                    Assert.False(descargaAjena.Success);
                    Assert.Equal("NOT_FOUND", descargaAjena.ErrorCode);

                    var eliminarAjena = await service.EliminarAsync(idAdjuntoB);
                    Assert.False(eliminarAjena.Success);
                    Assert.Equal("NOT_FOUND", eliminarAjena.ErrorCode);

                    var eliminar = await service.EliminarAsync(idAdjuntoA);
                    Assert.True(eliminar.Success, eliminar.ErrorMessage);

                    var listaFinal = await service.ListarAsync(ordenA);
                    Assert.True(listaFinal.Success);
                    Assert.Single(listaFinal.Data!);
                }
            }

            Assert.Equal(1, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntosOrdenTrabajo WHERE IdLicencia = @L;", ("@L", licenciaA)));
            Assert.Equal(1, await EscalarAsync(admin,
                "SELECT COUNT(*) FROM dbo.AdjuntosOrdenTrabajo WHERE IdLicencia = @L;", ("@L", licenciaB)));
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
IF OBJECT_ID(N'dbo.EnlacesOrdenTrabajo', N'U') IS NOT NULL DELETE FROM dbo.EnlacesOrdenTrabajo WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.AdjuntosOrdenTrabajo', N'U') IS NOT NULL DELETE FROM dbo.AdjuntosOrdenTrabajo WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.OrdenesTrabajoDetalle', N'U') IS NOT NULL DELETE FROM dbo.OrdenesTrabajoDetalle WHERE IdLicencia = @L;
IF OBJECT_ID(N'dbo.OrdenesTrabajo', N'U') IS NOT NULL DELETE FROM dbo.OrdenesTrabajo WHERE IdLicencia = @L;
DELETE FROM dbo.Lotes WHERE IdLicencia = @L;
DELETE FROM dbo.Campos WHERE IdLicencia = @L;
DELETE FROM dbo.Campanias WHERE IdLicencia = @L;
DELETE FROM dbo.Usuarios WHERE IdLicencia = @L;
DELETE FROM dbo.Licencias WHERE Id = @L;
""";
        command.Parameters.AddWithValue("@L", idLicencia);
        await command.ExecuteNonQueryAsync();
    }
}
