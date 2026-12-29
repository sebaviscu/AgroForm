using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Business.Utilities;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
using AgroForm.Model.Satelital;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Controllers;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class SateliteServiceCoberturaFaltanteTests : ServiceTestBase
    {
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

        private static HttpResponseMessage JsonResponse(
            string json, HttpStatusCode status = HttpStatusCode.OK)
        {
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private SateliteService CrearService(
            CopernicusConfig config,
            IHttpClientFactory factory,
            IMemoryCache? cache = null,
            IUnitOfWork? unitOfWork = null,
            IUserContext? userContext = null)
        {
            return new SateliteService(
                factory,
                cache ?? new MemoryCache(new MemoryCacheOptions()),
                Options.Create(config),
                Mock.Of<ILogger<SateliteService>>(),
                unitOfWork ?? GetService<IUnitOfWork>(),
                userContext ?? GetService<IUserContext>());
        }

        private async Task SeedLoteConGeometriaAsync()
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
        }

        [Fact]
        public async Task Constructor_TileCacheRootVacio_UsaCarpetaTemporalYFunciona()
        {
            var config = CrearConfig(string.Empty);
            var service = CrearService(config, new StubHttpClientFactory((_, _) =>
                throw new InvalidOperationException("No debía llamar a la API")));

            var result = await service.GetTileAsync(10, 1, 2, "NDVI", "fecha-invalida");

            Assert.Null(result);
        }

        [Fact]
        public async Task GetTileAsync_TileExpirado_SeEliminaYRegenera()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-exp-" + Guid.NewGuid().ToString("N"));
            var relative = Path.Combine("NDVI", "2024-01-15", "10", "1", "2.png");
            var fullPath = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllBytesAsync(fullPath, new byte[] { 9, 9, 9 });
            File.SetLastWriteTimeUtc(fullPath, DateTime.UtcNow.AddDays(-30));

            var config = CrearConfig(root);
            var nuevoPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                if (request.RequestUri.AbsoluteUri == "https://sh.dataspace.copernicus.eu/api/v1/process")
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(nuevoPng) };
                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });

            try
            {
                var service = CrearService(config, factory);
                var result = await service.GetTileAsync(10, 1, 2, "NDVI", "2024-01-15");

                Assert.Equal(nuevoPng, result);
                Assert.True(File.Exists(fullPath));
                Assert.Equal(nuevoPng, await File.ReadAllBytesAsync(fullPath));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task GetTileAsync_ProcessDevuelveVacio_RetornaNull()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-vacio-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\"}");
                if (request.RequestUri.AbsoluteUri == "https://sh.dataspace.copernicus.eu/api/v1/process")
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Array.Empty<byte>()) };
                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });

            try
            {
                var result = await CrearService(config, factory)
                    .GetTileAsync(10, 1, 2, "NDVI", "2024-01-15");

                Assert.Null(result);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task GetTileAsync_ProcessErrorHttp_RegistraYDevuelveNull()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-error-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\"}");
                if (request.RequestUri.AbsoluteUri == "https://sh.dataspace.copernicus.eu/api/v1/process")
                    return JsonResponse(new string('x', 2500), HttpStatusCode.InternalServerError);
                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });

            try
            {
                var result = await CrearService(config, factory)
                    .GetTileAsync(10, 1, 2, "NDVI", "2024-01-15");

                Assert.Null(result);
                Assert.Equal(2, factory.Requests.Count);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task GetTileAsync_SinCredenciales_NoLlamaHttpYDevuelveNull()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-sincred-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            config.ClientId = string.Empty;
            config.ClientSecret = string.Empty;
            var factory = new StubHttpClientFactory((_, _) =>
                throw new InvalidOperationException("No debía llamar a la API"));

            try
            {
                var result = await CrearService(config, factory)
                    .GetTileAsync(10, 1, 2, "NDVI", "2024-01-15");

                Assert.Null(result);
                Assert.Empty(factory.Requests);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task GetTileAsync_IndiceNoSoportado_CapturaErrorYDevuelveNull()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-indice-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\"}");
                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });

            try
            {
                var result = await CrearService(config, factory)
                    .GetTileAsync(10, 1, 2, "ESA", "2024-01-15");

                Assert.Null(result);
                Assert.Single(factory.Requests);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task GetTileAsync_ProcessLanzaExcepcion_CapturaYDevuelveNull()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tiles-throw-" + Guid.NewGuid().ToString("N"));
            var config = CrearConfig(root);
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\"}");
                throw new HttpRequestException("fallo de red");
            });

            try
            {
                var result = await CrearService(config, factory)
                    .GetTileAsync(10, 1, 2, "NDVI", "2024-01-15");

                Assert.Null(result);
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task GetIndicesLoteAsync_SegundaConsulta_UsaCacheEnMemoria()
        {
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = TimeHelper.GetArgentinaTime().AddDays(-2),
                NDVI = 0.5m,
                EsValido = true
            });
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()));

            var primero = await service.GetIndicesLoteAsync(1, 1);
            var segundo = await service.GetIndicesLoteAsync(1, 1);

            Assert.NotNull(primero);
            Assert.Same(primero, segundo);
        }

        [Fact]
        public async Task GetIndicesLoteAsync_SinCampania_IgnoraIndicesMayoresA90Dias()
        {
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = TimeHelper.GetArgentinaTime().AddDays(-120),
                NDVI = 0.5m,
                EsValido = true
            });
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()));

            var result = await service.GetIndicesLoteAsync(1);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetIndicesLoteAsync_ErrorDeRepositorio_DevuelveNull()
        {
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()),
                unitOfWork: new FailingRepositoryUnitOfWork(GetService<IUnitOfWork>(), typeof(IndiceSatelital)));

            var result = await service.GetIndicesLoteAsync(1, 1);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetIndicesCampoAsync_SegundaConsulta_UsaCacheEnMemoria()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = TimeHelper.GetArgentinaTime().AddDays(-1),
                NDVI = 0.4m,
                EsValido = true
            });
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()));

            var primero = await service.GetIndicesCampoAsync(1, 1);
            var segundo = await service.GetIndicesCampoAsync(1, 1);

            Assert.NotNull(primero);
            Assert.Same(primero, segundo);
        }

        [Fact]
        public async Task GetIndicesCampoAsync_SinCampania_IgnoraIndicesMayoresA90Dias()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new IndiceSatelital
            {
                Id = 1,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                FechaCaptura = TimeHelper.GetArgentinaTime().AddDays(-120),
                NDVI = 0.4m,
                EsValido = true
            });
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()));

            var result = await service.GetIndicesCampoAsync(1);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetIndicesCampoAsync_ErrorDeRepositorio_DevuelveNull()
        {
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()),
                unitOfWork: new FailingRepositoryUnitOfWork(GetService<IUnitOfWork>(), typeof(Lote)));

            var result = await service.GetIndicesCampoAsync(1);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetLotesPendientesAsync_SinLicenciaEfectiva_DevuelveListaVacia()
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()),
                userContext: user.Object);

            var result = await service.GetLotesPendientesAsync(5, null);

            Assert.Empty(result);
        }

        [Fact]
        public async Task GetLotesPendientesAsync_ErrorDeRepositorio_DevuelveListaVacia()
        {
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()),
                unitOfWork: new FailingRepositoryUnitOfWork(GetService<IUnitOfWork>(), typeof(LogConsultaSatelital)));

            var result = await service.GetLotesPendientesAsync(5, 1);

            Assert.Empty(result);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_LicenciaEsperadaInvalida_DevuelveNotFound()
        {
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()));

            var result = await service.ActualizarIndicesLoteAsync(1, 0);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_StatsSinPropiedadData_DevuelveCeroYAuditaSinDatos()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\"}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""{"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}""");
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                    return JsonResponse("{\"status\":\"OK\"}");
                throw new InvalidOperationException($"URL inesperada: {url}");
            });

            var result = await CrearService(config, factory)
                .ActualizarIndicesLoteAsync(1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(0, result.Data);
            DbContext.ChangeTracker.Clear();
            var log = await DbContext.Set<LogConsultaSatelital>().SingleAsync();
            Assert.False(log.Exitoso);
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_StatsConItemsSinIntervaloOSinMean_IgnoraInvalidos()
        {
            await SeedLoteConGeometriaAsync();
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));

            const string ndviStats = """
                {
                  "data": [
                    { "foo": "sin interval" },
                    { "interval": { "from": "2024-01-25T00:00:00Z", "to": "2024-01-26T00:00:00Z" }, "outputs": {} },
                    { "interval": { "from": "2024-01-26T00:00:00Z", "to": "2024-01-27T00:00:00Z" },
                      "outputs": { "ndvi": { "bands": { "B0": { "stats": { "mean": 0.42 } } } } } }
                  ],
                  "status": "OK"
                }
                """;
            const string ndwiStats = """
                {
                  "data": [
                    { "interval": { "from": "2024-01-25T00:00:00Z", "to": "2024-01-26T00:00:00Z" }, "outputs": {} },
                    { "interval": { "from": "2024-01-26T00:00:00Z", "to": "2024-01-27T00:00:00Z" },
                      "outputs": { "ndwi": { "bands": { "B0": { "stats": { "mean": 0.12 } } } } } }
                  ],
                  "status": "OK"
                }
                """;

            var factory = new StubHttpClientFactory((request, body) =>
            {
                var url = request.RequestUri!.AbsoluteUri;
                if (url == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\"}");
                if (url == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse("""{"type":"FeatureCollection","features":[{"properties":{"datetime":"2024-01-26T13:56:59Z","eo:cloud_cover":3.85}}]}""");
                if (url == "https://sh.dataspace.copernicus.eu/statistics/v1")
                    return JsonResponse(body.Contains("ndwi", StringComparison.Ordinal) ? ndwiStats : ndviStats);
                throw new InvalidOperationException($"URL inesperada: {url}");
            });

            var result = await CrearService(config, factory)
                .ActualizarIndicesLoteAsync(1, 1, new DateTime(2024, 1, 20), new DateTime(2024, 1, 31));

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data);
            DbContext.ChangeTracker.Clear();
            var indice = await DbContext.Set<IndiceSatelital>().SingleAsync();
            Assert.Equal(0.42m, Math.Round(indice.NDVI!.Value, 2));
            Assert.Equal(0.12m, Math.Round(indice.NDWI!.Value, 2));
        }

        [Fact]
        public async Task ActualizarIndicesLoteAsync_ErrorAlRegistrarLog_NoPropagaElFallo()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdCampania = 1, IdLicencia = 1 });
            var service = CrearService(
                CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N"))),
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()),
                unitOfWork: new FailingRepositoryUnitOfWork(GetService<IUnitOfWork>(), typeof(LogConsultaSatelital)));

            var result = await service.ActualizarIndicesLoteAsync(
                1, 1, new DateTime(2024, 1, 1), new DateTime(2024, 1, 31));

            Assert.False(result.Success);
            Assert.Equal("GEOMETRY_MISSING", result.ErrorCode);
        }

        [Fact]
        public async Task DiscoverBestScenesAsync_FeaturesInvalidasYFechasUnspecifiedLocal_IgnoraYConvierte()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            const string stacResponse = """
                {
                  "type": "FeatureCollection",
                  "features": [
                    {},
                    { "properties": {} },
                    { "properties": { "datetime": "" } },
                    { "properties": { "datetime": "no-es-fecha" } },
                    { "properties": { "datetime": "2024-01-26T13:56:59Z" } },
                    { "properties": { "datetime": "2024-01-31T13:57:01Z", "eo:cloud_cover": 12.5 } }
                  ]
                }
                """;
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == "https://stac.dataspace.copernicus.eu/v1/search")
                    return JsonResponse(stacResponse);
                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });

            var result = await CrearService(config, factory).DiscoverBestScenesAsync(
                """{"type":"Polygon","coordinates":[[[-61.0,-33.5],[-60.9,-33.5],[-60.9,-33.4],[-61.0,-33.4],[-61.0,-33.5]]]}""",
                new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified),
                new DateTime(2024, 1, 31, 23, 59, 59, DateTimeKind.Local),
                80,
                10);

            Assert.Equal(2, result.Count);
            Assert.Equal(12.5m, result[0].CloudCover);
            Assert.Equal(100m, result[1].CloudCover);
        }

        [Fact]
        public async Task HealthCheckAsync_RedLanzaExcepcion_DevuelveFalse()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((_, _) => throw new HttpRequestException("sin red"));

            var result = await CrearService(config, factory).HealthCheckAsync();

            Assert.False(result);
        }

        [Fact]
        public async Task HealthCheckAsync_CacheLanzaExcepcion_DevuelveFalse()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var service = CrearService(
                config,
                new StubHttpClientFactory((_, _) => throw new InvalidOperationException()),
                cache: new ThrowingMemoryCache<SateliteService>());

            var result = await service.HealthCheckAsync();

            Assert.False(result);
        }

        [Fact]
        public async Task HealthCheckAsync_TokenCacheado_NoSolicitaNuevoToken()
        {
            var config = CrearConfig(Path.Combine(Path.GetTempPath(), "agroform-tiles-" + Guid.NewGuid().ToString("N")));
            var factory = new StubHttpClientFactory((request, _) =>
            {
                if (request.RequestUri!.AbsoluteUri == config.AuthUrl)
                    return JsonResponse("{\"access_token\":\"token-test\",\"expires_in\":3600}");
                throw new InvalidOperationException($"URL inesperada: {request.RequestUri}");
            });
            var service = CrearService(config, factory);

            var primero = await service.HealthCheckAsync();
            var segundo = await service.HealthCheckAsync();

            Assert.True(primero);
            Assert.True(segundo);
            Assert.Equal(1, factory.Requests.Count(r => r.Url == config.AuthUrl));
        }

        [Fact]
        public void HelpersPrivados_EvalScriptsYParseo_ValidanRamasBorde()
        {
            var tipo = typeof(SateliteService);
            var getEvalScript = tipo.GetMethod("GetEvalScript", BindingFlags.Static | BindingFlags.NonPublic);
            var getStatsScript = tipo.GetMethod("GetStatisticsEvalScript", BindingFlags.Static | BindingFlags.NonPublic);
            var parsear = tipo.GetMethod("ParseProcessingResponse", BindingFlags.Static | BindingFlags.NonPublic);

            Assert.NotNull(getEvalScript);
            Assert.NotNull(getStatsScript);
            Assert.NotNull(parsear);

            var scriptNoVisual = Assert.IsType<string>(getEvalScript!.Invoke(null, new object[] { "NDVI", false }));
            Assert.Contains("ndvi", scriptNoVisual, StringComparison.Ordinal);

            Assert.Throws<TargetInvocationException>(() =>
                getEvalScript.Invoke(null, new object[] { "X", true }));
            Assert.Throws<TargetInvocationException>(() =>
                getStatsScript!.Invoke(null, new object[] { "X" }));

            var resultados = parsear!.Invoke(null, new object?[] { null, "NDVI" });
            Assert.NotNull(resultados);
        }

        private sealed class FailingRepositoryUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private readonly Type _tipoQueFalla;

            public FailingRepositoryUnitOfWork(IUnitOfWork inner, Type tipoQueFalla)
            {
                _inner = inner;
                _tipoQueFalla = tipoQueFalla;
            }

            public Microsoft.EntityFrameworkCore.DbContext Context => _inner.Context;

            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == _tipoQueFalla)
                    throw new InvalidOperationException("fallo simulado de repositorio");
                return _inner.Repository<T>();
            }

            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private sealed class ThrowingMemoryCache<T> : IMemoryCache
        {
            public ICacheEntry CreateEntry(object key) => throw new InvalidOperationException("cache no disponible");
            public void Dispose() { }
            public bool TryGetValue(object key, out object? value) => throw new InvalidOperationException("cache no disponible");
            public void Remove(object key) { }
        }
    }

    public class SateliteControllerCoberturaFaltanteTests
    {
        private readonly Mock<ISateliteService> _sateliteService = new();
        private readonly Mock<ILoteService> _loteService = new();
        private readonly Mock<ICampoService> _campoService = new();
        private readonly Mock<IApiKeyService> _apiKeyService = new();
        private readonly Mock<IUserContext> _userContext = new();
        private readonly Mock<IPlanLicenciaService> _planLicenciaService = new();
        private readonly TenantScopeAccessor _accessor = new();
        private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());

        public SateliteControllerCoberturaFaltanteTests()
        {
            _apiKeyService
                .Setup(s => s.ValidarAsync(It.IsAny<string?>()))
                .ReturnsAsync(OperationResult<ApiKeyValidadaDto>.Failure("API key inválida.", "API_KEY_INVALID"));
            _userContext.SetupGet(u => u.IdLicencia).Returns(1);
            _planLicenciaService
                .Setup(s => s.PermiteSateliteAsync(It.IsAny<int>()))
                .ReturnsAsync(OperationResult<bool>.SuccessResult(true));
        }

        private static ClaimsPrincipal CrearPrincipalAutenticado(string? rol = null)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "tester"),
                new("Licencia", "1")
            };
            if (rol != null)
                claims.Add(new Claim(ClaimTypes.Role, rol));

            return new ClaimsPrincipal(new ClaimsIdentity(claims, "AgroFormAuth"));
        }

        private SateliteController CrearController(
            ClaimsPrincipal? user = null,
            Mock<IUserContext>? userContext = null,
            Mock<IPlanLicenciaService>? plan = null,
            IMemoryCache? cache = null)
        {
            var controller = new SateliteController(
                _sateliteService.Object,
                _loteService.Object,
                _campoService.Object,
                _accessor,
                new ConfigurationBuilder().Build(),
                cache ?? _cache,
                Mock.Of<ILogger<SateliteController>>(),
                (userContext ?? _userContext).Object,
                (plan ?? _planLicenciaService).Object,
                _apiKeyService.Object);

            var httpContext = new DefaultHttpContext
            {
                User = user ?? CrearPrincipalAutenticado(((int)Roles.Administrador).ToString())
            };
            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            return controller;
        }

        [Fact]
        public async Task ActualizarIndicesLote_SinAutenticar_LanzaUnauthorizedAccessException()
        {
            var controller = CrearController(user: new ClaimsPrincipal(new ClaimsIdentity()));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => controller.ActualizarIndicesLote(5));

            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(It.IsAny<int>()), Times.Never);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Theory]
        [InlineData("no-numerico")]
        [InlineData("999")]
        public async Task ActualizarIndicesLote_RolInvalido_LanzaAccessViolationException(string rolClaim)
        {
            var controller = CrearController(user: CrearPrincipalAutenticado(rolClaim));

            await Assert.ThrowsAsync<AccessViolationException>(() => controller.ActualizarIndicesLote(5));

            _planLicenciaService.Verify(s => s.PermiteSateliteAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task GetIndicesLote_ErrorInesperado_Devuelve500Generico()
        {
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ThrowsAsync(new InvalidOperationException("fallo interno"));

            var result = await CrearController().GetIndicesLote(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<IndicesSatelitalesLoteDto>>(error.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("fallo interno", response.Message ?? string.Empty);
        }

        [Fact]
        public async Task GetIndicesCampo_ErrorInesperado_Devuelve500Generico()
        {
            _campoService
                .Setup(s => s.GetByIdAsync(3))
                .ThrowsAsync(new InvalidOperationException("fallo interno"));

            var result = await CrearController().GetIndicesCampo(3);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<IndicesSatelitalesLoteDto>>(error.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("fallo interno", response.Message ?? string.Empty);
        }

        [Fact]
        public async Task GetLotesPendientes_ErrorInesperado_Devuelve500Generico()
        {
            _sateliteService
                .Setup(s => s.GetLotesPendientesAsync(It.IsAny<int>(), It.IsAny<int?>()))
                .ThrowsAsync(new InvalidOperationException("fallo interno"));

            var result = await CrearController().GetLotesPendientes(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status500InternalServerError, error.StatusCode);
            var response = Assert.IsType<GenericResponse<List<LotePendienteActualizacionDto>>>(error.Value);
            Assert.False(response.Success);
            Assert.DoesNotContain("fallo interno", response.Message ?? string.Empty);
        }

        [Fact]
        public async Task ActualizarIndicesLote_ModelStateOFechasInvalidas_DevuelveBadRequest()
        {
            var conModelStateInvalido = CrearController();
            conModelStateInvalido.ModelState.AddModelError("FechaDesde", "Formato inválido");

            var resultModel = await conModelStateInvalido.ActualizarIndicesLote(5);

            Assert.IsType<BadRequestObjectResult>(resultModel);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);

            var resultFechas = await CrearController().ActualizarIndicesLote(5, new IndicesSatelitalesRequest
            {
                FechaDesde = new DateTime(2026, 2, 1),
                FechaHasta = new DateTime(2026, 1, 1)
            });

            Assert.IsType<BadRequestObjectResult>(resultFechas);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task ActualizarIndicesLote_LicenciaNulaTrasValidarPlan_DevuelvePlanLimit()
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupSequence(u => u.IdLicencia).Returns(1).Returns((int?)null);
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(s => s.PermiteSateliteAsync(1)).ReturnsAsync(OperationResult<bool>.SuccessResult(true));

            var result = await CrearController(userContext: userContext, plan: plan).ActualizarIndicesLote(5);

            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status403Forbidden, error.StatusCode);
            _loteService.Verify(s => s.GetByIdAsync(It.IsAny<int>()), Times.Never);
        }

        [Fact]
        public async Task ActualizarIndicesLote_SegundaSolicitudEnRango_Devuelve429()
        {
            _loteService
                .Setup(s => s.GetByIdAsync(5))
                .ReturnsAsync(OperationResult<Lote>.SuccessResult(new Lote { Id = 5, IdLicencia = 1 }));
            _sateliteService
                .Setup(s => s.ActualizarIndicesLoteAsync(5, 1, null, null))
                .ReturnsAsync(OperationResult<int>.SuccessResult(0));
            var controller = CrearController();

            var primera = await controller.ActualizarIndicesLote(5);
            var segunda = await controller.ActualizarIndicesLote(5);

            var ok = Assert.IsType<OkObjectResult>(primera);
            var jsonOk = JsonSerializer.Serialize(ok.Value);
            Assert.Contains("\"success\":true", jsonOk);
            Assert.Contains("\"registrosInsertados\":0", jsonOk);
            Assert.Contains("0 registros insertados", jsonOk);
            var limitada = Assert.IsType<ObjectResult>(segunda);
            Assert.Equal(StatusCodes.Status429TooManyRequests, limitada.StatusCode);
            var jsonLimitada = JsonSerializer.Serialize(limitada.Value);
            Assert.Contains("\"success\":false", jsonLimitada);
            Assert.Contains("en curso o solicitada recientemente", jsonLimitada);
            _loteService.Verify(s => s.GetByIdAsync(5), Times.Exactly(2));
            _sateliteService.Verify(s => s.ActualizarIndicesLoteAsync(5, 1, null, null), Times.Once);
        }
    }

    public class TileCacheQuotaCoberturaFaltanteTests
    {
        [Fact]
        public async Task TryWrite_ArchivoDestinoBloqueado_DevuelveFalseYNoLanza()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tile-lock-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var destino = Path.Combine(root, "tile.png");
            await File.WriteAllBytesAsync(destino, new byte[] { 9, 9, 9 });

            try
            {
                using (var stream = new FileStream(destino, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var ok = await TileCacheQuota.TryWriteFileAsync(
                        root, destino, new byte[] { 1, 2 }, 7, 1024, 10,
                        Mock.Of<ILogger>(), DateTime.UtcNow);

                    Assert.False(ok);
                }

                Assert.True(File.Exists(destino));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task TryWrite_MaximoDeArchivosConArchivoBloqueado_NoPuedeLiberarCuota()
        {
            var root = Path.Combine(Path.GetTempPath(), "agroform-tile-cuota-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var existente = Path.Combine(root, "existente.png");
            await File.WriteAllBytesAsync(existente, new byte[] { 9, 9, 9 });

            try
            {
                using (var stream = new FileStream(existente, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    var ok = await TileCacheQuota.TryWriteFileAsync(
                        root, Path.Combine(root, "nuevo.png"), new byte[] { 1, 2 }, 7, 1024, 1,
                        Mock.Of<ILogger>(), DateTime.UtcNow);

                    Assert.False(ok);
                }
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
