using System.Net;
using System.Text;
using AgroForm.Business.Externos.GranosAr;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class GranosArClientTests
    {
        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public List<string> Requests { get; } = new();

            public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add(request.RequestUri!.ToString());
                return Task.FromResult(_responder(request));
            }
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK)
            => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private static GranosArClient Crear(FakeHandler handler, string? baseUrl = null)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["GranosAr:BaseUrl"] = baseUrl ?? "https://granos.test/api/v1"
                })
                .Build();
            var http = new HttpClient(handler);
            return new GranosArClient(http, config, NullLogger<GranosArClient>.Instance);
        }

        [Fact]
        public async Task ObtenerPizarra_ParseaDataYEnvolturaRoot()
        {
            var handler = new FakeHandler(_ => Json("""
            {"meta":{"fuente":"granos.ar"},"data":{"fecha":"2026-12-22","tipo_cambio_bna_divisas":1619,"fuente_precios":"BCR","granos":{"soja":{"ars_tn":577000,"usd_tn":356.39,"variacion_pct_vs_rueda_anterior":-0.52},"maiz":{"ars_tn":291400,"usd_tn":179.99}}}}
            """));
            var client = Crear(handler);

            var result = await client.ObtenerPizarraAsync();

            Assert.True(result.Success);
            Assert.Equal(new DateOnly(2026, 12, 22), result.Data!.Fecha);
            Assert.Equal(1619, result.Data.TipoCambioBnaDivisas);
            Assert.Equal("BCR", result.Data.FuentePrecios);
            Assert.Equal(577000, result.Data.Granos["soja"].ArsTn);
            Assert.Equal(356.39m, result.Data.Granos["soja"].UsdTn);
            Assert.Equal(-0.52m, result.Data.Granos["soja"].VariacionPct);
            Assert.EndsWith("/pizarra", handler.Requests[0]);
        }

        [Fact]
        public async Task ObtenerPizarra_SinDataUsaRootYIgnoraGranosInvalidos()
        {
            var handler = new FakeHandler(_ => Json("""
            {"fecha":"2026-12-22","granos":{"soja":{"ars_tn":"577000","usd_tn":null},"malo":123}}
            """));
            var client = Crear(handler);

            var result = await client.ObtenerPizarraAsync();

            Assert.True(result.Success);
            Assert.Equal(577000, result.Data!.Granos["soja"].ArsTn);
            Assert.Null(result.Data.Granos["soja"].UsdTn);
            Assert.False(result.Data.Granos.ContainsKey("malo"));
        }

        [Fact]
        public async Task ObtenerPizarra_DataInvalidaOJsonInvalidoDevuelveError()
        {
            var sinData = Crear(new FakeHandler(_ => Json("{\"data\":[]}")));
            var r1 = await sinData.ObtenerPizarraAsync();
            Assert.False(r1.Success);
            Assert.Equal("GRANOS_AR_ERROR", r1.ErrorCode);

            var vacio = Crear(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") }));
            var r2 = await vacio.ObtenerPizarraAsync();
            Assert.False(r2.Success);

            var jsonMalo = Crear(new FakeHandler(_ => Json("{no-json")));
            var r3 = await jsonMalo.ObtenerPizarraAsync();
            Assert.False(r3.Success);
            Assert.Equal("GRANOS_AR_ERROR", r3.ErrorCode);

            var http = Crear(new FakeHandler(_ => Json("{}", HttpStatusCode.TooManyRequests)));
            var r4 = await http.ObtenerPizarraAsync();
            Assert.False(r4.Success);
            Assert.Equal("RATE_LIMIT", r4.ErrorCode);
        }

        [Fact]
        public async Task ObtenerHistorico_ParseaSerieYValidaDias()
        {
            var handler = new FakeHandler(_ => Json("""
            {"data":{"serie":[{"fecha":"2026-12-21","soja":580000,"trigo":328650,"invalido":"x"},{"fecha":"bad","soja":1},{"fecha":"2026-12-22","soja":577000}]}}
            """));
            var client = Crear(handler);

            var result = await client.ObtenerHistoricoAsync(2);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.Count);
            Assert.Equal(new DateOnly(2026, 12, 21), result.Data[0].Fecha);
            Assert.Equal(580000, result.Data[0].PreciosArsTn["soja"]);
            Assert.Null(result.Data[0].PreciosArsTn["invalido"]);
            Assert.EndsWith("/pizarra/historico?dias=2", handler.Requests[0]);

            Assert.Equal("VALIDATION_ERROR", (await client.ObtenerHistoricoAsync(0)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await client.ObtenerHistoricoAsync(366)).ErrorCode);
        }

        [Fact]
        public async Task ObtenerHistorico_RespuestaInvalidaOErrorDevuelveError()
        {
            var sinSerie = Crear(new FakeHandler(_ => Json("{\"data\":{}}")));
            Assert.False((await sinSerie.ObtenerHistoricoAsync()).Success);

            var vacio = Crear(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") }));
            Assert.False((await vacio.ObtenerHistoricoAsync()).Success);

            var error = Crear(new FakeHandler(_ => Json("{}", HttpStatusCode.InternalServerError)));
            var r = await error.ObtenerHistoricoAsync();
            Assert.False(r.Success);
            Assert.Equal("GRANOS_AR_ERROR", r.ErrorCode);
        }

        [Fact]
        public async Task ObtenerDolarYFas_ParseanCorrectamenteYManejanErrores()
        {
            var handler = new FakeHandler(req =>
            {
                var path = req.RequestUri!.AbsolutePath;
                if (path.EndsWith("/dolar"))
                    return Json("{\"data\":{\"oficial_venta\":1655,\"oficial_compra\":1605,\"blue_venta\":1705,\"bna_divisas_mayorista\":1619,\"brecha_pct\":3.02}}");
                return Json("{\"data\":{\"fecha\":\"2026-12-22\",\"fuente\":\"MAGyP\",\"granos\":{\"soja\":{\"fob_usd\":478,\"fas_ars\":572009,\"fob_var\":\"baja\",\"fas_var\":\"baja\"},\"malo\":1}}}");
            });
            var client = Crear(handler);

            var dolar = await client.ObtenerDolarAsync();
            Assert.True(dolar.Success);
            Assert.Equal(1655, dolar.Data!.OficialVenta);
            Assert.Equal(3.02m, dolar.Data.BrechaPct);

            var fas = await client.ObtenerFasTeoricoAsync();
            Assert.True(fas.Success);
            Assert.Equal("MAGyP", fas.Data!.Fuente);
            Assert.Equal(572009, fas.Data.Granos["soja"].FasArs);
            Assert.Equal("baja", fas.Data.Granos["soja"].FasVar);
            Assert.False(fas.Data.Granos.ContainsKey("malo"));
        }

        [Fact]
        public async Task ObtenerDolarYFas_RespuestasInvalidasDevuelvenError()
        {
            var sinData = Crear(new FakeHandler(_ => Json("{\"data\":[]}")));
            Assert.False((await sinData.ObtenerDolarAsync()).Success);
            Assert.False((await sinData.ObtenerFasTeoricoAsync()).Success);

            var vacio = Crear(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("") }));
            Assert.False((await vacio.ObtenerDolarAsync()).Success);
            Assert.False((await vacio.ObtenerFasTeoricoAsync()).Success);
        }

        [Fact]
        public async Task ErroresDeRedTimeoutYExcepcionesDevuelvenCodigosControlados()
        {
            var timeout = Crear(new FakeHandler(_ => throw new TaskCanceledException("timeout")));
            var rTimeout = await timeout.ObtenerPizarraAsync();
            Assert.False(rTimeout.Success);
            Assert.Equal("TIMEOUT", rTimeout.ErrorCode);

            var conexion = Crear(new FakeHandler(_ => throw new HttpRequestException("sin red")));
            var rConexion = await conexion.ObtenerDolarAsync();
            Assert.False(rConexion.Success);
            Assert.Equal("GRANOS_AR_ERROR", rConexion.ErrorCode);

            var inesperado = Crear(new FakeHandler(_ => throw new InvalidOperationException("boom")));
            var rInesperado = await inesperado.ObtenerFasTeoricoAsync();
            Assert.False(rInesperado.Success);
            Assert.Equal("GRANOS_AR_ERROR", rInesperado.ErrorCode);

            var historico = Crear(new FakeHandler(_ => throw new HttpRequestException("sin red")));
            var rHistorico = await historico.ObtenerHistoricoAsync(5);
            Assert.False(rHistorico.Success);
            Assert.Equal("GRANOS_AR_ERROR", rHistorico.ErrorCode);
        }

        [Fact]
        public async Task ConstructorSinBaseUrlYRespuestasSinGranosOFechaVacia()
        {
            string? uri = null;
            var handler = new FakeHandler(req =>
            {
                uri = req.RequestUri!.ToString();
                return Json("{\"data\":{\"fecha\":\"   \",\"tipo_cambio_bna_divisas\":null}}");
            });
            var client = new GranosArClient(
                new HttpClient(handler),
                new ConfigurationBuilder().Build(),
                NullLogger<GranosArClient>.Instance);

            var pizarra = await client.ObtenerPizarraAsync();

            Assert.True(pizarra.Success);
            Assert.Null(pizarra.Data!.Fecha);
            Assert.Empty(pizarra.Data.Granos);
            Assert.Equal("https://granosar.lfcaucino.workers.dev/api/v1/pizarra", uri);

            var fasSinGranos = Crear(new FakeHandler(_ => Json("{\"data\":{\"fecha\":\"2026-12-22\"}}")));
            var fas = await fasSinGranos.ObtenerFasTeoricoAsync();
            Assert.True(fas.Success);
            Assert.Empty(fas.Data!.Granos);

            var rootArray = Crear(new FakeHandler(_ => Json("[]")));
            var rPizarra = await rootArray.ObtenerPizarraAsync();
            Assert.False(rPizarra.Success);
            Assert.Equal("GRANOS_AR_ERROR", rPizarra.ErrorCode);
        }

        [Fact]
        public async Task HistoricoIgnoraItemsNoObjetoYErroresHttpEnFas()
        {
            var historico = Crear(new FakeHandler(_ => Json("""
            {"data":{"serie":[123,{"fecha":"2026-12-22","soja":577000}]}}
            """)));
            var rHistorico = await historico.ObtenerHistoricoAsync(2);
            Assert.True(rHistorico.Success);
            Assert.Single(rHistorico.Data!);
            Assert.Equal(577000m, rHistorico.Data![0].PreciosArsTn["soja"]);

            var fasError = Crear(new FakeHandler(_ => Json("{}", HttpStatusCode.InternalServerError)));
            var rFas = await fasError.ObtenerFasTeoricoAsync();
            Assert.False(rFas.Success);
            Assert.Equal("GRANOS_AR_ERROR", rFas.ErrorCode);
        }

        [Fact]
        public async Task ExcepcionesGenericasEnTodosLosMetodosDevuelvenErrorControlado()
        {
            var handler = new FakeHandler(_ => throw new InvalidOperationException("boom"));
            var client = Crear(handler);

            Assert.Equal("GRANOS_AR_ERROR", (await client.ObtenerPizarraAsync()).ErrorCode);
            Assert.Equal("GRANOS_AR_ERROR", (await client.ObtenerHistoricoAsync(2)).ErrorCode);
            Assert.Equal("GRANOS_AR_ERROR", (await client.ObtenerDolarAsync()).ErrorCode);
            Assert.Equal("GRANOS_AR_ERROR", (await client.ObtenerFasTeoricoAsync()).ErrorCode);
        }

        [Fact]
        public async Task ReintentaUnaVezAnte5xxYFallaDeRedYNoReintenta429()
        {
            var llamadas = 0;
            var handler = new FakeHandler(_ =>
            {
                llamadas++;
                if (llamadas == 1)
                    return Json("{}", HttpStatusCode.InternalServerError);
                return Json("{\"data\":{\"oficial_venta\":1}}");
            });
            var client = Crear(handler);
            var ok = await client.ObtenerDolarAsync();
            Assert.True(ok.Success);
            Assert.Equal(2, llamadas);

            var llamadasRed = 0;
            var handlerRed = new FakeHandler(_ =>
            {
                llamadasRed++;
                if (llamadasRed == 1)
                    throw new HttpRequestException("red");
                return Json("{\"data\":{\"oficial_venta\":1}}");
            });
            Assert.True((await Crear(handlerRed).ObtenerDolarAsync()).Success);
            Assert.Equal(2, llamadasRed);

            var llamadas429 = 0;
            var handler429 = new FakeHandler(_ =>
            {
                llamadas429++;
                return Json("{}", HttpStatusCode.TooManyRequests);
            });
            var rate = await Crear(handler429).ObtenerDolarAsync();
            Assert.False(rate.Success);
            Assert.Equal("RATE_LIMIT", rate.ErrorCode);
            Assert.Equal(1, llamadas429);
        }

        [Fact]
        public async Task ConfiguracionAgregaApiKeyYUserAgent()
        {
            string? apiKey = null;
            string? userAgent = null;
            var handler = new FakeHandler(req =>
            {
                req.Headers.TryGetValues("X-Api-Key", out var values);
                apiKey = values?.FirstOrDefault();
                userAgent = req.Headers.UserAgent.ToString();
                return Json("{\"data\":{\"oficial_venta\":1}}");
            });
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["GranosAr:BaseUrl"] = "https://granos.test/api/v1",
                    ["GranosAr:ApiKey"] = "  clave-test  "
                })
                .Build();
            var client = new GranosArClient(new HttpClient(handler), config, NullLogger<GranosArClient>.Instance);

            var result = await client.ObtenerDolarAsync();

            Assert.True(result.Success);
            Assert.Equal("clave-test", apiKey);
            Assert.Contains("RindeCampo/1.0", userAgent);
        }
    }
}
