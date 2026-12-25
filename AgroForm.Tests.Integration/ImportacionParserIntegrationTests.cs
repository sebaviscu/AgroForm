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
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class ImportacionParserIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public ImportacionParserIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task ImportacionGeoJson_MultiPolygonConHueco_GuardaGeometriaCompletaYRespetaRls()
    {
        var marca = $"impgeop-{Guid.NewGuid():N}"[..16];
        var geojson = """
        {
          "type": "FeatureCollection",
          "features": [
            {
              "type": "Feature",
              "properties": { "nombre": "LOTE", "campo": "CAMPO" },
              "geometry": {
                "type": "MultiPolygon",
                "coordinates": [
                  [
                    [[-58.4,-34.6],[-58.38,-34.6],[-58.38,-34.58],[-58.4,-34.58],[-58.4,-34.6]],
                    [[-58.387,-34.587],[-58.383,-34.587],[-58.383,-34.583],[-58.387,-34.583],[-58.387,-34.587]]
                  ],
                  [
                    [[-58.37,-34.6],[-58.365,-34.6],[-58.365,-34.58],[-58.37,-34.58]]
                  ]
                ]
              }
            }
          ]
        }
        """.Replace("LOTE", marca + "-Lote Geo Multi").Replace("CAMPO", marca + "-Campo Geo Multi");

        try
        {
            int idLote;

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "importador", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var servicio = CrearServicio(context, CrearUserContext(1, 1));

                var result = await servicio.ConfirmarAsync("lotes.geojson", Encoding.UTF8.GetBytes(geojson));
                Assert.True(result.Success, result.ErrorMessage);
                Assert.Equal(1, result.Data!.CamposCreados);
                Assert.Equal(1, result.Data.LotesCreados);
                Assert.Equal(0, result.Data.Errores);
                Assert.True(result.Data.Filas[0].TienePoligono);
                idLote = result.Data.Filas[0].LoteId!.Value;
            }

            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);
                var lote = await context.Lotes.SingleAsync(l => l.Id == idLote);
                Assert.Equal(1, lote.IdLicencia);
                Assert.Equal(1, lote.IdCampania);
                Assert.True(lote.SuperficieHectareas > 0);

                var campo = await context.Campos.SingleAsync(c => c.Id == lote.IdCampo);
                using (var coords = JsonDocument.Parse(campo.CoordenadasPoligono!))
                {
                    Assert.Equal(JsonValueKind.Array, coords.RootElement.ValueKind);
                    Assert.Equal(4, coords.RootElement.GetArrayLength());
                    Assert.Equal(-34.6, coords.RootElement[0].GetProperty("lat").GetDouble(), 3);
                    Assert.Equal(-58.4, coords.RootElement[0].GetProperty("lng").GetDouble(), 3);
                }

                var geometria = await context.LotesGeometria.SingleAsync(g => g.IdLote == idLote);
                Assert.Equal(1, geometria.IdLicencia);
                Assert.Contains("\"type\":\"MultiPolygon\"", geometria.GeometriaOriginal);
                Assert.Equal(geometria.GeometriaOriginal, geometria.GeometriaSimplificada);
                using (var doc = JsonDocument.Parse(geometria.GeometriaOriginal))
                {
                    var poligonos = doc.RootElement.GetProperty("coordinates");
                    Assert.Equal(2, poligonos.GetArrayLength());
                    Assert.Equal(2, poligonos[0].GetArrayLength());
                    Assert.Equal(1, poligonos[1].GetArrayLength());
                    foreach (var poligono in poligonos.EnumerateArray())
                    {
                        foreach (var anillo in poligono.EnumerateArray())
                        {
                            Assert.Equal(anillo[0].GetRawText(), anillo[anillo.GetArrayLength() - 1].GetRawText());
                        }
                    }
                }

                Assert.Equal(Math.Round(geometria.AreaHa!.Value, 2, MidpointRounding.AwayFromZero), lote.SuperficieHectareas);
            }

            var accessorAjena = new TenantScopeAccessor();
            using (accessorAjena.BeginScope(new TenantScope(2, 2, 2, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorAjena);
                Assert.Null(await context.Lotes.SingleOrDefaultAsync(l => l.Id == idLote));
                Assert.Null(await context.LotesGeometria.SingleOrDefaultAsync(g => g.IdLote == idLote));
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    [Fact]
    public async Task ImportacionXlsx_HojaOcultaFechaYFormulaCacheada_ConfirmaCamposYLotes()
    {
        var marca = $"impxlsx-{Guid.NewGuid():N}"[..16];
        var xlsx = CrearXlsxConHojaOcultaFechaYFormula(marca + "-Campo", marca + "-Lote");

        try
        {
            int idLote;

            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "importador", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var servicio = CrearServicio(context, CrearUserContext(1, 1));

                var result = await servicio.ConfirmarAsync("campos.xlsx", xlsx);
                Assert.True(result.Success, result.ErrorMessage);
                Assert.Equal(1, result.Data!.CamposCreados);
                Assert.Equal(1, result.Data.LotesCreados);
                Assert.Equal(0, result.Data.Errores);
                Assert.Equal("2023-03-15", result.Data.Filas[0].Ubicacion);
                Assert.Equal(12.5m, result.Data.Filas[0].SuperficieHectareas);
                idLote = result.Data.Filas[0].LoteId!.Value;
            }

            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);
                var lote = await context.Lotes.SingleAsync(l => l.Id == idLote);
                Assert.Equal(1, lote.IdLicencia);
                Assert.Equal(12.5m, lote.SuperficieHectareas);
                var campo = await context.Campos.SingleAsync(c => c.Id == lote.IdCampo);
                Assert.Equal(1, campo.IdLicencia);
                Assert.Equal(-34.5, campo.Latitud!.Value, 6);
                Assert.Equal(-58.4, campo.Longitud!.Value, 6);
            }

            var accessorAjena = new TenantScopeAccessor();
            using (accessorAjena.BeginScope(new TenantScope(2, 2, 2, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorAjena);
                Assert.Null(await context.Lotes.SingleOrDefaultAsync(l => l.Id == idLote));
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    private static byte[] CrearXlsxConHojaOcultaFechaYFormula(string campo, string lote)
    {
        const string workbook =
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets>" +
            "<sheet name=\"Oculta\" sheetId=\"1\" state=\"hidden\" r:id=\"rId1\"/>" +
            "<sheet name=\"Visible\" sheetId=\"2\" r:id=\"rId2\"/>" +
            "</sheets></workbook>";
        const string rels =
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/>" +
            "<Relationship Id=\"rId2\" Target=\"worksheets/sheet2.xml\"/>" +
            "</Relationships>";
        const string hojaOculta =
            "<worksheet><sheetData><row><c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c></row></sheetData></worksheet>";
        const string styles =
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<cellXfs count=\"2\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/></cellXfs>" +
            "</styleSheet>";
        var hojaVisible =
            "<worksheet><sheetData>" +
            "<row r=\"1\">" +
            "<c r=\"A1\" t=\"inlineStr\"><is><t>Campo</t></is></c>" +
            "<c r=\"B1\" t=\"inlineStr\"><is><t>Lote</t></is></c>" +
            "<c r=\"C1\" t=\"inlineStr\"><is><t>Superficie</t></is></c>" +
            "<c r=\"D1\" t=\"inlineStr\"><is><t>Ubicacion</t></is></c>" +
            "<c r=\"E1\" t=\"inlineStr\"><is><t>Latitud</t></is></c>" +
            "<c r=\"F1\" t=\"inlineStr\"><is><t>Longitud</t></is></c>" +
            "</row>" +
            "<row r=\"2\">" +
            $"<c r=\"A2\" t=\"inlineStr\"><is><t>{campo}</t></is></c>" +
            $"<c r=\"B2\" t=\"inlineStr\"><is><t>{lote}</t></is></c>" +
            "<c r=\"C2\"><f>10+2.5</f><v>12.5</v></c>" +
            "<c r=\"D2\" s=\"1\"><f>DATE(2023,3,15)</f><v>45000</v></c>" +
            "<c r=\"E2\"><v>-34.5</v></c>" +
            "<c r=\"F2\"><v>-58.4</v></c>" +
            "</row></sheetData></worksheet>";

        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            AgregarEntrada(zip, "xl/workbook.xml", workbook);
            AgregarEntrada(zip, "xl/_rels/workbook.xml.rels", rels);
            AgregarEntrada(zip, "xl/worksheets/sheet1.xml", hojaOculta);
            AgregarEntrada(zip, "xl/worksheets/sheet2.xml", hojaVisible);
            AgregarEntrada(zip, "xl/styles.xml", styles);
        }

        return memoria.ToArray();
    }

    private static void AgregarEntrada(ZipArchive zip, string nombre, string contenido)
    {
        var entrada = zip.CreateEntry(nombre);
        using var stream = entrada.Open();
        var bytes = Encoding.UTF8.GetBytes(contenido);
        stream.Write(bytes, 0, bytes.Length);
    }

    private AppDbContext CrearContexto(ITenantScopeAccessor accessor)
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
        mock.SetupGet(u => u.UserName).Returns("importador");
        mock.SetupGet(u => u.IsSuperAdmin).Returns(false);
        mock.SetupGet(u => u.User).Returns(new UserAuth
        {
            IdLicencia = licencia,
            IdCampaña = campania,
            IdUsuario = 1,
            UserName = "importador",
            Moneda = Monedas.Peso
        });
        return mock.Object;
    }

    private static ImportacionService CrearServicio(AppDbContext context, IUserContext userContext)
    {
        var unitOfWork = new UnitOfWork(context);
        var planLicenciaService = new PlanLicenciaService(
            unitOfWork,
            NullLogger<PlanLicenciaService>.Instance,
            userContext);
        var campoService = new CampoService(
            unitOfWork,
            NullLogger<ServiceBase<Campo>>.Instance,
            userContext,
            planLicenciaService);
        var loteService = new LoteService(
            unitOfWork,
            NullLogger<LoteService>.Instance,
            userContext,
            planLicenciaService);

        return new ImportacionService(
            unitOfWork,
            campoService,
            loteService,
            planLicenciaService,
            userContext,
            Mock.Of<IConfiguration>(),
            NullLogger<ImportacionService>.Instance);
    }

    private async Task LimpiarDatosAsync(string marca)
    {
        await using var connection = new SqlConnection(_fixture.SystemConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'IdLicencia', @value = NULL, @read_only = 0;
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
DELETE g
FROM dbo.LotesGeometria g
INNER JOIN dbo.Lotes l ON l.Id = g.IdLote
WHERE l.Nombre LIKE @Patron;
DELETE FROM dbo.Lotes WHERE Nombre LIKE @Patron;
DELETE FROM dbo.Campos WHERE Nombre LIKE @Patron;
""";
        command.Parameters.AddWithValue("@Patron", marca + "%");
        await command.ExecuteNonQueryAsync();
    }
}
