using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Satelital;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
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
    }
}
