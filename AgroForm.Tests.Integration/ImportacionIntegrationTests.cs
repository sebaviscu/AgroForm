using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Data.Security;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Text;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Integration;

[Collection("SqlServer")]
public sealed class ImportacionIntegrationTests
{
    private readonly SqlServerFixture _fixture;

    public ImportacionIntegrationTests(SqlServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task ImportacionCsv_ConEfYSqlReal_CreaCamposYLotesAisladosPorLicencia()
    {
        var marca = $"impcsv-{Guid.NewGuid():N}"[..16];
        var csv = "Campo;Lote;Superficie (Ha);Latitud;Longitud;Ubicacion\r\n" +
                  $"Campo propio;{marca}-Lote 1;12,5;-34,6;-58,4;Ruta 1\r\n" +
                  $"{marca}-Campo;{marca}-Lote 2;8;-34,6;-58,4;\r\n" +
                  $"{marca}-Campo Solo;;40;-34,7;-58,5;\r\n" +
                  "Campo propio;Lote propio;5;;;\r\n";

        try
        {
            // Vista previa con licencia 1 / campaña 1.
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "importador", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var servicio = CrearServicio(context, CrearUserContext(1, 1));

                var preview = await servicio.PrevisualizarAsync("importar.csv", Encoding.UTF8.GetBytes(csv));
                Assert.True(preview.Success, preview.ErrorMessage);
                Assert.Equal(4, preview.Data!.TotalFilas);
                Assert.Equal(3, preview.Data.FilasValidas);
                Assert.Equal(1, preview.Data.FilasOmitidas);
                Assert.Equal(0, preview.Data.FilasConError);
                Assert.Contains("lote ya existe", preview.Data.Filas[3].Mensaje);

                var confirmacion = await servicio.ConfirmarAsync("importar.csv", Encoding.UTF8.GetBytes(csv));
                Assert.True(confirmacion.Success, confirmacion.ErrorMessage);
                Assert.Equal(2, confirmacion.Data!.CamposCreados);
                Assert.Equal(2, confirmacion.Data.LotesCreados);
                Assert.Equal(1, confirmacion.Data.Omitidos);
                Assert.Equal(0, confirmacion.Data.Errores);
                Assert.All(confirmacion.Data.Filas.Take(3), f => Assert.Equal("Creada", f.Estado));
            }

            // Round-trip con contexto nuevo y licencia 1.
            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);
                var campo = await context.Campos.SingleAsync(c => c.Nombre == $"{marca}-Campo");
                var campoSolo = await context.Campos.SingleAsync(c => c.Nombre == $"{marca}-Campo Solo");
                Assert.Equal(1, campo.IdLicencia);
                Assert.Equal(1, campoSolo.IdLicencia);
                Assert.Equal(40m, campoSolo.SuperficieHectareas);
                Assert.Equal(-34.6, campo.Latitud);
                Assert.Equal(-58.4, campo.Longitud);
                Assert.Null(campo.CoordenadasPoligono);
                Assert.Equal(-34.7, campoSolo.Latitud);
                Assert.Equal(-58.5, campoSolo.Longitud);
                Assert.Null(campoSolo.CoordenadasPoligono);
                Assert.Equal("importador", campo.RegistrationUser);
                Assert.Equal("importador", campoSolo.RegistrationUser);
                Assert.NotNull(campo.RegistrationDate);

                var loteExistente = await context.Lotes.SingleAsync(l => l.Nombre == $"{marca}-Lote 1");
                Assert.Equal(1, loteExistente.IdLicencia);
                Assert.Equal(1, loteExistente.IdCampania);
                Assert.Equal(1, loteExistente.IdCampo);
                Assert.Equal(12.5m, loteExistente.SuperficieHectareas);

                var loteNuevo = await context.Lotes.SingleAsync(l => l.Nombre == $"{marca}-Lote 2");
                Assert.Equal(1, loteNuevo.IdLicencia);
                Assert.Equal(1, loteNuevo.IdCampania);
                Assert.Equal(campo.Id, loteNuevo.IdCampo);
                Assert.Equal(8m, loteNuevo.SuperficieHectareas);

                // El lote preexistente no se duplicó.
                Assert.Equal(1, await context.Lotes.CountAsync(l => l.IdCampo == 1 && l.Nombre == "Lote propio"));
            }

