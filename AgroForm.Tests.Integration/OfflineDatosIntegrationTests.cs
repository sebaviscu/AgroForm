using System.Security.Claims;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class OfflineDatosIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public OfflineDatosIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_fixture.AppConnectionString)
            .AddInterceptors(new TenantSessionContextInterceptor(accessor, _fixture.SystemConnectionString))
            .Options;

        return new AppDbContext(options, NullLogger<AppDbContext>.Instance, accessor);
    }

    private static IUserContext CrearUserContext()
    {
        var mock = new Mock<IUserContext>();
        mock.SetupGet(u => u.IdLicencia).Returns(1);
        mock.SetupGet(u => u.IdCampaña).Returns(1);
        mock.SetupGet(u => u.IdUsuario).Returns(1);
        mock.SetupGet(u => u.UserName).Returns("offline-it");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        return mock.Object;
    }

    private OfflineController CrearController(
        AppDbContext context,
        ITenantScopeAccessor accessor,
        IUserContext userContext,
        IAntiforgery antiforgery)
    {
        var unitOfWork = new UnitOfWork(context);
        var campaniaService = new CampaniaService(
            unitOfWork,
            NullLogger<ServiceBase<Campania>>.Instance,
            userContext,
            accessor,
            new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, userContext));
        var loteService = new LoteService(
            unitOfWork,
            NullLogger<LoteService>.Instance,
            userContext,
            new PlanLicenciaService(unitOfWork, NullLogger<PlanLicenciaService>.Instance, userContext));
        var cicloService = new CicloCultivoService(
            unitOfWork,
            NullLogger<CicloCultivoService>.Instance,
            userContext);
        var cultivoService = new CultivoService(
            unitOfWork,
            NullLogger<ServiceBase<Cultivo>>.Instance,
            userContext,
            accessor);
        var catalogoService = new CatalogoService(
            unitOfWork,
            NullLogger<CatalogoService>.Instance,
            userContext,
            accessor);
        var unidadService = new UnidadMedidaService(context);
        var recentService = new OfflineRecentService(
            unitOfWork,
            NullLogger<OfflineRecentService>.Instance,
            userContext,
            Mock.Of<Microsoft.Extensions.Configuration.IConfiguration>());

        var controller = new OfflineController(
            NullLogger<OfflineController>.Instance,
            campaniaService,
            loteService,
            cicloService,
            cultivoService,
            catalogoService,
            unidadService,
            antiforgery,
            recentService);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Name, "offline-it"),
                new Claim(ClaimTypes.Role, ((int)Roles.Administrador).ToString()),
                new Claim("Licencia", "1"),
                new Claim("Campania", "1"),
                new Claim("Moneda", ((int)Monedas.Peso).ToString())
            }, "AgroFormAuth"))
        };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext,
            ActionDescriptor = new ControllerActionDescriptor
            {
                ControllerName = nameof(OfflineController),
                ActionName = nameof(OfflineController.Datos)
            }
        };

        return controller;
    }

    private static async Task ExecuteAsync(
        SqlConnection connection,
        string sql,
        params (string Nombre, object? Valor)[] parametros)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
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
        foreach (var (nombre, valor) in parametros)
            command.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);
        var resultaado = await command.ExecuteScalarAsync();
        return resultaado is null or DBNull ? 0 : Convert.ToInt64(resultaado);
    }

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

    [Fact]
    public async Task OfflineDatos_ConEfYSqlReal_DevuelveDatosAisladosUnidadesRealesYHeaders()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var marca = "off-" + sufijo;

        await using var admin = await OpenAdminAsync();
        long idCampo = 0;
        long idLote = 0;
        long idLoteAjeno = 0;
        long idCultivo = 0;
        long idCiclo = 0;
        var nombresCatalogo = new[]
        {
            (Tipo: 30, Nombre: $"{marca}-MetodoSiembra"),
            (Tipo: 22, Nombre: $"{marca}-Producto"),
            (Tipo: 21, Nombre: $"{marca}-Nutriente"),
            (Tipo: 20, Nombre: $"{marca}-TipoFertilizante"),
            (Tipo: 32, Nombre: $"{marca}-MetodoAplicacion")
        };
        var nombreCatalogoAjeno = $"{marca}-Ajeno";

        try
        {
            await ExecuteAsync(admin, """
SET IDENTITY_INSERT dbo.TiposActividad ON;
INSERT INTO dbo.TiposActividad (Id, Nombre, Icono, ColorIcono)
SELECT v.Id, v.Nombre, v.Icono, v.ColorIcono
FROM (VALUES
    (2, 'Siembra', 'siembra', '#4CAF50'),
    (3, 'Pulverizacion', 'pulverizacion', '#FF9800'),
    (4, 'Fertilizado', 'fertilizado', '#9C27B0'),
    (7, 'Cosecha', 'cosecha', '#FFC107')
) AS v(Id, Nombre, Icono, ColorIcono)
WHERE NOT EXISTS (SELECT 1 FROM dbo.TiposActividad t WHERE t.Id = v.Id);
SET IDENTITY_INSERT dbo.TiposActividad OFF;
""");

            await ExecuteAsync(admin, """
SET IDENTITY_INSERT dbo.UnidadesMedida ON;
INSERT INTO dbo.UnidadesMedida (Id, Nombre, Sigla, Categoria, DimensionBase, FactorConversion, Orden, Activo)
SELECT v.Id, v.Nombre, v.Sigla, v.Categoria, v.DimensionBase, v.FactorConversion, v.Orden, v.Activo
FROM (VALUES
    (1, 'Kilogramo por Hectárea', 'Kg/Ha', 4, 4, CAST(1.0 AS DECIMAL(18,6)), 1, CAST(1 AS BIT)),
    (2, 'Kilogramo', 'Kg', 2, 1, CAST(1.0 AS DECIMAL(18,6)), 1, CAST(1 AS BIT)),
    (3, 'Litro por Hectárea', 'Lt/Ha', 5, 5, CAST(1.0 AS DECIMAL(18,6)), 1, CAST(1 AS BIT)),
    (6, 'Hectárea', 'Ha', 1, 2, CAST(1.0 AS DECIMAL(18,6)), 1, CAST(1 AS BIT)),
    (7, 'Tonelada por Hectárea', 'Tn/Ha', 4, 4, CAST(1000.0 AS DECIMAL(18,6)), 2, CAST(1 AS BIT))
) AS v(Id, Nombre, Sigla, Categoria, DimensionBase, FactorConversion, Orden, Activo)
WHERE NOT EXISTS (SELECT 1 FROM dbo.UnidadesMedida u WHERE u.Id = v.Id);
SET IDENTITY_INSERT dbo.UnidadesMedida OFF;
""");

            await ExecuteAsync(admin, """
DELETE FROM dbo.CamposLaborUnidadPermitida WHERE IdCampoLaborUnidad BETWEEN 9001 AND 9008;
DELETE FROM dbo.CamposLaborUnidad WHERE Id BETWEEN 9001 AND 9008;
SET IDENTITY_INSERT dbo.CamposLaborUnidad ON;
INSERT INTO dbo.CamposLaborUnidad (Id, IdTipoActividad, NombreCampo, NombrePropiedad, Etiqueta, Requerido, Orden, Activo) VALUES
    (9001, 2, 'Superficie', 'Superficie', 'Superficie sembrada', 0, 1, 1),
    (9002, 2, 'Densidad', 'Densidad', 'Densidad de siembra', 0, 2, 1),
    (9003, 3, 'Volumen', 'Volumen', 'Volumen de aplicación', 0, 1, 1),
    (9004, 3, 'Dosis', 'Dosis', 'Dosis del producto', 0, 2, 1),
    (9005, 4, 'Cantidad', 'Cantidad', 'Cantidad aplicada', 0, 1, 1),
    (9006, 4, 'Dosis', 'Dosis', 'Dosis del fertilizante', 0, 2, 1),
    (9007, 7, 'Rendimiento', 'Rendimiento', 'Rendimiento del cultivo', 0, 1, 1),
    (9008, 7, 'Superficie', 'SuperficieCosechada', 'Superficie cosechada', 0, 2, 1);
SET IDENTITY_INSERT dbo.CamposLaborUnidad OFF;
INSERT INTO dbo.CamposLaborUnidadPermitida (IdCampoLaborUnidad, IdUnidadMedida, EsPredeterminado, Orden) VALUES
    (9001, 6, 1, 1), (9002, 1, 1, 1), (9003, 3, 1, 1), (9004, 3, 1, 1),
    (9005, 2, 1, 1), (9006, 1, 1, 1), (9007, 7, 1, 1), (9008, 6, 1, 1);
""");

            idCampo = await ScalarLongAsync(admin, """
INSERT INTO dbo.Campos (IdLicencia, Nombre, Latitud, Longitud)
OUTPUT INSERTED.Id
VALUES (1, @Nombre, 0, 0);
""", ("@Nombre", $"{marca}-Campo"));
            idLote = await ScalarLongAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (1, @Nombre, @IdCampo, 1);
""", ("@Nombre", $"{marca}-Lote"), ("@IdCampo", idCampo));
            idLoteAjeno = await ScalarLongAsync(admin, """
INSERT INTO dbo.Lotes (IdLicencia, Nombre, IdCampo, IdCampania)
OUTPUT INSERTED.Id
VALUES (2, 'Lote ajeno', 2, 2);
""");
            idCultivo = await ScalarLongAsync(admin, """
INSERT INTO dbo.Cultivos (Nombre, IdLicencia, Activo)
OUTPUT INSERTED.Id
VALUES (@Nombre, 1, 1);
""", ("@Nombre", $"{marca}-Cultivo"));
            idCiclo = await ScalarLongAsync(admin, """
INSERT INTO dbo.CicloCultivos (IdLicencia, IdLote, IdCultivo, IdCampania, Epoca, FechaInicio)
OUTPUT INSERTED.Id
VALUES (1, @IdLote, @IdCultivo, 1, NULL, GETDATE());
""", ("@IdLote", idLote), ("@IdCultivo", idCultivo));

            foreach (var catalogo in nombresCatalogo)
            {
                await ExecuteAsync(admin, """
INSERT INTO dbo.Catalogos (Tipo, Nombre, IdLicencia, Activo)
VALUES (@Tipo, @Nombre, 1, 1);
""", ("@Tipo", catalogo.Tipo), ("@Nombre", catalogo.Nombre));
            }
            await ExecuteAsync(admin, """
INSERT INTO dbo.Catalogos (Tipo, Nombre, IdLicencia, Activo)
VALUES (30, @Nombre, 2, 1);
""", ("@Nombre", nombreCatalogoAjeno));

            var accessor = new TenantScopeAccessor();
            var userContext = CrearUserContext();
            var antiforgery = new Mock<IAntiforgery>();
            antiforgery
                .Setup(a => a.GetAndStoreTokens(It.IsAny<HttpContext>()))
                .Returns(new AntiforgeryTokenSet("csrf-offline-it", null, "__RequestVerificationToken", "X-CSRF-TOKEN"));

            using var scope = accessor.BeginScope(new TenantScope(1, 1, 1, "offline-it", esSuperAdmin: false));
            await using (var context = CrearContexto(accessor))
            {
                var controller = CrearController(context, accessor, userContext, antiforgery.Object);

                var result = await controller.Datos();

                var ok = Assert.IsType<OkObjectResult>(result);
                var response = Assert.IsType<GenericResponse<OfflineDatosVM>>(ok.Value);
                Assert.True(response.Success);
                Assert.NotNull(response.Object);
                Assert.Equal("csrf-offline-it", response.Object!.CsrfToken);
                Assert.Equal("no-store", controller.ControllerContext.HttpContext.Response.Headers["Cache-Control"].ToString());
                Assert.Equal("no-cache", controller.ControllerContext.HttpContext.Response.Headers["Pragma"].ToString());

                var json = JsonSerializer.Serialize(response.Object, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                using var documento = JsonDocument.Parse(json);
                var root = documento.RootElement;

                Assert.Equal(1, root.GetProperty("idLicencia").GetInt32());
                Assert.Equal(1, root.GetProperty("idUsuario").GetInt32());
                Assert.Equal(1, root.GetProperty("campania").GetProperty("id").GetInt32());
                Assert.Equal("En Curso", root.GetProperty("campania").GetProperty("estado").GetString());
                Assert.False(root.GetProperty("esDolarDefault").GetBoolean());

                var unidades = root.GetProperty("unidades");
                AssertUnidadJson(unidades.GetProperty("superficie"), 6, "Hectárea", "Ha");
                AssertUnidadJson(unidades.GetProperty("densidad"), 1, "Kilogramo por Hectárea", "Kg/Ha");
                AssertUnidadJson(unidades.GetProperty("volumen"), 3, "Litro por Hectárea", "Lt/Ha");
                AssertUnidadJson(unidades.GetProperty("dosisPulverizacion"), 3, "Litro por Hectárea", "Lt/Ha");
                AssertUnidadJson(unidades.GetProperty("dosisFertilizacion"), 1, "Kilogramo por Hectárea", "Kg/Ha");
                AssertUnidadJson(unidades.GetProperty("cantidad"), 2, "Kilogramo", "Kg");
                AssertUnidadJson(unidades.GetProperty("rendimiento"), 7, "Tonelada por Hectárea", "Tn/Ha");
                AssertUnidadJson(unidades.GetProperty("superficieCosechada"), 6, "Hectárea", "Ha");

                var lotes = root.GetProperty("lotes").EnumerateArray().ToList();
                var lote = Assert.Single(lotes, l => l.GetProperty("id").GetInt32() == idLote);
                Assert.Equal($"{marca}-Lote", lote.GetProperty("nombre").GetString());
                Assert.Equal($"{marca}-Campo", lote.GetProperty("campoNombre").GetString());
                Assert.Equal(idCiclo, lote.GetProperty("idCicloActivo").GetInt64());
                Assert.Equal(idCultivo, lote.GetProperty("idCultivoActivo").GetInt64());
                Assert.DoesNotContain(lotes, l => l.GetProperty("id").GetInt32() == idLoteAjeno);
                Assert.DoesNotContain(lotes, l => l.GetProperty("nombre").GetString() == "Lote ajeno");

                var cultivos = root.GetProperty("cultivos").EnumerateArray().ToList();
                Assert.Contains(cultivos, c => c.GetProperty("id").GetInt32() == idCultivo
                    && c.GetProperty("nombre").GetString() == $"{marca}-Cultivo");
                Assert.DoesNotContain(cultivos, c => c.GetProperty("nombre").GetString() == "Cultivo ajeno");

                var operaciones = root.GetProperty("operaciones");
                Assert.Contains(operaciones.GetProperty("siembra").GetProperty("metodosSiembra").EnumerateArray(),
                    x => x.GetProperty("nombre").GetString() == $"{marca}-MetodoSiembra");
                Assert.Contains(operaciones.GetProperty("pulverizacion").GetProperty("productos").EnumerateArray(),
                    x => x.GetProperty("nombre").GetString() == $"{marca}-Producto");
                Assert.Contains(operaciones.GetProperty("fertilizacion").GetProperty("nutrientes").EnumerateArray(),
                    x => x.GetProperty("nombre").GetString() == $"{marca}-Nutriente");
                Assert.Contains(operaciones.GetProperty("fertilizacion").GetProperty("tiposFertilizante").EnumerateArray(),
                    x => x.GetProperty("nombre").GetString() == $"{marca}-TipoFertilizante");
                Assert.Contains(operaciones.GetProperty("fertilizacion").GetProperty("metodosAplicacion").EnumerateArray(),
                    x => x.GetProperty("nombre").GetString() == $"{marca}-MetodoAplicacion");
                Assert.DoesNotContain(operaciones.GetProperty("siembra").GetProperty("metodosSiembra").EnumerateArray(),
                    x => x.GetProperty("nombre").GetString() == nombreCatalogoAjeno);
            }

            foreach (var estado in new[] { EstadosCamapaña.Finalizada, EstadosCamapaña.Cancelada })
            {
                await ExecuteAsync(admin,
                    "UPDATE dbo.Campanias SET EstadosCampania = @Estado WHERE Id = 1;",
                    ("@Estado", (int)estado));

                using (var context = CrearContexto(accessor))
                {
                    var controller = CrearController(context, accessor, userContext, antiforgery.Object);
                    var result = await controller.Datos();

                    var bad = Assert.IsType<BadRequestObjectResult>(result);
                    var response = Assert.IsType<GenericResponse<OfflineDatosVM>>(bad.Value);
                    Assert.False(response.Success);
                    Assert.Contains("finalizada o cancelada", response.Message);
                    Assert.Equal("no-store", controller.ControllerContext.HttpContext.Response.Headers["Cache-Control"].ToString());
                }
            }
        }
        finally
        {
            await ExecuteAsync(admin, "UPDATE dbo.Campanias SET EstadosCampania = 1 WHERE Id = 1;");
            if (idCiclo > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.CicloCultivos WHERE Id = @Id;", ("@Id", idCiclo));
            if (idLote > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Lotes WHERE Id = @Id;", ("@Id", idLote));
            if (idLoteAjeno > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Lotes WHERE Id = @Id;", ("@Id", idLoteAjeno));
            if (idCampo > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Campos WHERE Id = @Id;", ("@Id", idCampo));
            if (idCultivo > 0)
                await ExecuteAsync(admin, "DELETE FROM dbo.Cultivos WHERE Id = @Id;", ("@Id", idCultivo));
            await ExecuteAsync(admin, "DELETE FROM dbo.Catalogos WHERE Nombre LIKE @Patron;", ("@Patron", marca + "%"));
            await ExecuteAsync(admin, """
DELETE FROM dbo.CamposLaborUnidadPermitida WHERE IdCampoLaborUnidad BETWEEN 9001 AND 9008;
DELETE FROM dbo.CamposLaborUnidad WHERE Id BETWEEN 9001 AND 9008;
""");
        }
    }

    private static void AssertUnidadJson(JsonElement unidad, int id, string nombre, string sigla)
    {
        Assert.Equal(id, unidad.GetProperty("id").GetInt32());
        Assert.Equal(nombre, unidad.GetProperty("nombre").GetString());
        Assert.Equal(sigla, unidad.GetProperty("sigla").GetString());
    }
}
