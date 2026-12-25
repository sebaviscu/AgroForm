using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Satelital;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class SateliteServiceTests : ServiceTestBase
    {
        private readonly ISateliteService _sateliteService;

        public SateliteServiceTests()
        {
            _sateliteService = GetService<ISateliteService>();
        }

        [Fact]
        public async Task GetIndicesLoteAsync_DebeRetornarIndicesPersistidos()
        {
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = TimeHelper.GetArgentinaTime().AddDays(-2),
                NDVI = 0.5m,
                NDWI = -0.2m,
                CloudCover = 10m,
                EsValido = true
            });

            var result = await _sateliteService.GetIndicesLoteAsync(1, idCampania: 1);

            Assert.NotNull(result);
            Assert.True(result!.EsSatelital);
            Assert.Equal(0.5m, result.UltimoNDVI);
            Assert.Equal(0.5m, result.NDVIPromedio);
            Assert.Single(result.SerieTemporal);
        }

        [Fact]
        public async Task GetIndicesLoteAsync_SinDatos_DebeRetornarNull()
        {
            var result = await _sateliteService.GetIndicesLoteAsync(999, idCampania: 1);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetIndicesCampoAsync_DebePromediarLosLotesDelCampo()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1, IdCampo = 1 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote 2", IdLicencia = 1, IdCampania = 1, IdCampo = 1 });
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = TimeHelper.GetArgentinaTime().AddDays(-2),
                NDVI = 0.4m,
                EsValido = true
            });
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 2,
                IdLote = 2,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = TimeHelper.GetArgentinaTime().AddDays(-1),
                NDVI = 0.6m,
                EsValido = true
            });

            var result = await _sateliteService.GetIndicesCampoAsync(1, idCampania: 1);

            Assert.NotNull(result);
            Assert.Equal(0.5m, result!.NDVIPromedio);
            Assert.Equal(2, result.SerieTemporal.Count);
        }

        [Fact]
        public async Task GetLotesPendientesAsync_DebeExcluirLotesConConsultaReciente()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote reciente", IdLicencia = 1, IdCampania = 1, IdCampo = 1 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote pendiente", IdLicencia = 1, IdCampania = 1, IdCampo = 1 });
            await AddTestDataAsync(new LogConsultaSatelital
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                TipoConsulta = "TIME_SERIES",
                FechaConsulta = TimeHelper.GetArgentinaTime().AddDays(-1),
                Exitoso = true
            });

            var result = await _sateliteService.GetLotesPendientesAsync(diasSinActualizar: 5, idLicencia: 1);

            Assert.Single(result);
            Assert.Equal(2, result[0].IdLote);
            Assert.Equal(999, result[0].DiasSinActualizar);
        }

        [Fact]
        public async Task GetTileAsync_FechaInvalida_DebeRetornarNull()
        {
            var result = await _sateliteService.GetTileAsync(10, 1, 2, "NDVI", "fecha-invalida");

            Assert.Null(result);
        }

        [Fact]
        public async Task GetTileAsync_CoordenadasInvalidas_DebeRetornarNull()
        {
            var result = await _sateliteService.GetTileAsync(30, 0, 0, "NDVI", "2026-01-01");

            Assert.Null(result);
        }

        [Fact]
        public async Task GetTileAsync_CacheHit_DebeLeerElArchivoSinLlamarALaApi()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"));
            var relative = Path.Combine("NDVI", "2026-01-01", "10", "1", "2.png");
            var fullPath = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            var expected = new byte[] { 1, 2, 3, 4 };
            await File.WriteAllBytesAsync(fullPath, expected);

            try
            {
                var service = new SateliteService(
                    Mock.Of<IHttpClientFactory>(),
                    new MemoryCache(new MemoryCacheOptions()),
                    Options.Create(new CopernicusConfig
                    {
                        TileCacheRoot = root,
                        TileCacheDias = 30
                    }),
                    Mock.Of<ILogger<SateliteService>>(),
                    GetService<IUnitOfWork>(),
                    GetService<IUserContext>());

                var result = await service.GetTileAsync(10, 1, 2, "NDVI", "2026-01-01");

                Assert.Equal(expected, result);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Theory]
        [InlineData("NDVI", "B04")]
        [InlineData("NDWI", "B03")]
        public async Task GetTileAsync_UsaEvalscriptUint8YCacheaElPng(string indice, string bandaEsperada)
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");

                if (request.RequestUri.AbsoluteUri == "https://sh.dataspace.copernicus.eu/api/v1/process")
                {
                    var response = new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(png)
                    };
                    response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                    return response;
                }

                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });

            try
            {
                var service = CrearService(config, factory);
                var result = await service.GetTileAsync(10, 1, 2, indice, "2024-01-15");

                Assert.NotNull(result);
                Assert.Equal(png, result);
                Assert.True(File.Exists(Path.Combine(root, indice, "2024-01-15", "10", "1", "2.png")));
                Assert.All(factory.ClientNames, n => Assert.Equal("Copernicus", n));

                var processRequest = factory.Requests.Single(r => r.Url.EndsWith("/api/v1/process"));
                Assert.Equal("https://sh.dataspace.copernicus.eu/api/v1/process", processRequest.Url);
                Assert.Contains("UINT8", processRequest.Body);
                Assert.DoesNotContain("AUTO8", processRequest.Body);
                Assert.Contains(bandaEsperada, processRequest.Body);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Theory]
        [InlineData("https://stac.dataspace.copernicus.eu/")]
        [InlineData("stac.dataspace.copernicus.eu")]
        public async Task DiscoverBestScenesAsync_UsaStacUrlCorrectaYPayloadConCollections(string stacBaseUrl)
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            config.StacBaseUrl = stacBaseUrl;
            const string stacResponse = """
                {
                  "type": "FeatureCollection",
                  "features": [
                    { "properties": { "datetime": "2024-01-26T13:56:59.024Z", "eo:cloud_cover": 12.5 } },
                    { "properties": { "datetime": "2024-01-31T13:57:01Z", "eo:cloud_cover": 3.2 } }
                  ]
                }
                """;
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse(stacResponse);

                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });

            var geometry = """{"type":"Polygon","coordinates":[[[-61.0,-33.5],[-60.9,-33.5],[-60.9,-33.4],[-61.0,-33.4],[-61.0,-33.5]]]}""";
            var service = CrearService(config, factory);
            var result = await service.DiscoverBestScenesAsync(
                geometry,
                new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2024, 1, 31, 23, 59, 59, DateTimeKind.Utc),
                80,
                5);

            Assert.Equal(2, result.Count);
            Assert.Equal(3.2, (double)result[0].CloudCover, 3);
            Assert.Equal(new DateTime(2024, 1, 31, 13, 57, 1, DateTimeKind.Utc), result[0].Fecha);
            Assert.Equal(12.5, (double)result[1].CloudCover, 3);

            var request = Assert.Single(factory.Requests);
            Assert.Equal("https://stac.dataspace.copernicus.eu/v1/search", request.Url);
            Assert.All(factory.ClientNames, n => Assert.Equal("Copernicus", n));
            Assert.Contains("2024-01-01T00:00:00Z", request.Body);
            Assert.Contains("2024-01-31T23:59:59Z", request.Body);

            using var doc = JsonDocument.Parse(request.Body);
            var root = doc.RootElement;
            Assert.Equal("sentinel-2-l2a", root.GetProperty("collections")[0].GetString());
            Assert.Equal("cql2-json", root.GetProperty("filter-lang").GetString());
            Assert.Equal(5, root.GetProperty("limit").GetInt32());
            Assert.True(root.TryGetProperty("filter", out _));
            Assert.Contains("\"property\":\"eo:cloud_cover\"", request.Body);
            Assert.Contains("\"op\":\"s_intersects\"", request.Body);
            Assert.Contains("\"type\":\"Polygon\"", request.Body);
        }

        [Fact]
        public async Task DiscoverBestScenesAsync_ErrorHttp_LanzaExcepcion()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((_, _) =>
                JsonResponse("{\"error\":\"stac caido\"}", HttpStatusCode.InternalServerError));
            var geometry = """{"type":"Polygon","coordinates":[[[-61.0,-33.5],[-60.9,-33.5],[-60.9,-33.4],[-61.0,-33.4],[-61.0,-33.5]]]}""";
            var service = CrearService(config, factory);

            await Assert.ThrowsAsync<HttpRequestException>(() =>
                service.DiscoverBestScenesAsync(
                    geometry,
                    new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    new DateTime(2024, 1, 31, 23, 59, 59, DateTimeKind.Utc)));
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_UsaStatisticalApiYPersisteIndicesConCampania()
        {
            const string geometria = """{"type":"Polygon","coordinates":[[[-61.0,-33.5],[-60.9,-33.5],[-60.9,-33.4],[-61.0,-33.4],[-61.0,-33.5]]]}""";
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new LoteGeometria
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                GeometriaOriginal = geometria,
                GeometriaSimplificada = geometria
            });

            const string stacResponse = """
                {
                  "type": "FeatureCollection",
                  "features": [
                    { "properties": { "datetime": "2024-01-26T13:56:59Z", "eo:cloud_cover": 3.85 } },
                    { "properties": { "datetime": "2024-01-31T13:57:01Z", "eo:cloud_cover": 10.2 } }
                  ]
                }
                """;
            const string ndviStats = """
                {
                  "data": [
                    { "interval": { "from": "2024-01-26T00:00:00Z", "to": "2024-01-27T00:00:00Z" },
                      "outputs": { "ndvi": { "bands": { "B0": { "stats": { "mean": 0.42 } } } } } },
                    { "interval": { "from": "2024-01-26T00:00:00Z", "to": "2024-01-27T00:00:00Z" },
                      "outputs": { "ndvi": { "bands": { "B0": { "stats": { "mean": 0.99 } } } } } },
                    { "interval": { "from": "2024-01-29T00:00:00Z", "to": "2024-01-30T00:00:00Z" },
                      "outputs": { "ndvi": { "bands": { "B0": { "stats": { "mean": 0.30 } } } } } },
                    { "interval": { "from": "2024-01-31T00:00:00Z", "to": "2024-02-01T00:00:00Z" },
                      "outputs": { "ndvi": { "bands": { "B0": { "stats": { "mean": 0.55 } } } } } }
                  ],
                  "status": "OK"
                }
                """;
            const string ndwiStats = """
                {
                  "data": [
                    { "interval": { "from": "2024-01-26T00:00:00Z", "to": "2024-01-27T00:00:00Z" },
                      "outputs": { "ndwi": { "bands": { "B0": { "stats": { "mean": 0.12 } } } } } },
                    { "interval": { "from": "2024-01-26T00:00:00Z", "to": "2024-01-27T00:00:00Z" },
                      "outputs": { "ndwi": { "bands": { "B0": { "stats": { "mean": 0.99 } } } } } },
                    { "interval": { "from": "2024-01-29T00:00:00Z", "to": "2024-01-30T00:00:00Z" },
                      "outputs": { "ndwi": { "bands": { "B0": { "stats": { "mean": 0.25 } } } } } },
                    { "interval": { "from": "2024-01-31T00:00:00Z", "to": "2024-02-01T00:00:00Z" },
                      "outputs": { "ndwi": { "bands": { "B0": { "stats": { "mean": 0.18 } } } } } }
                  ],
                  "status": "OK"
                }
                """;

            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, body) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse(stacResponse);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                {
                    var esNdwi = body.Contains("ndwi", StringComparison.Ordinal);
                    return JsonResponse(esNdwi ? ndwiStats : ndviStats);
                }

                throw new InvalidOperationException($"URL inesperada: {url}");
            });

            var service = CrearService(config, factory);
            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.True(result.Success);
            Assert.Equal(3, result.Data);
            Assert.Equal(1, factory.Requests.Count(r => r.Url == config.AuthUrl));

            var stacRequest = factory.Requests.Single(r => r.Url.EndsWith("/v1/search"));
            Assert.Contains("2024-01-20T00:00:00Z", stacRequest.Body);
            Assert.Contains("2024-01-31T23:59:59Z", stacRequest.Body);

            var statsRequests = factory.Requests.Where(r => r.Url.EndsWith("/statistics/v1")).ToList();
            Assert.Equal(2, statsRequests.Count);
            Assert.DoesNotContain(factory.Requests, r => r.Url.EndsWith("/api/v1/process"));
            Assert.Contains(statsRequests, r => r.Body.Contains("ndvi", StringComparison.Ordinal));
            Assert.Contains(statsRequests, r => r.Body.Contains("ndwi", StringComparison.Ordinal));

            foreach (var statsRequest in statsRequests)
            {
                using var doc = JsonDocument.Parse(statsRequest.Body);
                var aggregation = doc.RootElement.GetProperty("aggregation");
                Assert.Equal("P1D", aggregation.GetProperty("aggregationInterval").GetProperty("of").GetString());
                Assert.Equal(0.0001, aggregation.GetProperty("resx").GetDouble(), 6);
                Assert.Equal(0.0001, aggregation.GetProperty("resy").GetDouble(), 6);
                Assert.Equal("2024-01-25T00:00:00Z", aggregation.GetProperty("timeRange").GetProperty("from").GetString());
                Assert.Equal("2024-02-01T23:59:59Z", aggregation.GetProperty("timeRange").GetProperty("to").GetString());
                Assert.Contains("dataMask", aggregation.GetProperty("evalscript").GetString());

                var dataFilter = doc.RootElement.GetProperty("input")
                    .GetProperty("data")[0]
                    .GetProperty("dataFilter")
                    .GetProperty("timeRange");
                Assert.Equal("2024-01-25T00:00:00Z", dataFilter.GetProperty("from").GetString());
                Assert.Equal("2024-02-01T23:59:59Z", dataFilter.GetProperty("to").GetString());
            }

            DbContext.ChangeTracker.Clear();
            var indices = await DbContext.Set<IndiceSatelital>()
                .OrderBy(i => i.FechaCaptura)
                .ToListAsync();

            Assert.Equal(3, indices.Count);
            var primero = indices[0];
            Assert.Equal(new DateTime(2024, 1, 26), primero.FechaCaptura.Date);
            Assert.Equal(0.42m, Math.Round(primero.NDVI!.Value, 2));
            Assert.Equal(0.12m, Math.Round(primero.NDWI!.Value, 2));
            Assert.Equal(3.85m, Math.Round(primero.CloudCover!.Value, 2));
            Assert.Equal(1, primero.IdCampania);
            Assert.Equal(1, primero.IdLicencia);
            Assert.True(primero.EsValido);

            var sinStac = indices[1];
            Assert.Equal(new DateTime(2024, 1, 29), sinStac.FechaCaptura.Date);
            Assert.Null(sinStac.CloudCover);
            Assert.False(sinStac.EsValido);

            var segundo = indices[2];
            Assert.Equal(new DateTime(2024, 1, 31), segundo.FechaCaptura.Date);
            Assert.Equal(0.55m, Math.Round(segundo.NDVI!.Value, 2));
            Assert.Equal(0.18m, Math.Round(segundo.NDWI!.Value, 2));
            Assert.Equal(10.2m, Math.Round(segundo.CloudCover!.Value, 2));

            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.True(log.Exitoso);
            Assert.Contains("insertados=3", log.Parametros);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_SinEscenasStac_DevuelveSuccessCeroSinConsultarStats()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("{\"type\":\"FeatureCollection\",\"features\":[]}");
                throw new InvalidOperationException($"No debía llamar a {request.RequestUri}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data);
            Assert.Single(factory.Requests);
            Assert.EndsWith("/v1/search", factory.Requests[0].Url);

            DbContext.ChangeTracker.Clear();
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("Sin escenas", log.ErrorMessage);
            Assert.Contains("insertados=0|stac_scenes=0", log.Parametros);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_ErrorStac_DevuelveFailureYAuditaFallo()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((_, _) =>
                JsonResponse("{\"error\":\"stac caido\"}", HttpStatusCode.InternalServerError));
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_UPDATE_ERROR", result.ErrorCode);
            Assert.Single(factory.Requests);

            DbContext.ChangeTracker.Clear();
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("500", log.ErrorMessage);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_ErrorOidc_DevuelveAuthFailed()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}
                        """);
                if (url == config.AuthUrl)
                    return JsonResponse("{\"error\":\"invalid_client\"}", HttpStatusCode.Unauthorized);
                throw new InvalidOperationException($"No debía llamar a {url}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_AUTH_FAILED", result.ErrorCode);
            Assert.DoesNotContain(factory.Requests, r => r.Url.EndsWith("/statistics/v1"));
            DbContext.ChangeTracker.Clear();
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("autenticar", log.ErrorMessage);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_SinLote_DevuelveNotFound()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
                throw new InvalidOperationException($"No debía llamar a {request.RequestUri}"));
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(999, 1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Empty(factory.Requests);
        }

        [Theory]
        [InlineData("ndvi")]
        [InlineData("ndwi")]
        public async Task ActualizarIndicesLoteAsync_StatsParcial_DevuelveFailure(string indiceQueFalla)
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, body) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}
                        """);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                {
                    if (body.Contains(indiceQueFalla, StringComparison.Ordinal))
                        return JsonResponse("{\"error\":\"fallo\"}", HttpStatusCode.InternalServerError);
                    var esNdwi = body.Contains("ndwi", StringComparison.Ordinal);
                    var output = esNdwi ? "ndwi" : "ndvi";
                    return JsonResponse(StatsResponse(
                        output,
                        ("2024-01-26T00:00:00Z", "2024-01-27T00:00:00Z", esNdwi ? 0.12 : 0.42)));
                }
                throw new InvalidOperationException($"URL inesperada: {url}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_API_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Set<IndiceSatelital>().CountAsync());
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("COPERNICUS_API_ERROR", log.Parametros);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_StatsIncompletaEnParseo_DevuelveFailure()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, body) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}
                        """);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                {
                    if (body.Contains("ndwi", StringComparison.Ordinal))
                        return JsonResponse("{\"data\":[],\"status\":\"OK\"}");
                    return JsonResponse("""
                        {"data":[{"interval":{"from":"2024-01-26T00:00:00Z","to":"2024-01-27T00:00:00Z"},"outputs":{"ndvi":{"bands":{"B0":{"stats":{"mean":0.42}}}}}}],"status":"OK"}
                        """);
                }
                throw new InvalidOperationException($"URL inesperada: {url}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_API_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Set<IndiceSatelital>().CountAsync());
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("incompletas", log.ErrorMessage);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_StatsFechasDesalineadas_DevuelveFailure()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, body) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[
                          {"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}},
                          {"properties":{"datetime":"2024-01-31T13:57:01Z","eo:cloud_cover":10.2}}
                        ]}
                        """);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                {
                    var esNdwi = body.Contains("ndwi", StringComparison.Ordinal);
                    var output = esNdwi ? "ndwi" : "ndvi";
                    if (esNdwi)
                    {
                        return JsonResponse(StatsResponse(
                            output,
                            ("2024-01-26T00:00:00Z", "2024-01-27T00:00:00Z", 0.12)));
                    }

                    return JsonResponse(StatsResponse(
                        output,
                        ("2024-01-26T00:00:00Z", "2024-01-27T00:00:00Z", 0.42),
                        ("2024-01-31T00:00:00Z", "2024-02-01T00:00:00Z", 0.55)));
                }
                throw new InvalidOperationException($"URL inesperada: {url}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_API_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Set<IndiceSatelital>().CountAsync());
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("incompletas", log.ErrorMessage);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_StatsVacias_DevuelveSuccessCeroYAudita()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}
                        """);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                    return JsonResponse("{\"data\":[],\"status\":\"OK\"}");
                throw new InvalidOperationException($"URL inesperada: {url}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.True(result.Success);
            Assert.Equal(0, result.Data);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Set<IndiceSatelital>().CountAsync());
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("Sin estadísticas", log.ErrorMessage);
            Assert.Contains("insertados=0|stac_scenes=1", log.Parametros);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_StatsJsonMalformado_DevuelveFailure()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}
                        """);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                    return JsonResponse("no-es-json");
                throw new InvalidOperationException($"URL inesperada: {url}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_API_ERROR", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
            Assert.Equal(0, await DbContext.Set<IndiceSatelital>().CountAsync());
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("COPERNICUS_API_ERROR", log.Parametros);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_GeometriaInvalida_DevuelveUpdateErrorYAuditaFallo()
        {
            await SeedLoteConGeometriaAsync("{invalid");
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
                throw new InvalidOperationException($"No debía llamar a {request.RequestUri}"));
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_UPDATE_ERROR", result.ErrorCode);
            Assert.Empty(factory.Requests);
            DbContext.ChangeTracker.Clear();
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_FechaExistente_NoDuplica()
        {
            await SeedLoteConGeometriaAsync();
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 99,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = new DateTime(2024, 1, 26),
                NDVI = 0.1m,
                NDWI = 0.05m,
                EsValido = true
            });

            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, body) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[
                          {"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}},
                          {"properties":{"datetime":"2024-01-31T13:57:01Z","eo:cloud_cover":10.2}}
                        ]}
                        """);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                {
                    var esNdwi = body.Contains("ndwi", StringComparison.Ordinal);
                    var output = esNdwi ? "ndwi" : "ndvi";
                    return JsonResponse(StatsResponse(
                        output,
                        ("2024-01-26T00:00:00Z", "2024-01-27T00:00:00Z", 0.11),
                        ("2024-01-31T00:00:00Z", "2024-02-01T00:00:00Z", esNdwi ? 0.18 : 0.55)));
                }
                throw new InvalidOperationException($"URL inesperada: {url}");
            });
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.True(result.Success);
            Assert.Equal(1, result.Data);
            DbContext.ChangeTracker.Clear();
            var indices = await DbContext.Set<IndiceSatelital>().OrderBy(i => i.FechaCaptura).ToListAsync();
            Assert.Equal(2, indices.Count);
            Assert.Equal(new DateTime(2024, 1, 26), indices[0].FechaCaptura.Date);
            Assert.Equal(0.1m, indices[0].NDVI);
            Assert.Equal(new DateTime(2024, 1, 31), indices[1].FechaCaptura.Date);
            Assert.Equal(0.55m, Math.Round(indices[1].NDVI!.Value, 2));
        }

        [Fact]
        public async Task HealthCheckAsync_SinCredenciales_DevuelveFalse()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            config.ClientId = string.Empty;
            config.ClientSecret = string.Empty;
            var factory = new StubHttpClientFactory((request, _) =>
                throw new InvalidOperationException($"No debía llamar a {request.RequestUri}"));
            var service = CrearService(config, factory);

            var result = await service.HealthCheckAsync();

            Assert.False(result);
            Assert.Empty(factory.Requests);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_SinGeometria_DevuelveFailure()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });

            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
                throw new InvalidOperationException($"No debía llamar a {request.RequestUri}"));
            var service = CrearService(config, factory);

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 1), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("GEOMETRY_MISSING", result.ErrorCode);
            Assert.Empty(factory.Requests);
            DbContext.ChangeTracker.Clear();
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
            Assert.Contains("GEOMETRY_MISSING", log.Parametros);
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"access_token\":\"   \"}")]
        public async Task HealthCheckAsync_TokenInvalido_NoSeCacheaYReintenta(string respuestaInvalida)
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var authCalls = 0;
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                {
                    authCalls++;
                    return authCalls == 1
                        ? JsonResponse(respuestaInvalida)
                        : JsonResponse("{\"access_token\":\"token-valido\"}");
                }

                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });
            var service = CrearService(config, factory);

            var primero = await service.HealthCheckAsync();
            var segundo = await service.HealthCheckAsync();

            Assert.False(primero);
            Assert.True(segundo);
            Assert.Equal(2, authCalls);
            Assert.Equal(2, factory.Requests.Count(r => r.Url == config.AuthUrl));
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_SystemScope_ConLicenciaEsperadaCoincidentePersiste()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, body) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""
                        {"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}
                        """);
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                {
                    var esNdwi = body.Contains("ndwi", StringComparison.Ordinal);
                    return JsonResponse(StatsResponse(
                        esNdwi ? "ndwi" : "ndvi",
                        ("2024-01-26T00:00:00Z", "2024-01-27T00:00:00Z", esNdwi ? 0.12 : 0.42)));
                }
                throw new InvalidOperationException($"URL inesperada: {url}");
            });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var cache = new MemoryCache(new MemoryCacheOptions());
            var service = new SateliteService(
                factory,
                cache,
                Options.Create(config),
                Mock.Of<ILogger<SateliteService>>(),
                GetService<IUnitOfWork>(),
                userContext.Object);

            OperationResult<int> result;
            using (TenantAccessor.BeginSystemScope("test system scope"))
            {
                result = await service.ActualizarIndicesLoteAsync(
                    1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));
            }

            Assert.True(result.Success);
            Assert.Equal(1, result.Data);
            DbContext.ChangeTracker.Clear();
            var indice = await DbContext.Set<IndiceSatelital>().SingleAsync();
            Assert.Equal(1, indice.IdLicencia);
            Assert.Equal(1, indice.IdCampania);

            // La actualización exitosa invalida las versiones de caché del lote
            // y del campo con la licencia esperada (no con la clave "sys").
            Assert.True(cache.TryGetValue<int>("Satelite_Indices_Version_Lote_1_Lic_1", out var versionLote));
            Assert.Equal(1, versionLote);
            Assert.True(cache.TryGetValue<int>("Satelite_Indices_Version_Campo_1_Lic_1", out var versionCampo));
            Assert.Equal(1, versionCampo);
            Assert.False(cache.TryGetValue<int>("Satelite_Indices_Version_Lote_1_Lic_sys", out _));
            Assert.False(cache.TryGetValue<int>("Satelite_Indices_Version_Campo_1_Lic_sys", out _));
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_SystemScope_LoteDeOtraLicencia_DevuelveNotFoundYNoEscribeNada()
        {
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Test", IdLicencia = 2 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote Test", IdCampo = 2, IdCampania = 2, IdLicencia = 2 });
            await AddTestDataAsync(new LoteGeometria
            {
                Id = 2,
                IdLote = 2,
                IdLicencia = 2,
                GeometriaOriginal = """{"type":"Polygon","coordinates":[[[-61.0,-33.5],[-60.9,-33.5],[-60.9,-33.4],[-61.0,-33.4],[-61.0,-33.5]]]}""",
                GeometriaSimplificada = """{"type":"Polygon","coordinates":[[[-61.0,-33.5],[-60.9,-33.5],[-60.9,-33.4],[-61.0,-33.4],[-61.0,-33.5]]]}"""
            });

            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
                throw new InvalidOperationException($"No debía llamar a {request.RequestUri}"));

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var cache = new MemoryCache(new MemoryCacheOptions());
            var service = new SateliteService(
                factory,
                cache,
                Options.Create(config),
                Mock.Of<ILogger<SateliteService>>(),
                GetService<IUnitOfWork>(),
                userContext.Object);

            OperationResult<int> result;
            using (TenantAccessor.BeginSystemScope("test system scope"))
            {
                result = await service.ActualizarIndicesLoteAsync(
                    2, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));
            }

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Empty(factory.Requests);
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("verificar sin escrituras"))
            {
                Assert.Equal(0, await DbContext.Set<IndiceSatelital>().CountAsync());
                Assert.Equal(0, await DbContext.Set<LogConsultaSatelital>().CountAsync());
            }

            // Un lote ajeno no invalida la caché de su licencia ni la esperada.
            Assert.False(cache.TryGetValue<int>("Satelite_Indices_Version_Lote_2_Lic_1", out _));
            Assert.False(cache.TryGetValue<int>("Satelite_Indices_Version_Lote_2_Lic_2", out _));
            Assert.False(cache.TryGetValue<int>("Satelite_Indices_Version_Campo_2_Lic_1", out _));
            Assert.False(cache.TryGetValue<int>("Satelite_Indices_Version_Lote_2_Lic_sys", out _));
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_ErrorAlConsultarLote_NoAuditaLogSinPertenenciaVerificada()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
                throw new InvalidOperationException($"No debía llamar a {request.RequestUri}"));
            var service = new SateliteService(
                factory,
                new MemoryCache(new MemoryCacheOptions()),
                Options.Create(config),
                Mock.Of<ILogger<SateliteService>>(),
                new LoteQueryFallaUnitOfWork(GetService<IUnitOfWork>()),
                GetService<IUserContext>());

            OperationResult<int> result;
            using (TenantAccessor.BeginSystemScope("test system scope"))
            {
                result = await service.ActualizarIndicesLoteAsync(
                    2, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));
            }

            Assert.False(result.Success);
            Assert.Equal("COPERNICUS_UPDATE_ERROR", result.ErrorCode);
            Assert.Empty(factory.Requests);
            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("verificar sin logs"))
            {
                Assert.Equal(0, await DbContext.Set<LogConsultaSatelital>().CountAsync());
            }
        }

        private sealed class LoteQueryFallaUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            public LoteQueryFallaUnitOfWork(IUnitOfWork inner) => _inner = inner;
            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == typeof(Lote))
                    throw new InvalidOperationException("fallo simulado al consultar lotes");
                return _inner.Repository<T>();
            }
            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private async Task SeedLoteConGeometriaAsync(
            string? geometria = null)
        {
            geometria ??= """{"type":"Polygon","coordinates":[[[-61.0,-33.5],[-60.9,-33.5],[-60.9,-33.4],[-61.0,-33.4],[-61.0,-33.5]]]}""";
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new LoteGeometria
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                GeometriaOriginal = geometria,
                GeometriaSimplificada = geometria
            });
        }

        private static CopernicusConfig CrearConfig(string tileCacheRoot) => new()
        {
            ClientId = "client-test",
            ClientSecret = "secret-test",
            BaseUrl = "https://sh.dataspace.copernicus.eu",
            AuthUrl = "https://identity.dataspace.copernicus.eu/auth/realms/CDSE/protocol/openid-connect/token",
            StacBaseUrl = "https://stac.dataspace.copernicus.eu",
            TileCacheRoot = tileCacheRoot,
            TileCacheDias = 7
        };

        private SateliteService CrearService(
            CopernicusConfig config,
            IHttpClientFactory httpClientFactory,
            IMemoryCache? memoryCache = null)
        {
            return new SateliteService(
                httpClientFactory,
                memoryCache ?? new MemoryCache(new MemoryCacheOptions()),
                Options.Create(config),
                Mock.Of<ILogger<SateliteService>>(),
                GetService<IUnitOfWork>(),
                GetService<IUserContext>());
        }

        private static HttpResponseMessage JsonResponse(
            string json, HttpStatusCode status = HttpStatusCode.OK)
        {
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private static string StatsResponse(
            string output,
            params (string From, string To, double Mean)[] items)
        {
            var data = items.Select(item => new
            {
                interval = new { from = item.From, to = item.To },
                outputs = new Dictionary<string, object>
                {
                    [output] = new
                    {
                        bands = new Dictionary<string, object>
                        {
                            ["B0"] = new { stats = new { mean = item.Mean } }
                        }
                    }
                }
            }).ToArray();

            return JsonSerializer.Serialize(new { data, status = "OK" });
        }
    }

    internal sealed class StubHttpClientFactory : IHttpClientFactory
    {
        private readonly Func<HttpRequestMessage, string, HttpResponseMessage> _responder;
        public List<CapturedHttpRequest> Requests { get; } = new();
        public List<string> ClientNames { get; } = new();

        public StubHttpClientFactory(Func<HttpRequestMessage, string, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public HttpClient CreateClient(string name)
        {
            ClientNames.Add(name);
            return new HttpClient(new StubHttpMessageHandler((request, body) =>
            {
                Requests.Add(new CapturedHttpRequest(request.Method, request.RequestUri!.AbsoluteUri, body));
                return _responder(request, body);
            }));
        }
    }

    internal sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, string, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return _responder(request, body);
        }
    }

    internal sealed record CapturedHttpRequest(HttpMethod Method, string Url, string Body);
}
