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

[Collection("SqlServerFase2")]
public sealed class Fase2AlertasIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public Fase2AlertasIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private async Task<SqlConnection> OpenAdminSistemaAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, null, sistema: true);
        return connection;
    }

    private async Task<SqlConnection> OpenAdminSchemaAsync()
    {
        var connection = new SqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private async Task<SqlConnection> OpenAppAsync(int? idLicencia)
    {
        var connection = new SqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync();
        await SetContextAsync(connection, idLicencia);
        return connection;
    }

    private static async Task SetContextAsync(SqlConnection connection, int? idLicencia, bool sistema = false)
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

    private static async Task ExecuteAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    /// <summary>
    /// Los scripts SQL de Fase 2 los agrega la ola de esquema. Mientras tanto la
    /// base descartable de integración crea acá, de forma idempotente, las
    /// mismas tablas/índices/políticas para probar RLS y dedupe con SQL real.
    /// </summary>
    private async Task EnsureSchemaAsync()
    {
        await using (var check = await OpenAdminSchemaAsync())
        {
            foreach (var tabla in new[] { "ReglasAlerta", "PreferenciasAlertaUsuario", "AlertasEnviadas", "SuscripcionesPush" })
            {
                Assert.Equal(1, await ScalarAsync(check,
                    $"SELECT CASE WHEN OBJECT_ID(N'dbo.{tabla}', N'U') IS NULL THEN 0 ELSE 1 END;"));
            }
        }

        await using var connection = await OpenAdminSchemaAsync();
        await ExecuteAsync(connection, """
IF OBJECT_ID('dbo.ReglasAlerta', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ReglasAlerta (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdCampo INT NULL,
        IdLote INT NULL,
        Tipo INT NOT NULL,
        ParametrosJson NVARCHAR(MAX) NULL,
        Canales NVARCHAR(100) NOT NULL,
        IdUsuarioCreador INT NOT NULL,
        Activa BIT NOT NULL CONSTRAINT DF_ReglasAlerta_Activa DEFAULT 1,
        Descripcion NVARCHAR(300) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_ReglasAlerta_Licencias FOREIGN KEY (IdLicencia) REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
END

IF OBJECT_ID('dbo.PreferenciasAlertaUsuario', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PreferenciasAlertaUsuario (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        Canal NVARCHAR(30) NOT NULL,
        Activo BIT NOT NULL CONSTRAINT DF_PreferenciasAlertaUsuario_Activo DEFAULT 1,
        HoraSilencioDesde INT NULL,
        HoraSilencioHasta INT NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_PreferenciasAlertaUsuario_Licencias FOREIGN KEY (IdLicencia) REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX UX_PreferenciasAlertaUsuario_IdLicencia_IdUsuario_Canal
        ON dbo.PreferenciasAlertaUsuario(IdLicencia, IdUsuario, Canal);
END

IF OBJECT_ID('dbo.AlertasEnviadas', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AlertasEnviadas (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdRegla INT NULL,
        Tipo INT NOT NULL,
        ClaveDedupe NVARCHAR(200) NOT NULL,
        Canal NVARCHAR(30) NOT NULL,
        Estado INT NOT NULL,
        Mensaje NVARCHAR(1000) NULL,
        IdNotificacion INT NULL,
        FechaEvento DATETIME NULL,
        Error NVARCHAR(1000) NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_AlertasEnviadas_Licencias FOREIGN KEY (IdLicencia) REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX UX_AlertasEnviadas_IdLicencia_ClaveDedupe_Canal
        ON dbo.AlertasEnviadas(IdLicencia, ClaveDedupe, Canal);
END

IF OBJECT_ID('dbo.SuscripcionesPush', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SuscripcionesPush (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        IdLicencia INT NOT NULL,
        IdUsuario INT NOT NULL,
        Endpoint NVARCHAR(2048) NOT NULL,
        EndpointHash NVARCHAR(64) NOT NULL,
        P256dh NVARCHAR(512) NOT NULL,
        Auth NVARCHAR(256) NOT NULL,
        UserAgent NVARCHAR(300) NULL,
        Activa BIT NOT NULL CONSTRAINT DF_SuscripcionesPush_Activa DEFAULT 1,
        FechaBaja DATETIME NULL,
        RegistrationDate DATETIME NULL,
        RegistrationUser NVARCHAR(150) NULL,
        ModificationDate DATETIME NULL,
        ModificationUser NVARCHAR(150) NULL,
        CONSTRAINT FK_SuscripcionesPush_Licencias FOREIGN KEY (IdLicencia) REFERENCES dbo.Licencias(Id) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX UX_SuscripcionesPush_IdLicencia_EndpointHash
        ON dbo.SuscripcionesPush(IdLicencia, EndpointHash);
END
""");

        await ExecuteAsync(connection, """
IF EXISTS (SELECT 1 FROM sys.security_policies WHERE name = N'TenantPolicy')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.security_predicates WHERE object_id = OBJECT_ID('dbo.TenantPolicy') AND target_object_id = OBJECT_ID('dbo.ReglasAlerta'))
        EXEC(N'ALTER SECURITY POLICY dbo.TenantPolicy
            ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.ReglasAlerta,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReglasAlerta AFTER INSERT,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReglasAlerta AFTER UPDATE,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.ReglasAlerta BEFORE DELETE');

    IF NOT EXISTS (SELECT 1 FROM sys.security_predicates WHERE object_id = OBJECT_ID('dbo.TenantPolicy') AND target_object_id = OBJECT_ID('dbo.PreferenciasAlertaUsuario'))
        EXEC(N'ALTER SECURITY POLICY dbo.TenantPolicy
            ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario AFTER INSERT,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario AFTER UPDATE,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.PreferenciasAlertaUsuario BEFORE DELETE');

    IF NOT EXISTS (SELECT 1 FROM sys.security_predicates WHERE object_id = OBJECT_ID('dbo.TenantPolicy') AND target_object_id = OBJECT_ID('dbo.AlertasEnviadas'))
        EXEC(N'ALTER SECURITY POLICY dbo.TenantPolicy
            ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.AlertasEnviadas,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AlertasEnviadas AFTER INSERT,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AlertasEnviadas AFTER UPDATE,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.AlertasEnviadas BEFORE DELETE');

    IF NOT EXISTS (SELECT 1 FROM sys.security_predicates WHERE object_id = OBJECT_ID('dbo.TenantPolicy') AND target_object_id = OBJECT_ID('dbo.SuscripcionesPush'))
        EXEC(N'ALTER SECURITY POLICY dbo.TenantPolicy
            ADD FILTER PREDICATE dbo.fn_TenantStrictPredicate(IdLicencia) ON dbo.SuscripcionesPush,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesPush AFTER INSERT,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesPush AFTER UPDATE,
            ADD BLOCK PREDICATE dbo.fn_TenantWritePredicate(IdLicencia) ON dbo.SuscripcionesPush BEFORE DELETE');
END
""");

        var role = _fixture.AppRoleName.Replace("]", "]]");
        await ExecuteAsync(connection, $"""
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.ReglasAlerta TO [{role}];
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.PreferenciasAlertaUsuario TO [{role}];
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.AlertasEnviadas TO [{role}];
GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.SuscripcionesPush TO [{role}];
""");
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private async Task LimpiarAsync()
    {
        await using var admin = await OpenAdminSistemaAsync();
        await ExecuteAsync(admin, """
DELETE FROM dbo.AlertasEnviadas;
DELETE FROM dbo.PreferenciasAlertaUsuario;
DELETE FROM dbo.SuscripcionesPush;
DELETE FROM dbo.ReglasAlerta;
DELETE FROM dbo.Notificaciones WHERE Tipo = 3;
""");
    }

    [Fact]
    public async Task Rls_TablasNuevasAisladasPorLicenciaYWriteGuardRechazaCruce()
    {
        await EnsureSchemaAsync();
        await LimpiarAsync();
        var hash1 = SuscripcionPushService.CalcularHashEndpoint("https://push.test/a");
        var hash2 = SuscripcionPushService.CalcularHashEndpoint("https://push.test/b");
        await using (var admin = await OpenAdminSistemaAsync())
        {
            await ExecuteAsync(admin, $$"""
INSERT INTO dbo.ReglasAlerta (IdLicencia, IdCampo, Tipo, ParametrosJson, Canales, IdUsuarioCreador, Activa, Descripcion)
VALUES (1, 1, 1, N'{"TemperaturaMinimaC":0}', N'app', 1, 1, N'propia'),
       (2, 2, 1, N'{"TemperaturaMinimaC":0}', N'app', 2, 1, N'ajena');
INSERT INTO dbo.PreferenciasAlertaUsuario (IdLicencia, IdUsuario, Canal, Activo)
VALUES (1, 1, N'email', 1), (2, 2, N'email', 1);
INSERT INTO dbo.AlertasEnviadas (IdLicencia, IdRegla, Tipo, ClaveDedupe, Canal, Estado, Mensaje)
VALUES (1, 1, 1, N'clave-1', N'app', 1, N'propia'), (2, 2, 1, N'clave-1', N'app', 1, N'ajena');
INSERT INTO dbo.SuscripcionesPush (IdLicencia, IdUsuario, Endpoint, EndpointHash, P256dh, Auth, Activa)
VALUES (1, 1, N'https://push.test/a', N'{{hash1}}', N'p', N'a', 1),
       (2, 2, N'https://push.test/b', N'{{hash2}}', N'p', N'a', 1);
""");
        }

        await using (var app1 = await OpenAppAsync(1))
        {
            Assert.Equal(1, await ScalarAsync(app1, "SELECT COUNT(*) FROM dbo.ReglasAlerta"));
            Assert.Equal(1, await ScalarAsync(app1, "SELECT COUNT(*) FROM dbo.PreferenciasAlertaUsuario"));
            Assert.Equal(1, await ScalarAsync(app1, "SELECT COUNT(*) FROM dbo.AlertasEnviadas"));
            Assert.Equal(1, await ScalarAsync(app1, "SELECT COUNT(*) FROM dbo.SuscripcionesPush"));
            Assert.Equal(1, await ScalarAsync(app1, "SELECT COUNT(*) FROM dbo.ReglasAlerta WHERE IdLicencia = 1"));

            await using var insertAjeno = app1.CreateCommand();
            insertAjeno.CommandText = """
INSERT INTO dbo.ReglasAlerta (IdLicencia, Tipo, ParametrosJson, Canales, IdUsuarioCreador, Activa)
VALUES (2, 1, N'{}', N'app', 1, 1);
""";
            await Assert.ThrowsAsync<SqlException>(() => insertAjeno.ExecuteNonQueryAsync());
        }

        await using (var appSinContexto = await OpenAppAsync(null))
        {
            Assert.Equal(0, await ScalarAsync(appSinContexto, "SELECT COUNT(*) FROM dbo.ReglasAlerta"));
            Assert.Equal(0, await ScalarAsync(appSinContexto, "SELECT COUNT(*) FROM dbo.SuscripcionesPush"));
        }
    }

    [Fact]
    public async Task IndicesUnicos_DedupeYEndpointHash()
    {
        await EnsureSchemaAsync();
        await LimpiarAsync();
        var hash = SuscripcionPushService.CalcularHashEndpoint("https://push.test/dup");
        await using var admin = await OpenAdminSistemaAsync();
        await ExecuteAsync(admin, """
INSERT INTO dbo.AlertasEnviadas (IdLicencia, IdRegla, Tipo, ClaveDedupe, Canal, Estado)
VALUES (1, 1, 1, N'regla:1:helada:20260710', N'app', 1);
INSERT INTO dbo.AlertasEnviadas (IdLicencia, IdRegla, Tipo, ClaveDedupe, Canal, Estado)
VALUES (1, 1, 1, N'regla:1:helada:20260710', N'email', 1);
INSERT INTO dbo.AlertasEnviadas (IdLicencia, IdRegla, Tipo, ClaveDedupe, Canal, Estado)
VALUES (2, 2, 1, N'regla:1:helada:20260710', N'app', 1);
""");

        await using (var duplicateDedupe = admin.CreateCommand())
        {
            duplicateDedupe.CommandText = """
INSERT INTO dbo.AlertasEnviadas (IdLicencia, IdRegla, Tipo, ClaveDedupe, Canal, Estado)
VALUES (1, 1, 1, N'regla:1:helada:20260710', N'app', 1);
""";
            await Assert.ThrowsAsync<SqlException>(() => duplicateDedupe.ExecuteNonQueryAsync());
        }

        await ExecuteAsync(admin, $"""
INSERT INTO dbo.SuscripcionesPush (IdLicencia, IdUsuario, Endpoint, EndpointHash, P256dh, Auth, Activa)
VALUES (1, 1, N'https://push.test/dup', N'{hash}', N'p', N'a', 1),
       (2, 2, N'https://push.test/dup', N'{hash}', N'p', N'a', 1);
""");
        await using var duplicateHash = admin.CreateCommand();
        duplicateHash.CommandText = $"""
INSERT INTO dbo.SuscripcionesPush (IdLicencia, IdUsuario, Endpoint, EndpointHash, P256dh, Auth, Activa)
VALUES (1, 1, N'https://push.test/dup2', N'{hash}', N'p', N'a', 1);
""";
        await Assert.ThrowsAsync<SqlException>(() => duplicateHash.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task EvaluacionDosLicencias_NoCruzaDatosYRegistraDedupe()
    {
        await EnsureSchemaAsync();
        await LimpiarAsync();
        await using (var admin = await OpenAdminSistemaAsync())
        {
            await ExecuteAsync(admin, """
INSERT INTO dbo.ReglasAlerta (IdLicencia, IdCampo, Tipo, ParametrosJson, Canales, IdUsuarioCreador, Activa, Descripcion)
VALUES (1, 1, 1, N'{"TemperaturaMinimaC":0}', N'app', 1, 1, N'helada 1'),
       (2, 2, 1, N'{"TemperaturaMinimaC":0}', N'app', 2, 1, N'helada 2');
""");
        }

        var openMeteo = new Mock<IOpenMeteoService>();
        var ahora = new DateTime(2026, 7, 10, 7, 0, 0);
        openMeteo.Setup(m => m.ObtenerPronosticoAlertasAsync(It.IsAny<double?>(), It.IsAny<double?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OpenMeteoResponse
            {
                Daily = new OpenMeteoDaily
                {
                    Time = new List<string> { ahora.ToString("yyyy-MM-dd") },
                    Temperature2mMin = new List<double> { -2.0 }
                }
            });
        var email = new Mock<IEmailService>();
        var push = new Mock<IWebPushSenderService>();
        var accessor = new TenantScopeAccessor();
        using var context1 = CrearContexto(accessor);
        var uow1 = new UnitOfWork(context1);
        var userContext1 = new Mock<IUserContext>();
        userContext1.SetupGet(u => u.IdLicencia).Returns(1);
        userContext1.SetupGet(u => u.IdUsuario).Returns(1);
        userContext1.SetupGet(u => u.UserName).Returns("it");
        userContext1.SetupGet(u => u.IsSuperAdmin).Returns(false);
        var service = new AlertasService(
            uow1,
            NullLogger<ServiceBase<ReglaAlerta>>.Instance,
            userContext1.Object,
            accessor,
            openMeteo.Object,
            email.Object,
            push.Object,
            null,
            null);

        var r1 = await service.EvaluarLicenciaAsync(1, ahora);
        Assert.True(r1.Success, r1.ErrorMessage);
        Assert.Equal(1, r1.Data!.AlertasEnviadas);

        var r2 = await service.EvaluarLicenciaAsync(2, ahora);
        Assert.True(r2.Success, r2.ErrorMessage);
        Assert.Equal(1, r2.Data!.AlertasEnviadas);

        var r1Dup = await service.EvaluarLicenciaAsync(1, ahora);
        Assert.True(r1Dup.Success);
        Assert.Equal(0, r1Dup.Data!.AlertasEnviadas);
        Assert.Equal(1, r1Dup.Data.Duplicadas);

        await using var adminCheck = await OpenAdminSistemaAsync();
        Assert.Equal(2, await ScalarAsync(adminCheck, "SELECT COUNT(*) FROM dbo.AlertasEnviadas WHERE Canal = N'app'"));
        Assert.Equal(1, await ScalarAsync(adminCheck, "SELECT COUNT(*) FROM dbo.AlertasEnviadas WHERE IdLicencia = 1"));
        Assert.Equal(1, await ScalarAsync(adminCheck, "SELECT COUNT(*) FROM dbo.AlertasEnviadas WHERE IdLicencia = 2"));
        Assert.Equal(1, await ScalarAsync(adminCheck, "SELECT COUNT(*) FROM dbo.Notificaciones WHERE IdLicencia = 1 AND IdUsuario = 1 AND Tipo = 3"));
        Assert.Equal(1, await ScalarAsync(adminCheck, "SELECT COUNT(*) FROM dbo.Notificaciones WHERE IdLicencia = 2 AND IdUsuario = 2 AND Tipo = 3"));

        // RLS de la app: cada licencia ve solo su alerta y notificación.
        await using var app1 = await OpenAppAsync(1);
        Assert.Equal(1, await ScalarAsync(app1, "SELECT COUNT(*) FROM dbo.AlertasEnviadas"));
        Assert.Equal(1, await ScalarAsync(app1, "SELECT COUNT(*) FROM dbo.Notificaciones WHERE Tipo = 3"));
    }
}
