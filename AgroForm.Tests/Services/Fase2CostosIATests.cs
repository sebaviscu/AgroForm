using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgroForm.Tests.Services
{
    internal sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Nivel, string Mensaje)> Entradas { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entradas.Add((logLevel, formatter(state, exception)));
        }
    }

    public class Fase2CostosIATests : Fase2TestBase
    {
        private sealed class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public StubHttpClientFactory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;
            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) => _handler = handler;

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(_handler(request));
        }

        private static HttpResponseMessage JsonResponse(string json)
            => new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

        private static IConfiguration Config(params (string Clave, string? Valor)[] pares)
            => CrearConfig(pares);

        [Fact]
        public void IAPreciosSettings_ParseaConCulturaInvarianteYDescartaNegativos()
        {
            var precios = IAPreciosSettings.From(Config(
                ("IA:Precios:EntradaUsdPor1K", "0.15"),
                ("IA:Precios:SalidaUsdPor1K", "0.6"),
                ("IA:Precios:AudioUsdPorMinuto", "0.006"),
                ("IA:PresupuestoMensualUsdGlobal", "12.5"),
                ("IA:PresupuestoMensualUsdPorLicencia", "2.25"),
                ("IA:Precios:Modelos:modelo-x:EntradaUsdPor1K", "0.5"),
                ("IA:Precios:otro-modelo:SalidaUsdPor1K", "1.25")
            ));

            Assert.Equal(0.15m, precios.EntradaUsdPor1K);
            Assert.Equal(0.6m, precios.SalidaUsdPor1K);
            Assert.Equal(0.006m, precios.AudioUsdPorMinuto);
            Assert.Equal(12.5m, precios.PresupuestoMensualUsdGlobal);
            Assert.Equal(2.25m, precios.PresupuestoMensualUsdPorLicencia);

            var modeloX = precios.ParaModelo("modelo-x");
            Assert.Equal(0.5m, modeloX.EntradaUsdPor1K);
            Assert.Equal(0.6m, modeloX.SalidaUsdPor1K);
            Assert.Equal(0.006m, modeloX.AudioUsdPorMinuto);

            var otro = precios.ParaModelo("otro-modelo");
            Assert.Equal(0.15m, otro.EntradaUsdPor1K);
            Assert.Equal(1.25m, otro.SalidaUsdPor1K);

            var desconocido = precios.ParaModelo("no-configurado");
            Assert.Equal(0.15m, desconocido.EntradaUsdPor1K);
            Assert.Equal(0.6m, desconocido.SalidaUsdPor1K);

            // Precios inválidos, con coma decimal o negativos => 0, nunca negativo.
            var invalidos = IAPreciosSettings.From(Config(
                ("IA:Precios:EntradaUsdPor1K", "0,15"),
                ("IA:Precios:SalidaUsdPor1K", "-0.5"),
                ("IA:Precios:AudioUsdPorMinuto", "abc"),
                ("IA:PresupuestoMensualUsdGlobal", "-10"),
                ("IA:PresupuestoMensualUsdPorLicencia", "texto")
            ));
            Assert.Equal(0m, invalidos.EntradaUsdPor1K);
            Assert.Equal(0m, invalidos.SalidaUsdPor1K);
            Assert.Equal(0m, invalidos.AudioUsdPorMinuto);
            Assert.Equal(0m, invalidos.PresupuestoMensualUsdGlobal);
            Assert.Equal(0m, invalidos.PresupuestoMensualUsdPorLicencia);

            Assert.Equal(0m, precios.ParaModelo(null).EntradaUsdPor1K - 0.15m);
            Assert.Equal(0.0066m, precios.ParaModelo(null).CalcularCosto(12, 8));
            Assert.Equal(0.009m, precios.ParaModelo(null).CalcularCosto(0, 0, 90m));
            Assert.Equal(0m, precios.ParaModelo(null).CalcularCosto(-10, -5, -1m));
            Assert.Equal(1.1m, modeloX.CalcularCosto(1000, 1000));
        }

        [Fact]
        public void IACostosHelper_ParseaUsageVariantesYNoFallaConDatosInvalidos()
        {
            UsoIA Parse(string json)
            {
                using var doc = JsonDocument.Parse(json);
                return IACostosHelper.ParsearUso(doc.RootElement);
            }

            var openAi = Parse("""{"usage":{"prompt_tokens":12,"completion_tokens":8}}""");
            Assert.Equal(12, openAi.TokensEntrada);
            Assert.Equal(8, openAi.TokensSalida);
            Assert.Equal(0m, openAi.SegundosAudio);

            var alternativos = Parse("""{"usage":{"input_tokens":"120","output_tokens":80.0}}""");
            Assert.Equal(120, alternativos.TokensEntrada);
            Assert.Equal(80, alternativos.TokensSalida);

            var camel = Parse("""{"usage":{"promptTokens":"15","completionTokens":"invalido"}}""");
            Assert.Equal(15, camel.TokensEntrada);
            Assert.Equal(0, camel.TokensSalida);

            var negativos = Parse("""{"usage":{"prompt_tokens":-5,"completion_tokens":"-2"}}""");
            Assert.Equal(0, negativos.TokensEntrada);
            Assert.Equal(0, negativos.TokensSalida);

            var audio = Parse("""{"text":"x","usage":{"type":"duration","seconds":"12.5"}}""");
            Assert.Equal(12.5m, audio.SegundosAudio);
            Assert.Equal(0, audio.TokensEntrada);

            var duracionRaiz = Parse("""{"usage":{"seconds":0},"duration":30}""");
            Assert.Equal(30m, duracionRaiz.SegundosAudio);

            var vacio = Parse("{}");
            Assert.False(vacio.TieneDatos);
            Assert.False(Parse("""{"usage":"texto"}""").TieneDatos);
            Assert.False(Parse("""{"usage":null}""").TieneDatos);
            Assert.False(Parse("[]").TieneDatos);
            var enorme = Parse("""{"usage":{"prompt_tokens":"999999999999999999999999999999999999999"}}""");
            Assert.Equal(0, enorme.TokensEntrada);
        }

        [Fact]
        public async Task ExtraccionLaborIAService_ParseaUsageYCalculaCostoConPrecios()
        {
            var config = Config(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:Modelo", "modelo-x"),
                ("IA:Precios:Modelos:modelo-x:EntradaUsdPor1K", "0.2"),
                ("IA:Precios:Modelos:modelo-x:SalidaUsdPor1K", "0.8")
            );
            var request = new ExtraccionLaborRequest
            {
                Texto = "Pulvericé el lote 3 con glifosato 2 l/ha",
                FechaReferencia = new DateTime(2026, 12, 26),
                Catalogos = new CatalogosIA()
            };

            var usoJson = """
                {"choices":[{"message":{"content":"{\"tipo\":\"Labor\",\"tipoLabor\":\"Pulverizacion\",\"lote\":\"Lote 3\",\"producto\":\"Glifosato\",\"dosis\":2}"}}],"usage":{"input_tokens":"100","output_tokens":50}}
                """;
            var servicio = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(usoJson))),
                config,
                NullLogger<ExtraccionLaborIAService>.Instance);
            var resultado = await servicio.ExtraerAsync(request);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            Assert.Equal("IA", resultado.Data!.Proveedor);
            Assert.Equal(100, resultado.Data.TokensEntrada);
            Assert.Equal(50, resultado.Data.TokensSalida);
            Assert.Equal(0.06m, resultado.Data.CostoEstimadoUsd);

            // Sin usage real: tokens y costo 0, no falla.
            var sinUsage = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(
                    """{"choices":[{"message":{"content":"{\"tipo\":\"Labor\",\"tipoLabor\":\"Pulverizacion\"}"}}]}"""))),
                config,
                NullLogger<ExtraccionLaborIAService>.Instance);
            var rSinUsage = await sinUsage.ExtraerAsync(request);
            Assert.True(rSinUsage.Success);
            Assert.Equal(0, rSinUsage.Data!.TokensEntrada);
            Assert.Equal(0, rSinUsage.Data.TokensSalida);
            Assert.Equal(0m, rSinUsage.Data.CostoEstimadoUsd);

            // Contenido vacío con usage: el costo real se conserva en el fallback.
            var vacio = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(
                    """{"choices":[],"usage":{"prompt_tokens":"1000","completion_tokens":1000}}"""))),
                config,
                NullLogger<ExtraccionLaborIAService>.Instance);
            var rVacio = await vacio.ExtraerAsync(request);
            Assert.Equal("Reglas", rVacio.Data!.Proveedor);
            Assert.Equal(1000, rVacio.Data.TokensEntrada);
            Assert.Equal(1000, rVacio.Data.TokensSalida);
            Assert.Equal(1.0m, rVacio.Data.CostoEstimadoUsd);

            // Usage inválido: nunca rompe la extracción.
            var invalido = new ExtraccionLaborIAService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(
                    """{"choices":[{"message":{"content":"{\"tipo\":\"Labor\",\"tipoLabor\":\"Pulverizacion\"}"}}],"usage":{"prompt_tokens":"abc","completion_tokens":{}}}"""))),
                config,
                NullLogger<ExtraccionLaborIAService>.Instance);
            var rInvalido = await invalido.ExtraerAsync(request);
            Assert.True(rInvalido.Success);
            Assert.Equal(0, rInvalido.Data!.TokensEntrada);
        }

        [Fact]
        public async Task TranscripcionAudioService_ParseaUsageSegundosYTokensYCalculaCosto()
        {
            var config = Config(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:TranscripcionModelo", "whisper-1"),
                ("IA:Precios:AudioUsdPorMinuto", "0.006"),
                ("IA:Precios:Modelos:whisper-1:EntradaUsdPor1K", "0.01"),
                ("IA:Precios:Modelos:whisper-1:SalidaUsdPor1K", "0.02")
            );

            var porSegundos = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(
                    """{"text":"hola mundo","usage":{"type":"duration","seconds":"60"}}"""))),
                config,
                NullLogger<TranscripcionAudioService>.Instance);
            var rSegundos = await porSegundos.TranscribirAsync(new byte[] { 1, 2 }, "audio/ogg");
            Assert.True(rSegundos.Success, rSegundos.ErrorMessage);
            Assert.Equal("hola mundo", rSegundos.Data!.Texto);
            Assert.Equal(60m, rSegundos.Data.SegundosAudio);
            Assert.Equal(0.006m, rSegundos.Data.CostoEstimadoUsd);
            Assert.Equal(0, rSegundos.Data.TokensEntrada);

            var porTokens = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(
                    """{"text":"hola","usage":{"input_tokens":1000,"output_tokens":500}}"""))),
                config,
                NullLogger<TranscripcionAudioService>.Instance);
            var rTokens = await porTokens.TranscribirAsync(new byte[] { 1 }, "audio/mpeg");
            Assert.True(rTokens.Success, rTokens.ErrorMessage);
            Assert.Equal(1000, rTokens.Data!.TokensEntrada);
            Assert.Equal(500, rTokens.Data.TokensSalida);
            Assert.Equal(0.02m, rTokens.Data.CostoEstimadoUsd);

            var sinUsage = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse("""{"text":"ok"}"""))),
                config,
                NullLogger<TranscripcionAudioService>.Instance);
            var rSinUsage = await sinUsage.TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.True(rSinUsage.Success);
            Assert.Equal(0m, rSinUsage.Data!.CostoEstimadoUsd);
            Assert.Equal(0, rSinUsage.Data.TokensEntrada);

            var usageInvalido = new TranscripcionAudioService(
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(
                    """{"text":"ok","usage":{"seconds":"n/a","input_tokens":null}}"""))),
                config,
                NullLogger<TranscripcionAudioService>.Instance);
            var rInvalido = await usageInvalido.TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.True(rInvalido.Success);
            Assert.Equal(0m, rInvalido.Data!.CostoEstimadoUsd);
        }

        [Fact]
        public async Task DocumentoIAProviderService_ParseaUsageYExponeCostoEstimado()
        {
            var config = Config(
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:Modelo", "modelo-doc"),
                ("IA:Precios:EntradaUsdPor1K", "0.1"),
                ("IA:Precios:SalidaUsdPor1K", "0.5")
            );

            string Envelope(string contenido, string usage)
                => JsonSerializer.Serialize(new
                {
                    choices = new[] { new { message = new { content = contenido } } },
                    usage = JsonDocument.Parse(usage).RootElement
                });

            var contenidoExtraccion = JsonSerializer.Serialize(new
            {
                tipoDocumento = "Remito",
                textoExtraido = "Proveedor: Agro",
                borrador = new { proveedor = "Agro", productoTexto = "Urea", cantidad = 2 }
            });

            var handler = new StubHandler(req =>
            {
                var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                if (body.Contains("Clasific", StringComparison.Ordinal))
                {
                    return JsonResponse(Envelope(
                        """{"intencion":"StockBajo","loteReferencia":"Lote 3"}""",
                        """{"prompt_tokens":200,"completion_tokens":100}"""));
                }

                return JsonResponse(Envelope(
                    contenidoExtraccion,
                    """{"prompt_tokens":200,"completion_tokens":100}"""));
            });
            var provider = new DocumentoIAProviderService(
                config,
                new StubHttpClientFactory(handler),
                NullLogger<DocumentoIAProviderService>.Instance);

            var extraccion = await provider.ExtraerConUsoAsync(
                "remito.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.True(extraccion.Success, extraccion.ErrorMessage);
            Assert.Equal(200, extraccion.Data!.Uso.TokensEntrada);
            Assert.Equal(100, extraccion.Data.Uso.TokensSalida);
            Assert.Equal(0.07m, extraccion.Data.Uso.CostoEstimadoUsd);
            Assert.Equal("Remito", extraccion.Data.Resultado.TipoDocumento);

            // El contrato previo sigue devolviendo el mismo DTO.
            var contrato = await provider.ExtraerAsync(
                "remito.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.True(contrato.Success);
            Assert.Equal("Remito", contrato.Data!.TipoDocumento);

            var clasificacion = await provider.ClasificarIntencionConUsoAsync("stock bajo");
            Assert.True(clasificacion.Success, clasificacion.ErrorMessage);
            Assert.Equal("StockBajo", clasificacion.Data!.Clasificacion.Intencion);
            Assert.Equal(0.07m, clasificacion.Data.Uso.CostoEstimadoUsd);

            var sinUsage = new DocumentoIAProviderService(
                config,
                new StubHttpClientFactory(new StubHandler(_ => JsonResponse(
                    JsonSerializer.Serialize(new
                    {
                        choices = new[] { new { message = new { content = contenidoExtraccion } } }
                    })))),
                NullLogger<DocumentoIAProviderService>.Instance);
            var rSinUsage = await sinUsage.ExtraerConUsoAsync(
                "remito.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.True(rSinUsage.Success);
            Assert.Equal(0, rSinUsage.Data!.Uso.TokensEntrada);
            Assert.Equal(0m, rSinUsage.Data.Uso.CostoEstimadoUsd);

            // Texto local no llama al proveedor y no tiene uso.
            var local = await provider.ExtraerDesdeTextoConUsoAsync("Remito: 1\nProducto: Urea", "Remito");
            Assert.True(local.Success, local.ErrorMessage);
            Assert.Equal(0, local.Data!.Uso.TokensEntrada);
            Assert.Equal(0m, local.Data.Uso.CostoEstimadoUsd);
        }
    }
}