            // Licencia 2: ni query filters ni RLS exponen los registros importados.
            var accessorAjena = new TenantScopeAccessor();
            using (accessorAjena.BeginScope(new TenantScope(2, 2, 2, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorAjena);
                Assert.False(await context.Campos.AnyAsync(c => c.Nombre.StartsWith(marca)));
                Assert.False(await context.Lotes.AnyAsync(l => l.Nombre.StartsWith(marca)));

                // Si licencia 2 importa el mismo nombre, se crea en su propia licencia.
                var servicio = CrearServicio(context, CrearUserContext(2, 2));
                var csvLicencia2 = $"Campo;Lote;Superficie (Ha);Latitud;Longitud\n{marca}-Campo;{marca}-Lote 2;3;-34,6;-58,4\n";
                var preview2 = await servicio.PrevisualizarAsync("otra.csv", Encoding.UTF8.GetBytes(csvLicencia2));
                Assert.True(preview2.Success, preview2.ErrorMessage);
                Assert.Equal("Valida", preview2.Data!.Filas[0].Estado);
                Assert.Contains("Se creará el campo y el lote.", preview2.Data.Filas[0].Mensaje);

                var confirm2 = await servicio.ConfirmarAsync("otra.csv", Encoding.UTF8.GetBytes(csvLicencia2));
                Assert.True(confirm2.Success, confirm2.ErrorMessage);
                Assert.Equal(1, confirm2.Data!.CamposCreados);
                Assert.Equal(1, confirm2.Data.LotesCreados);
            }

            var accessorVerificacion = new TenantScopeAccessor();
            using (accessorVerificacion.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorVerificacion);
                Assert.Equal(1, await context.Campos.CountAsync(c => c.Nombre == $"{marca}-Campo"));
                Assert.Equal(1, await context.Lotes.CountAsync(l => l.Nombre == $"{marca}-Lote 2"));
            }

            var accessorSistema = new TenantScopeAccessor();
            using (accessorSistema.BeginSystemScope("verificar importación"))
            {
                await using var context = CrearContexto(accessorSistema);
                Assert.Equal(2, await context.Campos.CountAsync(c => c.Nombre == $"{marca}-Campo"));
                Assert.Equal(2, await context.Lotes.CountAsync(l => l.Nombre == $"{marca}-Lote 2"));
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    [Fact]
    public async Task ImportacionGeoJson_ConPoligono_GuardaGeometriaYRespetaRls()
    {
        var marca = $"impgeo-{Guid.NewGuid():N}"[..16];
        var geojson = """
        {
          "type": "FeatureCollection",
          "features": [
            {
              "type": "Feature",
              "properties": { "nombre": "LOTE_GEO", "campo": "CAMPO_GEO", "superficie": 15 },
              "geometry": {
                "type": "Polygon",
                "coordinates": [[[-58.4,-34.6],[-58.3,-34.6],[-58.3,-34.5],[-58.4,-34.5],[-58.4,-34.6]]]
              }
            }
          ]
        }
        """.Replace("LOTE_GEO", marca + "-Lote Geo").Replace("CAMPO_GEO", marca + "-Campo Geo");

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
                Assert.Equal("Lote creado con geometría.", result.Data.Filas[0].Mensaje);
                idLote = result.Data.Filas[0].LoteId!.Value;
            }

            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);
                var lote = await context.Lotes.SingleAsync(l => l.Id == idLote);
                Assert.Equal(1, lote.IdLicencia);
                Assert.Equal(1, lote.IdCampania);
                Assert.Equal(15m, lote.SuperficieHectareas);

