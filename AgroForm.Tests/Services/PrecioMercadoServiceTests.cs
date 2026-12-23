using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PrecioMercadoServiceTests : ServiceTestBase
    {
        private readonly Mock<IGranosArClient> _client = new();

        private PrecioMercadoService Crear(
            Dictionary<string, string?>? config = null,
            IMemoryCache? cache = null,
            IConfiguration? configuration = null)
        {
            var cfg = configuration ?? new ConfigurationBuilder()
                .AddInMemoryCollection(config ?? new Dictionary<string, string?>())
                .Build();

            return new PrecioMercadoService(
                GetService<IUnitOfWork>(),
                NullLogger<PrecioMercadoService>.Instance,
                _client.Object,
                cache ?? GetService<IMemoryCache>(),
                cfg,
                TenantAccessor);
        }

        private static GranosArPizarraDto Pizarra(
            DateOnly fecha = default,
            decimal? tipoCambio = 1619m,
            string? fuentePrecios = "BCR",
            params (string Cultivo, decimal Ars, decimal Usd, decimal Variacion)[] granos)
        {
            if (fecha == default) fecha = new DateOnly(2026, 12, 22);
            if (granos.Length == 0)
                granos = new[] { ("soja", 577000m, 356.39m, -0.52m), ("maiz", 291400m, 179.99m, -0.55m) };

            return new GranosArPizarraDto
            {
                Fecha = fecha,
                TipoCambioBnaDivisas = tipoCambio,
                FuentePrecios = fuentePrecios,
                Granos = granos.ToDictionary(
                    g => g.Cultivo,
                    g => new GranosArGranoDto { ArsTn = g.Ars, UsdTn = g.Usd, VariacionPct = g.Variacion })
            };
        }

        [Fact]
        public async Task Pizarra_ApiExitosaGuardaCacheYReutilizaHastaForzar()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(Pizarra()));
            var service = Crear();

            var r1 = await service.ObtenerPizarraAsync();

            Assert.True(r1.Success);
            Assert.False(r1.Data!.Desactualizado);
            Assert.Equal(new DateOnly(2026, 12, 22), r1.Data.Fecha);
            Assert.Equal(1619m, r1.Data.TipoCambioBnaDivisas);
            Assert.Equal("BCR", r1.Data.FuentePrecios);
            Assert.Equal("granos.ar", r1.Data.Fuente);
            Assert.Contains("granos.ar", r1.Data.Atribucion);
            Assert.Contains("22/12/2026", r1.Data.Atribucion);
            Assert.NotNull(r1.Data.FetchedAt);
            Assert.Equal(2, r1.Data.Granos.Count);
            Assert.Equal(577000m, r1.Data.Granos["soja"].ArsTn);
            Assert.Equal(356.39m, r1.Data.Granos["soja"].UsdTn);
            Assert.Equal(-0.52m, r1.Data.Granos["soja"].VariacionPct);

            var filas = await DbContext.Set<PrecioMercadoGrano>().AsNoTracking().ToListAsync();
            Assert.Equal(2, filas.Count);
            Assert.All(filas, f =>
            {
                Assert.Equal(PrecioMercadoService.PlazaPorDefecto, f.Plaza);
                Assert.Equal(PrecioMercadoService.FuenteGranosAr, f.Fuente);
                Assert.Equal(1619m, f.TipoCambio);
                Assert.Equal("BCR", f.FuentePrecios);
                Assert.NotNull(f.PayloadJson);
                Assert.Equal(f.PrecioARS, f.PayloadJson!.Contains("ars_tn") ? f.PrecioARS : null);
            });

            var r2 = await service.ObtenerPizarraAsync();
            Assert.True(r2.Success);
            Assert.False(r2.Data!.Desactualizado);
            Assert.Equal(new DateOnly(2026, 12, 22), r2.Data.Fecha);
            Assert.Equal(1619m, r2.Data.TipoCambioBnaDivisas);
            Assert.Equal("BCR", r2.Data.FuentePrecios);
            Assert.Equal(2, r2.Data.Granos.Count);
            _client.Verify(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()), Times.Once);

            // Forzar con la misma fecha actualiza las filas existentes (no duplica).
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(
                    Pizarra(tipoCambio: 1650m, granos: new[] { ("soja", 580000m, 351.51m, 0.5m) })));
            var r3 = await service.ActualizarAsync();
            Assert.True(r3.Success);
            Assert.Equal(1650m, r3.Data!.TipoCambioBnaDivisas);
            Assert.Single(r3.Data.Granos);
            var filasTrasForzar = await DbContext.Set<PrecioMercadoGrano>().AsNoTracking().ToListAsync();
            Assert.Equal(2, filasTrasForzar.Count);
            Assert.Equal(580000m, filasTrasForzar.Single(f => f.Cultivo == "soja").PrecioARS);

            // Nueva fecha inserta nuevas filas y la caché vigente usa la fecha nueva.
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(
                    Pizarra(new DateOnly(2026, 12, 23), 1660m, "BCR2")));
            var r4 = await service.ObtenerPizarraAsync(forzarActualizacion: true);
            Assert.True(r4.Success);
            Assert.Equal(new DateOnly(2026, 12, 23), r4.Data!.Fecha);
            var filasNuevas = await DbContext.Set<PrecioMercadoGrano>().AsNoTracking().ToListAsync();
            Assert.Equal(4, filasNuevas.Count);

            var r5 = await service.ObtenerPizarraAsync();
            Assert.Equal(new DateOnly(2026, 12, 23), r5.Data!.Fecha);
            Assert.Equal(1660m, r5.Data.TipoCambioBnaDivisas);
            Assert.Equal("BCR2", r5.Data.FuentePrecios);
            _client.Verify(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()), Times.Exactly(3));
        }

        [Fact]
        public async Task Pizarra_ApiFallidaUsaCacheDesactualizadaODevuelveError()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(Pizarra()));
            var service = Crear();
            Assert.True((await service.ObtenerPizarraAsync()).Success);

            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.Failure("Caída granos.ar", "RATE_LIMIT"));
            var fallback = await service.ObtenerPizarraAsync(forzarActualizacion: true);
            Assert.True(fallback.Success);
            Assert.True(fallback.Data!.Desactualizado);
            Assert.Equal("Caída granos.ar", fallback.Data.MensajeError);
            Assert.Equal(new DateOnly(2026, 12, 22), fallback.Data.Fecha);
            Assert.Equal(2, fallback.Data.Granos.Count);

            // Sin caché devuelve el error de la API; si no trae código usa GRANOS_AR_ERROR.
            await ClearDatabaseAsync();
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.Failure("Sin datos", ""));
            var error = await service.ObtenerPizarraAsync();
            Assert.False(error.Success);
            Assert.Equal("Sin datos", error.ErrorMessage);
            Assert.Equal(PrecioMercadoService.CodigoError, error.ErrorCode);

            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.Failure("Rate limit", "RATE_LIMIT"));
            var error2 = await service.ObtenerPizarraAsync();
            Assert.Equal("RATE_LIMIT", error2.ErrorCode);
        }

        [Fact]
        public async Task Pizarra_DeshabilitadaUsaCacheODevuelveErrorControlado()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(Pizarra()));
            Assert.True((await Crear().ObtenerPizarraAsync()).Success);

            var deshabilitado = Crear(new Dictionary<string, string?> { ["GranosAr:Habilitado"] = "false" });
            var conCache = await deshabilitado.ObtenerPizarraAsync();
            Assert.True(conCache.Success);
            Assert.True(conCache.Data!.Desactualizado);
            Assert.Equal("La integración con granos.ar está deshabilitada.", conCache.Data.MensajeError);
            _client.Verify(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()), Times.Once);

            await ClearDatabaseAsync();
            var sinCache = await deshabilitado.ObtenerPizarraAsync();
            Assert.False(sinCache.Success);
            Assert.Equal(PrecioMercadoService.CodigoDeshabilitado, sinCache.ErrorCode);
            Assert.Contains("deshabilitada", sinCache.ErrorMessage);
        }

        [Fact]
        public async Task Pizarra_ErroresDeCacheNoRompenLaRespuestaDeLaApi()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(Pizarra()));
            var service = Crear();
            DbContext.Dispose();

            var r = await service.ObtenerPizarraAsync(forzarActualizacion: true);
            Assert.True(r.Success);
            Assert.False(r.Data!.Desactualizado);

            var conErrorDb = await service.ObtenerPizarraAsync();
            Assert.False(conErrorDb.Success);
            Assert.Equal("DATABASE_ERROR", conErrorDb.ErrorCode);
        }

        [Fact]
        public async Task Historico_ValidaDiasCacheaFiltraYUsaFallback()
        {
            var serie = new List<GranosArHistoricoDto>
            {
                new()
                {
                    Fecha = new DateOnly(2026, 12, 21),
                    PreciosArsTn = new Dictionary<string, decimal?> { ["soja"] = 580000m, ["maiz"] = 293000m }
                },
                new()
                {
                    Fecha = new DateOnly(2026, 12, 22),
                    PreciosArsTn = new Dictionary<string, decimal?> { ["soja"] = 577000m, ["maiz"] = null, ["trigo"] = 331895m }
                }
            };
            _client.Setup(c => c.ObtenerHistoricoAsync(2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<GranosArHistoricoDto>>.SuccessResult(serie));
            var service = Crear();

            var invalido0 = await service.ObtenerHistoricoAsync(0);
            Assert.Equal("VALIDATION_ERROR", invalido0.ErrorCode);
            var invalido366 = await service.ObtenerHistoricoAsync(366);
            Assert.Equal("VALIDATION_ERROR", invalido366.ErrorCode);

            var r1 = await service.ObtenerHistoricoAsync(2);
            Assert.True(r1.Success);
            Assert.Equal(2, r1.Data!.Serie.Count);
            Assert.Null(r1.Data.Cultivo);
            Assert.Equal(2, r1.Data.Dias);
            Assert.False(r1.Data.Desactualizado);
            Assert.Contains("granos.ar", r1.Data.Atribucion);
            Assert.Contains("soja", r1.Data.Serie[0].PreciosArsTn.Keys);
            Assert.Contains("trigo", r1.Data.Serie[1].PreciosArsTn.Keys);

            // Caché en memoria: no vuelve a llamar a la API.
            var r2 = await service.ObtenerHistoricoAsync(2);
            Assert.True(r2.Success);
            _client.Verify(c => c.ObtenerHistoricoAsync(2, It.IsAny<CancellationToken>()), Times.Once);

            var filtrado = await service.ObtenerHistoricoAsync(2, "Maíz");
            Assert.True(filtrado.Success);
            Assert.Equal("maiz", filtrado.Data!.Cultivo);
            Assert.Equal(2, filtrado.Data.Serie.Count);
            Assert.Equal(new[] { "maiz" }, filtrado.Data.Serie[0].PreciosArsTn.Keys);
            Assert.Null(filtrado.Data.Serie[1].PreciosArsTn["maiz"]);

            var inexistente = await service.ObtenerHistoricoAsync(2, "cebada");
            Assert.True(inexistente.Success);
            Assert.Empty(inexistente.Data!.Serie);

            // Fallo con caché vencida: devuelve último dato marcado desactualizado.
            _client.Setup(c => c.ObtenerHistoricoAsync(2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<GranosArHistoricoDto>>.Failure("Error temporal", "TIMEOUT"));
            var fallback = await service.ObtenerHistoricoAsync(2, forzarActualizacion: true);
            Assert.True(fallback.Success);
            Assert.True(fallback.Data!.Desactualizado);
            Assert.Equal("Error temporal", fallback.Data.MensajeError);
            Assert.Equal(2, fallback.Data.Serie.Count);

            // Sin caché devuelve error; sin código usa GRANOS_AR_ERROR.
            await ClearDatabaseAsync();
            var serviceSinCache = Crear();
            _client.Setup(c => c.ObtenerHistoricoAsync(3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<GranosArHistoricoDto>>.Failure("Sin datos", ""));
            var error = await serviceSinCache.ObtenerHistoricoAsync(3);
            Assert.False(error.Success);
            Assert.Equal(PrecioMercadoService.CodigoError, error.ErrorCode);
        }

        [Fact]
        public async Task Historico_DeshabilitadoYErroresInesperados()
        {
            var serie = new List<GranosArHistoricoDto>
            {
                new() { Fecha = new DateOnly(2026, 12, 22), PreciosArsTn = new() { ["soja"] = 577000m } }
            };
            _client.Setup(c => c.ObtenerHistoricoAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<GranosArHistoricoDto>>.SuccessResult(serie));
            var habilitado = Crear();
            Assert.True((await habilitado.ObtenerHistoricoAsync(1)).Success);

            var deshabilitado = Crear(new Dictionary<string, string?> { ["GranosAr:Habilitado"] = "false" });
            var conCache = await deshabilitado.ObtenerHistoricoAsync(1);
            Assert.True(conCache.Success);
            Assert.True(conCache.Data!.Desactualizado);
            Assert.Equal("La integración con granos.ar está deshabilitada.", conCache.Data.MensajeError);

            var sinCache = await deshabilitado.ObtenerHistoricoAsync(4);
            Assert.False(sinCache.Success);
            Assert.Equal(PrecioMercadoService.CodigoDeshabilitado, sinCache.ErrorCode);

            var configRota = new Mock<IConfiguration>();
            configRota.Setup(c => c[It.IsAny<string>()]).Throws(new InvalidOperationException("config"));
            var roto = Crear(configuration: configRota.Object);
            var error = await roto.ObtenerHistoricoAsync(1);
            Assert.False(error.Success);
            Assert.Equal("DATABASE_ERROR", error.ErrorCode);
        }

        [Fact]
        public async Task Dolar_ExitoCacheFallbackDeshabilitadoYError()
        {
            var dolar = new GranosArDolarDto
            {
                OficialVenta = 1655m,
                OficialCompra = 1605m,
                BlueVenta = 1705m,
                BnaDivisasMayorista = 1619m,
                BrechaPct = 3.02m
            };
            _client.Setup(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.SuccessResult(dolar));
            var service = Crear();

            var r1 = await service.ObtenerDolarAsync();
            Assert.True(r1.Success);
            Assert.Equal(1655m, r1.Data!.OficialVenta);
            Assert.Equal(1605m, r1.Data.OficialCompra);
            Assert.Equal(1705m, r1.Data.BlueVenta);
            Assert.Equal(1619m, r1.Data.BnaDivisasMayorista);
            Assert.Equal(3.02m, r1.Data.BrechaPct);
            Assert.Equal("granos.ar", r1.Data.Fuente);
            Assert.False(r1.Data.Desactualizado);
            Assert.Contains("granos.ar", r1.Data.Atribucion);

            var r2 = await service.ObtenerDolarAsync();
            Assert.True(r2.Success);
            _client.Verify(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()), Times.Once);

            _client.Setup(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.Failure("Sin conexión", "TIMEOUT"));
            var fallback = await service.ObtenerDolarAsync(forzarActualizacion: true);
            Assert.True(fallback.Success);
            Assert.True(fallback.Data!.Desactualizado);
            Assert.Equal("Sin conexión", fallback.Data.MensajeError);
            Assert.Equal(1655m, fallback.Data.OficialVenta);

            var deshabilitado = Crear(new Dictionary<string, string?> { ["GranosAr:Habilitado"] = "false" });
            var deshabilitadoConCache = await deshabilitado.ObtenerDolarAsync();
            Assert.True(deshabilitadoConCache.Success);
            Assert.True(deshabilitadoConCache.Data!.Desactualizado);

            var cacheVacia = new MemoryCache(new MemoryCacheOptions());
            var sinCache = Crear(new Dictionary<string, string?> { ["GranosAr:Habilitado"] = "false" }, cacheVacia);
            var errorDeshabilitado = await sinCache.ObtenerDolarAsync();
            Assert.Equal(PrecioMercadoService.CodigoDeshabilitado, errorDeshabilitado.ErrorCode);

            var serviceSinCache = Crear(new Dictionary<string, string?>(), cacheVacia);
            _client.Setup(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.Failure("Error", ""));
            var error = await serviceSinCache.ObtenerDolarAsync();
            Assert.Equal(PrecioMercadoService.CodigoError, error.ErrorCode);

            var configRota = new Mock<IConfiguration>();
            configRota.Setup(c => c[It.IsAny<string>()]).Throws(new InvalidOperationException("config"));
            var roto = Crear(configuration: configRota.Object);
            var errorInesperado = await roto.ObtenerDolarAsync();
            Assert.Equal("DATABASE_ERROR", errorInesperado.ErrorCode);
        }

        [Fact]
        public async Task FasTeorico_ExitoConYSinFechaFallbackYDeshabilitado()
        {
            var fas = new GranosArFasTeoricoDto
            {
                Fecha = new DateOnly(2026, 12, 22),
                Fuente = "MAGyP",
                Granos = new Dictionary<string, GranosArFasGranoDto>
                {
                    ["soja"] = new() { FobUsd = 478m, FasArs = 572009m, FobVar = "baja", FasVar = "baja" }
                }
            };
            _client.Setup(c => c.ObtenerFasTeoricoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.SuccessResult(fas));
            var service = Crear();

            var r1 = await service.ObtenerFasTeoricoAsync();
            Assert.True(r1.Success);
            Assert.Equal(new DateOnly(2026, 12, 22), r1.Data!.Fecha);
            Assert.Equal("MAGyP", r1.Data.Fuente);
            Assert.Equal(478m, r1.Data.Granos["soja"].FobUsd);
            Assert.Equal(572009m, r1.Data.Granos["soja"].FasArs);
            Assert.Equal("baja", r1.Data.Granos["soja"].FobVar);
            Assert.Equal("baja", r1.Data.Granos["soja"].FasVar);
            Assert.Contains("22/12/2026", r1.Data.Atribucion);

            // Caché: no llama de nuevo a la API.
            var r2 = await service.ObtenerFasTeoricoAsync();
            Assert.True(r2.Success);
            _client.Verify(c => c.ObtenerFasTeoricoAsync(It.IsAny<CancellationToken>()), Times.Once);

            // Sin fecha en la respuesta: la atribución usa la fecha de obtención.
            var sinFecha = new GranosArFasTeoricoDto
            {
                Fecha = null,
                Fuente = null,
                Granos = new Dictionary<string, GranosArFasGranoDto>()
            };
            _client.Setup(c => c.ObtenerFasTeoricoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.SuccessResult(sinFecha));
            var r3 = await service.ObtenerFasTeoricoAsync(forzarActualizacion: true);
            Assert.True(r3.Success);
            Assert.Null(r3.Data!.Fecha);
            Assert.Empty(r3.Data.Granos);
            Assert.Contains("Fecha del dato:", r3.Data.Atribucion);

            _client.Setup(c => c.ObtenerFasTeoricoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.Failure("Error FAS", "GRANOS_AR_ERROR"));
            var fallback = await service.ObtenerFasTeoricoAsync(forzarActualizacion: true);
            Assert.True(fallback.Success);
            Assert.True(fallback.Data!.Desactualizado);
            Assert.Equal("Error FAS", fallback.Data.MensajeError);

            var deshabilitado = Crear(new Dictionary<string, string?> { ["GranosAr:Habilitado"] = "false" });
            var conCache = await deshabilitado.ObtenerFasTeoricoAsync();
            Assert.True(conCache.Success);
            Assert.True(conCache.Data!.Desactualizado);

            var cacheVacia = new MemoryCache(new MemoryCacheOptions());
            var sinCache = Crear(new Dictionary<string, string?> { ["GranosAr:Habilitado"] = "false" }, cacheVacia);
            var errorDeshabilitado = await sinCache.ObtenerFasTeoricoAsync();
            Assert.Equal(PrecioMercadoService.CodigoDeshabilitado, errorDeshabilitado.ErrorCode);

            var serviceSinCache = Crear(new Dictionary<string, string?>(), cacheVacia);
            _client.Setup(c => c.ObtenerFasTeoricoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.Failure("Error", ""));
            var error = await serviceSinCache.ObtenerFasTeoricoAsync();
            Assert.Equal(PrecioMercadoService.CodigoError, error.ErrorCode);

            var configRota = new Mock<IConfiguration>();
            configRota.Setup(c => c[It.IsAny<string>()]).Throws(new InvalidOperationException("config"));
            var roto = Crear(configuration: configRota.Object);
            var errorInesperado = await roto.ObtenerFasTeoricoAsync();
            Assert.Equal("DATABASE_ERROR", errorInesperado.ErrorCode);
        }

        [Fact]
        public async Task Referencia_ValidaCultivoYDevuelvePrecioDePizarra()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(Pizarra()));
            var service = Crear();

            var vacio = await service.ObtenerReferenciaAsync(" ");
            Assert.False(vacio.Success);
            Assert.Equal("VALIDATION_ERROR", vacio.ErrorCode);

            var soja = await service.ObtenerReferenciaAsync("Soja");
            Assert.True(soja.Success);
            Assert.Equal("soja", soja.Data!.Cultivo);
            Assert.Equal("Soja", soja.Data.Nombre);
            Assert.Equal(577000m, soja.Data.PrecioArsTn);
            Assert.Equal(356.39m, soja.Data.PrecioUsdTn);
            Assert.Equal(-0.52m, soja.Data.VariacionPct);

            var maiz = await service.ObtenerReferenciaAsync("maíz");
            Assert.True(maiz.Success);
            Assert.Equal("Maíz", maiz.Data!.Nombre);

            var faltante = await service.ObtenerReferenciaAsync("cebada");
            Assert.False(faltante.Success);
            Assert.Equal("NOT_FOUND", faltante.ErrorCode);

            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.Failure("Caído", "TIMEOUT"));
            var conCacheVencida = await Crear().ObtenerReferenciaAsync("trigo");
            Assert.False(conCacheVencida.Success);
            Assert.Equal("NOT_FOUND", conCacheVencida.ErrorCode);
        }

        [Fact]
        public async Task Referencia_PropagaErrorDePizarraSinCache()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.Failure("Caído", "TIMEOUT"));
            var service = Crear();

            var r = await service.ObtenerReferenciaAsync("soja");
            Assert.False(r.Success);
            Assert.Equal("TIMEOUT", r.ErrorCode);
        }

        [Fact]
        public async Task ConfiguracionInvalidaUsaValoresPorDefecto()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(Pizarra()));
            var service = Crear(new Dictionary<string, string?>
            {
                ["GranosAr:Habilitado"] = "no-es-bool",
                ["GranosAr:CacheMinutos"] = "abc",
                ["GranosAr:CacheHistoricoMinutos"] = "999999"
            });

            var r1 = await service.ObtenerPizarraAsync();
            var r2 = await service.ObtenerPizarraAsync();
            Assert.True(r1.Success);
            Assert.True(r2.Success);
            _client.Verify(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Pizarra_SinFechaTipoCambioNiFuente_CacheaYUsaFechaDeHoy()
        {
            _client.Setup(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArPizarraDto>.SuccessResult(new GranosArPizarraDto
                {
                    Fecha = null,
                    TipoCambioBnaDivisas = null,
                    FuentePrecios = null,
                    Granos = new Dictionary<string, GranosArGranoDto>
                    {
                        ["soja"] = new() { ArsTn = 1m, UsdTn = 2m, VariacionPct = 3m }
                    }
                }));
            var service = Crear();

            var r1 = await service.ObtenerPizarraAsync();
            Assert.True(r1.Success);
            Assert.Null(r1.Data!.Fecha);
            Assert.Null(r1.Data.TipoCambioBnaDivisas);
            Assert.Contains(TimeHelper.GetArgentinaTime().ToString("dd/MM/yyyy"), r1.Data.Atribucion);

            var r2 = await service.ObtenerPizarraAsync();
            Assert.True(r2.Success);
            Assert.Equal(DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()), r2.Data!.Fecha);
            Assert.Null(r2.Data.TipoCambioBnaDivisas);
            Assert.Null(r2.Data.FuentePrecios);
            _client.Verify(c => c.ObtenerPizarraAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ConfiguracionValidaDeCacheYApiConDataNula()
        {
            _client.Setup(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.SuccessResult(new GranosArDolarDto { OficialVenta = 100m }));
            var service = Crear(new Dictionary<string, string?>
            {
                ["GranosAr:CacheMinutos"] = "5",
                ["GranosAr:CacheHistoricoMinutos"] = "60"
            });
            Assert.True((await service.ObtenerDolarAsync()).Success);
            Assert.True((await service.ObtenerDolarAsync()).Success);
            _client.Verify(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()), Times.Once);

            var limites = Crear(new Dictionary<string, string?>
            {
                ["GranosAr:CacheMinutos"] = "0",
                ["GranosAr:CacheHistoricoMinutos"] = "999999"
            });
            Assert.True((await limites.ObtenerDolarAsync(forzarActualizacion: true)).Success);

            var cacheVacia = new MemoryCache(new MemoryCacheOptions());
            _client.Setup(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.SuccessResult(null!));
            var nulo = Crear(new Dictionary<string, string?>(), cacheVacia);
            var r = await nulo.ObtenerDolarAsync();
            Assert.False(r.Success);
            Assert.Equal(PrecioMercadoService.CodigoError, r.ErrorCode);
        }

        [Fact]
        public async Task ErroresSinCacheConCodigoDeApiPreservanCodigo()
        {
            var cacheVacia = new MemoryCache(new MemoryCacheOptions());
            _client.Setup(c => c.ObtenerHistoricoAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<List<GranosArHistoricoDto>>.Failure("Rate", "RATE_LIMIT"));
            _client.Setup(c => c.ObtenerDolarAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArDolarDto>.Failure("Timeout", "TIMEOUT"));
            _client.Setup(c => c.ObtenerFasTeoricoAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<GranosArFasTeoricoDto>.Failure("Caído", "GRANOS_AR_ERROR"));
            var service = Crear(new Dictionary<string, string?>(), cacheVacia);

            Assert.Equal("RATE_LIMIT", (await service.ObtenerHistoricoAsync(1)).ErrorCode);
            Assert.Equal("TIMEOUT", (await service.ObtenerDolarAsync()).ErrorCode);
            Assert.Equal("GRANOS_AR_ERROR", (await service.ObtenerFasTeoricoAsync()).ErrorCode);
        }

        [Fact]
        public void NormalizarYNombreCultivo_CubrenTodosLosCasos()
        {
            Assert.Equal(string.Empty, PrecioMercadoService.NormalizarCultivo(null));
            Assert.Equal(string.Empty, PrecioMercadoService.NormalizarCultivo("   "));
            Assert.Equal("maiz", PrecioMercadoService.NormalizarCultivo(" Maíz "));
            Assert.Equal("Soja", PrecioMercadoService.NombreCultivo("soja"));
            Assert.Equal("Maíz", PrecioMercadoService.NombreCultivo("MAIZ"));
            Assert.Equal("Trigo", PrecioMercadoService.NombreCultivo("trigo"));
            Assert.Equal("Sorgo", PrecioMercadoService.NombreCultivo("sorgo"));
            Assert.Equal("Girasol", PrecioMercadoService.NombreCultivo("girasol"));
            Assert.Equal("Cebada", PrecioMercadoService.NombreCultivo("cebada"));
            Assert.Equal(string.Empty, PrecioMercadoService.NombreCultivo(""));
        }
    }
}