                var campo = await context.Campos.SingleAsync(c => c.Id == lote.IdCampo);
                Assert.Equal(-34.55, campo.Latitud!.Value, 3);
                Assert.Equal(-58.35, campo.Longitud!.Value, 3);
                Assert.False(string.IsNullOrWhiteSpace(campo.CoordenadasPoligono));
                using (var poligono = System.Text.Json.JsonDocument.Parse(campo.CoordenadasPoligono!))
                {
                    Assert.Equal(System.Text.Json.JsonValueKind.Array, poligono.RootElement.ValueKind);
                    Assert.Equal(4, poligono.RootElement.GetArrayLength());
                    Assert.Equal(-34.6, poligono.RootElement[0].GetProperty("lat").GetDouble(), 3);
                    Assert.Equal(-58.4, poligono.RootElement[0].GetProperty("lng").GetDouble(), 3);
                }

                var geometria = await context.LotesGeometria.SingleAsync(g => g.IdLote == idLote);
                Assert.Equal(1, geometria.IdLicencia);
                Assert.Contains("\"type\":\"Polygon\"", geometria.GeometriaOriginal);
                Assert.Equal(geometria.GeometriaOriginal, geometria.GeometriaSimplificada);
                Assert.NotNull(geometria.AreaHa);
                Assert.True(geometria.AreaHa > 0);
                Assert.NotNull(geometria.BoundsJson);
                Assert.Contains("minLat", geometria.BoundsJson);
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
    public async Task ImportacionConcurrente_MismoArchivo_NoDuplicaRegistros()
    {
        var marca = $"impconc-{Guid.NewGuid():N}"[..16];
        var csv = $"Campo;Lote;Superficie (Ha);Latitud;Longitud\n" +
                  $"{marca}-Campo;{marca}-Lote;10;-34,6;-58,4\n";

        try
        {
            async Task<OperationResult<ImportacionResumenDto>> ConfirmarEnContexto()
            {
                var accessor = new TenantScopeAccessor();
                using (accessor.BeginScope(new TenantScope(1, 1, 1, "importador", esSuperAdmin: false)))
                {
                    await using var context = CrearContexto(accessor);
                    var servicio = CrearServicio(context, CrearUserContext(1, 1));
                    return await servicio.ConfirmarAsync("concurrente.csv", Encoding.UTF8.GetBytes(csv));
                }
            }

            var resultados = await Task.WhenAll(ConfirmarEnContexto(), ConfirmarEnContexto());

            Assert.All(resultados, r => Assert.True(r.Success, r.ErrorMessage));
            var creados = resultados.Sum(r => r.Data!.CamposCreados);
            var lotesCreados = resultados.Sum(r => r.Data!.LotesCreados);
            var omitidos = resultados.Sum(r => r.Data!.Omitidos);
            Assert.Equal(1, creados);
            Assert.Equal(1, lotesCreados);
            Assert.Equal(1, omitidos);

            var tercero = await ConfirmarEnContexto();
            Assert.True(tercero.Success, tercero.ErrorMessage);
            Assert.Equal(0, tercero.Data!.CamposCreados);
            Assert.Equal(0, tercero.Data.LotesCreados);
            Assert.Equal(1, tercero.Data.Omitidos);

            var accessorVerificacion = new TenantScopeAccessor();
            using (accessorVerificacion.BeginScope(new TenantScope(1, 1, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorVerificacion);
                Assert.Equal(1, await context.Campos.CountAsync(c => c.Nombre == $"{marca}-Campo"));
                Assert.Equal(1, await context.Lotes.CountAsync(l => l.Nombre == $"{marca}-Lote"));
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    [Fact]
    public async Task ImportacionPreview_PlanGratuito_AdvierteLimitesYConfirmacionLosRespeta()
    {
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var idLicencia = await CrearLicenciaPlanGratuitoAsync(
            _fixture.AdminConnectionString, $"IT Import Preview {sufijo}");
        var idCampania = await CrearCampaniaAsync(
            _fixture.AdminConnectionString, idLicencia, $"Campaña import {sufijo}");
        var csv = "Campo,Lote,Superficie (Ha),Latitud,Longitud\n" +
                  $"Campo A {sufijo},Lote 1 {sufijo},150,-34,-58\n" +
                  $"Campo A {sufijo},Lote 2 {sufijo},60,-34,-58\n" +
                  $"Campo B {sufijo},Lote 3 {sufijo},1,-34,-58\n";

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(idLicencia, idCampania, 1, "importador", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var servicio = CrearServicio(context, CrearUserContext(idLicencia, idCampania));

                var preview = await servicio.PrevisualizarAsync("gratis.csv", Encoding.UTF8.GetBytes(csv));
                Assert.True(preview.Success, preview.ErrorMessage);
                var datos = preview.Data!;
                Assert.True(datos.ExcedeLimites);
                Assert.Equal("Gratuito", datos.PlanCodigo);
                Assert.Equal(2, datos.UsoProyectado.CamposNuevos);
                Assert.Equal(2, datos.UsoProyectado.CamposProyectados);
                Assert.Equal(1, datos.UsoProyectado.MaxCampos);
                Assert.Equal(3, datos.UsoProyectado.LotesNuevos);
                Assert.Equal(3, datos.UsoProyectado.LotesProyectados);
                Assert.Equal(10, datos.UsoProyectado.MaxLotes);
                Assert.Equal(211m, datos.UsoProyectado.HectareasNuevas);
                Assert.Equal(211m, datos.UsoProyectado.HectareasProyectadas);
                Assert.Equal(200m, datos.UsoProyectado.MaxHectareas);
                Assert.True(datos.UsoProyectado.EsPlanGratuito);
                Assert.NotNull(datos.AdvertenciaPlan);
                Assert.Contains("campos 2/1", datos.AdvertenciaPlan);
                Assert.Contains("superficie 211/200 ha", datos.AdvertenciaPlan);
                Assert.DoesNotContain("lotes", datos.AdvertenciaPlan);

                Assert.Equal(0, await context.Campos.CountAsync(c => c.IdLicencia == idLicencia));
                Assert.Equal(0, await context.Lotes.CountAsync(l => l.IdLicencia == idLicencia));

                var confirmacion = await servicio.ConfirmarAsync("gratis.csv", Encoding.UTF8.GetBytes(csv));
                Assert.True(confirmacion.Success, confirmacion.ErrorMessage);
                Assert.Equal(1, confirmacion.Data!.CamposCreados);
                Assert.Equal(1, confirmacion.Data.LotesCreados);
                Assert.Equal(2, confirmacion.Data.Errores);
                Assert.Contains("200 ha", confirmacion.Data.Filas[1].Mensaje);
                Assert.Contains("1 campo", confirmacion.Data.Filas[2].Mensaje);
            }

            var accessorLectura = new TenantScopeAccessor();
            using (accessorLectura.BeginScope(new TenantScope(idLicencia, idCampania, 1, "test", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorLectura);
                Assert.Equal(1, await context.Campos.CountAsync(c => c.IdLicencia == idLicencia));
                Assert.Equal(1, await context.Lotes.CountAsync(l => l.IdLicencia == idLicencia));
            }
        }
        finally
        {
            await LimpiarLicenciaAsync(idLicencia);
        }
    }

    [Fact]
    public async Task ImportacionGeoJson_FallaGeometriaYCompensacion_RevierteTransaccionYReintentoFunciona()
    {
        var marca = $"impfail-{Guid.NewGuid():N}"[..16];
        var geojson = """
        {
          "type": "FeatureCollection",
          "features": [
            {
              "type": "Feature",
              "properties": { "nombre": "LOTE_GEO", "campo": "CAMPO_GEO", "superficie": 15 },
              "geometry": {
                "type": "Polygon",
                "coordinates": [[[-58.4,-34.6],[-58.3,-34.6],[-58.3,-34.5],[-58.4,-34.5],[-58.4,-34.6]]]
              }
            }
          ]
        }
        """.Replace("LOTE_GEO", marca + "-Lote Geo").Replace("CAMPO_GEO", marca + "-Campo Geo");

        try
        {
            var accessor = new TenantScopeAccessor();
            using (accessor.BeginScope(new TenantScope(1, 1, 1, "importador", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessor);
                var user = CrearUserContext(1, 1);
                var unitOfWork = new UnitOfWorkQueFalla(new UnitOfWork(context), 3, 4);
                var servicio = CrearServicio(context, user, unitOfWork);

                var result = await servicio.ConfirmarAsync("fallo.geojson", Encoding.UTF8.GetBytes(geojson));

                Assert.False(result.Success);
                Assert.Equal("DATABASE_ERROR", result.ErrorCode);
                Assert.Equal("No se pudo importar el archivo.", result.ErrorMessage);
            }

            var accessorVerificacion = new TenantScopeAccessor();
            using (accessorVerificacion.BeginSystemScope("verificar rollback importación"))
            {
                await using var context = CrearContexto(accessorVerificacion);
                Assert.Equal(0, await context.Campos.CountAsync(c => c.Nombre == $"{marca}-Campo Geo"));
                Assert.Equal(0, await context.Lotes.CountAsync(l => l.Nombre == $"{marca}-Lote Geo"));
                var idsLotes = await context.Lotes
                    .Where(l => l.Nombre == $"{marca}-Lote Geo")
                    .Select(l => l.Id)
                    .ToListAsync();
                Assert.Empty(idsLotes);
                Assert.Equal(0, await context.LotesGeometria.CountAsync(g => idsLotes.Contains(g.IdLote)));
            }

            var accessorReintento = new TenantScopeAccessor();
            using (accessorReintento.BeginScope(new TenantScope(1, 1, 1, "importador", esSuperAdmin: false)))
            {
                await using var context = CrearContexto(accessorReintento);
                var servicio = CrearServicio(context, CrearUserContext(1, 1));
                var reintento = await servicio.ConfirmarAsync("reintento.geojson", Encoding.UTF8.GetBytes(geojson));

                Assert.True(reintento.Success, reintento.ErrorMessage);
                Assert.Equal(1, reintento.Data!.CamposCreados);
                Assert.Equal(1, reintento.Data.LotesCreados);
                Assert.Equal(0, reintento.Data.Errores);
            }
        }
        finally
        {
            await LimpiarDatosAsync(marca);
        }
    }

    private sealed class UnitOfWorkQueFalla : IUnitOfWork
    {
        private readonly IUnitOfWork _inner;
        private readonly HashSet<int> _fallas;
        private int _llamadas;

        public UnitOfWorkQueFalla(IUnitOfWork inner, params int[] fallas)
        {
            _inner = inner;
            _fallas = new HashSet<int>(fallas);
        }

        public DbContext Context => _inner.Context;

        public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();

        public Task<int> SaveAsync()
        {
            _llamadas++;
            if (_fallas.Contains(_llamadas))
                throw new InvalidOperationException("Falla simulada de guardado.");

            return _inner.SaveAsync();
        }
    }

    private static async Task<int> CrearLicenciaPlanGratuitoAsync(string connectionString, string razonSocial)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
DECLARE @IdPlan INT = (SELECT TOP 1 Id FROM dbo.PlanesLicencia WHERE Codigo = N'Gratuito');
INSERT INTO dbo.Licencias (RazonSocial, Activo, TipoLicencia, EsPlanGratuito, IdPlan)
OUTPUT INSERTED.Id
VALUES (@RazonSocial, 1, 0, 1, @IdPlan);
""";
        command.Parameters.AddWithValue("@RazonSocial", razonSocial);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<int> CrearCampaniaAsync(string connectionString, int idLicencia, string nombre)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
EXEC sys.sp_set_session_context @key = N'EsSistema', @value = 1, @read_only = 0;
INSERT INTO dbo.Campanias (IdLicencia, EstadosCampania, Nombre, FechaInicio)
OUTPUT INSERTED.Id
VALUES (@IdLicencia, 1, @Nombre, GETDATE());
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        command.Parameters.AddWithValue("@Nombre", nombre);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private async Task LimpiarLicenciaAsync(int idLicencia)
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
WHERE l.IdLicencia = @IdLicencia;
DELETE FROM dbo.Lotes WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Campos WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Campanias WHERE IdLicencia = @IdLicencia;
DELETE FROM dbo.Licencias WHERE Id = @IdLicencia;
""";
        command.Parameters.AddWithValue("@IdLicencia", idLicencia);
        await command.ExecuteNonQueryAsync();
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

    private static ImportacionService CrearServicio(
        AppDbContext context,
        IUserContext userContext,
        IUnitOfWork? unitOfWork = null)
    {
        unitOfWork ??= new UnitOfWork(context);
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
