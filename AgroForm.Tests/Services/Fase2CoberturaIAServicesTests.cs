using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E de ramas de validacion/error/fallback de los servicios de IA:
    /// TranscripcionAudioService, ExtraccionLaborIAService y DocumentoIAProviderService.
    /// </summary>
    public class Fase2CoberturaIAServicesTests
    {
        private sealed class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public StubHttpClientFactory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
            public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
                => _handler = handler;
            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
                : this((req, _) => Task.FromResult(handler(req))) { }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
                => _handler(request, cancellationToken);
        }

        private static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK)
            => new(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

        private static IConfiguration Config(params (string Clave, string? Valor)[] pares)
        {
            var dict = new Dictionary<string, string?>();
            foreach (var par in pares)
                dict[par.Clave] = par.Valor;
            return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        }

        private static IConfiguration ConfigIA(params (string Clave, string? Valor)[] extra)
        {
            var pares = new List<(string Clave, string? Valor)>
            {
                ("IA:Habilitado", "true"),
                ("IA:BaseUrl", "https://ia.test/v1"),
                ("IA:ApiKey", "key-test"),
                ("IA:Modelo", "modelo"),
                ("IA:TranscripcionModelo", "whisper-1"),
                ("IA:TimeoutSeconds", "1")
            };
            pares.AddRange(extra);
            return Config(pares.ToArray());
        }

        private static string Envelope(object? content, string? usageJson = null)
        {
            var choices = new object[] { new { message = new { content } } };
            if (usageJson == null)
                return JsonSerializer.Serialize(new { choices });
            using var usageDoc = JsonDocument.Parse(usageJson);
            return JsonSerializer.Serialize(new { choices, usage = usageDoc.RootElement });
        }

        // ============================================================
        // TranscripcionAudioService
        // ============================================================

        [Fact]
        public async Task Transcripcion_ValidaAudioFormatoYConfiguracion()
        {
            var handler = new StubHandler(_ => JsonResponse("""{"text":"ok"}"""));
            var service = new TranscripcionAudioService(
                new StubHttpClientFactory(handler),
                ConfigIA(),
                NullLogger<TranscripcionAudioService>.Instance);

            Assert.Equal("VALIDATION_ERROR", (await service.TranscribirAsync(null!, "audio/ogg")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.TranscribirAsync(Array.Empty<byte>(), "audio/ogg")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.TranscribirAsync(new byte[] { 1 }, null!)).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.TranscribirAsync(new byte[] { 1 }, "   ")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR", (await service.TranscribirAsync(new byte[] { 1 }, "text/plain")).ErrorCode);

            var noConfigurado = new TranscripcionAudioService(
                new StubHttpClientFactory(handler),
                Config(),
                NullLogger<TranscripcionAudioService>.Instance);
            Assert.Equal("IA_NOT_CONFIGURED",
                (await noConfigurado.TranscribirAsync(new byte[] { 1 }, "audio/ogg")).ErrorCode);
        }

        [Fact]
        public async Task Transcripcion_ErroresHttpRespuestaInvalidaTimeoutConexionYExcepcion()
        {
            TranscripcionAudioService Crear(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
                => new(
                    new StubHttpClientFactory(new StubHandler(handler)),
                    ConfigIA(),
                    NullLogger<TranscripcionAudioService>.Instance);

            var http500 = await Crear((_, _) => Task.FromResult(JsonResponse("error", HttpStatusCode.InternalServerError)))
                .TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.False(http500.Success);
            Assert.Equal("IA_ERROR", http500.ErrorCode);

            foreach (var body in new[] { """{"foo":1}""", """{"text":"   "}""" })
            {
                var sinTexto = await Crear((_, _) => Task.FromResult(JsonResponse(body)))
                    .TranscribirAsync(new byte[] { 1 }, "audio/ogg");
                Assert.Equal("IA_ERROR", sinTexto.ErrorCode);
                Assert.Equal("El servicio de transcripción no devolvió texto.", sinTexto.ErrorMessage);
            }

            var jsonInvalido = await Crear((_, _) => Task.FromResult(JsonResponse("no-json")))
                .TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.Equal("IA_ERROR", jsonInvalido.ErrorCode);
            Assert.Equal("El servicio de transcripción devolvió una respuesta inválida.", jsonInvalido.ErrorMessage);

            var conexion = await Crear((_, _) => throw new HttpRequestException("caido"))
                .TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.Equal("IA_ERROR", conexion.ErrorCode);
            Assert.Equal("No se pudo conectar con el servicio de transcripción.", conexion.ErrorMessage);

            var inesperado = await Crear((_, _) => throw new InvalidOperationException("boom"))
                .TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.Equal("IA_ERROR", inesperado.ErrorCode);
            Assert.Equal("No se pudo transcribir el audio.", inesperado.ErrorMessage);

            var timeout = await Crear(async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return JsonResponse("""{"text":"nunca"}""");
            }).TranscribirAsync(new byte[] { 1 }, "audio/ogg");
            Assert.Equal("TIMEOUT", timeout.ErrorCode);
            Assert.Equal("El servicio de transcripción no respondió a tiempo.", timeout.ErrorMessage);
        }

        [Fact]
        public async Task Transcripcion_CancelacionExternaSePropagaYExtensionesDeArchivo()
        {
            var capturado = new List<string>();
            var handler = new StubHandler((req, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                capturado.Add(req.Content!.ReadAsStringAsync(ct).GetAwaiter().GetResult());
                return Task.FromResult(JsonResponse("""{"text":"ok"}"""));
            });
            var service = new TranscripcionAudioService(
                new StubHttpClientFactory(handler),
                ConfigIA(),
                NullLogger<TranscripcionAudioService>.Instance);

            foreach (var (contentType, extension) in new[]
                     {
                         ("audio/wav", "audio.wav"),
                         ("audio/mpeg", "audio.mp3"),
                         ("audio/x-mp3", "audio.mp3"),
                         ("audio/xyz", "audio.ogg")
                     })
            {
                var ok = await service.TranscribirAsync(new byte[] { 1, 2 }, contentType);
                Assert.True(ok.Success, ok.ErrorMessage);
                Assert.Contains(extension, capturado.Last(), StringComparison.OrdinalIgnoreCase);
            }

            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.TranscribirAsync(new byte[] { 1 }, "audio/ogg", cts.Token));
        }

        // ============================================================
        // ExtraccionLaborIAService
        // ============================================================

        [Fact]
        public async Task Extraccion_SinProveedorORequestNulo_UsaReglas()
        {
            var handler = new StubHandler(_ => throw new InvalidOperationException("no debe llamar"));
            var sinConfig = new ExtraccionLaborIAService(
                new StubHttpClientFactory(handler),
                Config(),
                NullLogger<ExtraccionLaborIAService>.Instance);

            var nulo = await sinConfig.ExtraerAsync(null!);
            Assert.True(nulo.Success, nulo.ErrorMessage);
            Assert.Equal("Reglas", nulo.Data!.Proveedor);
        }

        [Fact]
        public async Task Extraccion_ErroresProveedorYRespuestasInvalidas_CaenAReglas()
        {
            ExtraccionLaborIAService Crear(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
                => new(
                    new StubHttpClientFactory(new StubHandler(handler)),
                    ConfigIA(),
                    NullLogger<ExtraccionLaborIAService>.Instance);
            var request = new ExtraccionLaborRequest { Texto = "Pulvericé el lote 3", FechaReferencia = new DateTime(2026, 12, 26) };

            var http500 = await Crear((_, _) => Task.FromResult(JsonResponse("error", HttpStatusCode.InternalServerError)))
                .ExtraerAsync(request);
            Assert.True(http500.Success);
            Assert.Equal("Reglas", http500.Data!.Proveedor);

            var jsonInvalido = await Crear((_, _) => Task.FromResult(JsonResponse("no-json")))
                .ExtraerAsync(request);
            Assert.Equal("Reglas", jsonInvalido.Data!.Proveedor);

            var conexion = await Crear((_, _) => throw new HttpRequestException("caido"))
                .ExtraerAsync(request);
            Assert.Equal("Reglas", conexion.Data!.Proveedor);

            var inesperado = await Crear((_, _) => throw new InvalidOperationException("boom"))
                .ExtraerAsync(request);
            Assert.Equal("Reglas", inesperado.Data!.Proveedor);

            var timeout = await Crear(async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return JsonResponse("{}");
            }).ExtraerAsync(request);
            Assert.Equal("Reglas", timeout.Data!.Proveedor);

            foreach (var json in new[]
                     {
                         "[]",
                         "{}",
                         """{"choices":"x"}""",
                         """{"choices":[]}""",
                         """{"choices":[{"message":{"content":null}}]}""",
                         """{"choices":[{"message":{"content":123}}]}""",
                         """{"choices":[{"message":{"content":"{no-json}"}}]}"""
                     })
            {
                var fallback = await Crear((_, _) => Task.FromResult(JsonResponse(json))).ExtraerAsync(request);
                Assert.True(fallback.Success, json);
                Assert.Equal("Reglas", fallback.Data!.Proveedor);
            }

            // Contenido con bloque markdown valido se deserializa como IA; sin salto de linea cae a reglas.
            var valido = await Crear((_, _) => Task.FromResult(JsonResponse(
                    Envelope("```json\n{\"tipo\":\"Labor\",\"tipoLabor\":\"Pulverizacion\",\"lote\":\"Lote 3\"}\n```"))))
                .ExtraerAsync(request);
            Assert.Equal("IA", valido.Data!.Proveedor);
            Assert.NotNull(valido.Data.Borrador);

            var sinNewLine = await Crear((_, _) => Task.FromResult(JsonResponse(
                    Envelope("```json{}"))))
                .ExtraerAsync(request);
            Assert.Equal("Reglas", sinNewLine.Data!.Proveedor);
        }

        [Fact]
        public async Task Extraccion_Imagen_ArmaDataUrlConMimePorDefectoOExplicito()
        {
            var cuerpos = new List<string>();
            var handler = new StubHandler((req, ct) =>
            {
                cuerpos.Add(req.Content!.ReadAsStringAsync(ct).GetAwaiter().GetResult());
                return Task.FromResult(JsonResponse(Envelope(
                    "{\"tipo\":\"Labor\",\"tipoLabor\":\"Pulverizacion\"}")));
            });
            var service = new ExtraccionLaborIAService(
                new StubHttpClientFactory(handler),
                ConfigIA(),
                NullLogger<ExtraccionLaborIAService>.Instance);

            var sinMime = await service.ExtraerAsync(new ExtraccionLaborRequest
            {
                Texto = "foto",
                FechaReferencia = new DateTime(2026, 12, 26),
                Imagen = new byte[] { 1, 2, 3 },
                ImagenContentType = "  "
            });
            Assert.True(sinMime.Success, sinMime.ErrorMessage);
            Assert.Contains("data:image/jpeg;base64,", cuerpos[0]);

            var conMime = await service.ExtraerAsync(new ExtraccionLaborRequest
            {
                Texto = "foto",
                FechaReferencia = new DateTime(2026, 12, 26),
                Imagen = new byte[] { 4, 5 },
                ImagenContentType = "image/png"
            });
            Assert.True(conMime.Success, conMime.ErrorMessage);
            Assert.Contains("data:image/png;base64,", cuerpos[1]);
        }

        [Fact]
        public async Task Extraccion_CancelacionExternaSePropaga()
        {
            var handler = new StubHandler((_, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult(JsonResponse("{}"));
            });
            var service = new ExtraccionLaborIAService(
                new StubHttpClientFactory(handler),
                ConfigIA(),
                NullLogger<ExtraccionLaborIAService>.Instance);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ExtraerAsync(new ExtraccionLaborRequest { Texto = "x" }, cts.Token));
        }

        // ============================================================
        // DocumentoIAProviderService
        // ============================================================

        [Fact]
        public async Task DocumentoIA_ValidacionesLocalesYArchivoInvalido()
        {
            var handler = new StubHandler(_ => throw new InvalidOperationException("no debe llamar"));
            var deshabilitado = new DocumentoIAProviderService(
                Config(("DocumentoIA:Habilitado", "false")),
                new StubHttpClientFactory(handler),
                NullLogger<DocumentoIAProviderService>.Instance);
            Assert.Equal("DOCUMENTO_IA_DESHABILITADO",
                (await deshabilitado.ExtraerConUsoAsync("a.txt", "text/plain", new byte[] { 1 }, null)).ErrorCode);
            Assert.Equal("DOCUMENTO_IA_DESHABILITADO",
                (await deshabilitado.ExtraerDesdeTextoConUsoAsync("texto", null)).ErrorCode);
            // La clasificacion no depende de DocumentoIA:Habilitado sino del proveedor remoto.
            Assert.Equal("PROVEEDOR_NO_CONFIGURADO",
                (await deshabilitado.ClasificarIntencionConUsoAsync("stock")).ErrorCode);

            var service = new DocumentoIAProviderService(
                Config(("DocumentoIA:Habilitado", "true")),
                new StubHttpClientFactory(handler),
                NullLogger<DocumentoIAProviderService>.Instance);

            Assert.Equal("VALIDATION_ERROR",
                (await service.ExtraerConUsoAsync("a.txt", "text/plain", new byte[] { 1 }, "Otro")).ErrorCode);
            Assert.Equal("VALIDATION_ERROR",
                (await service.ExtraerDesdeTextoConUsoAsync("texto", "Otro")).ErrorCode);
            Assert.Equal("SIN_TEXTO",
                (await service.ExtraerDesdeTextoConUsoAsync("   ", null)).ErrorCode);
            Assert.Equal("ARCHIVO_INVALIDO",
                (await service.ExtraerConUsoAsync("a.txt", "text/plain", new byte[] { 0xFF, 0xFE }, null)).ErrorCode);

            var local = await service.ExtraerDesdeTextoConUsoAsync(
                "Remito: 1\nProducto: Urea\nMoneda: usd", "Remito");
            Assert.True(local.Success, local.ErrorMessage);
            Assert.True(local.Data!.Exito);
            Assert.Equal("USD", local.Data.Resultado.Borrador.Moneda);
            Assert.Equal(0, local.Data.Uso.TokensEntrada);

            Assert.Equal("PROVEEDOR_NO_CONFIGURADO",
                (await service.ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null)).ErrorCode);
            Assert.Equal("PROVEEDOR_NO_CONFIGURADO",
                (await service.ClasificarIntencionConUsoAsync("stock")).ErrorCode);
        }

        [Fact]
        public async Task DocumentoIA_ErroresDelProveedor_SePropaganODevuelvenUso()
        {
            DocumentoIAProviderService Crear(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
                => new(
                    ConfigIA(),
                    new StubHttpClientFactory(new StubHandler(handler)),
                    NullLogger<DocumentoIAProviderService>.Instance);

            var http500 = await Crear((_, _) => Task.FromResult(JsonResponse("error", HttpStatusCode.InternalServerError)))
                .ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.False(http500.Success);
            Assert.Equal("PROVEEDOR_ERROR", http500.ErrorCode);

            var conexion = await Crear((_, _) => throw new HttpRequestException("caido"))
                .ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("PROVEEDOR_ERROR", conexion.ErrorCode);

            var inesperado = await Crear((_, _) => throw new InvalidOperationException("boom"))
                .ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.Equal("PROVEEDOR_ERROR", inesperado.ErrorCode);
            Assert.Equal("El proveedor de IA no pudo procesar la solicitud.", inesperado.ErrorMessage);

            var timeout = await Crear(async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return JsonResponse("{}");
            }).ClasificarIntencionConUsoAsync("stock");
            Assert.Equal("PROVEEDOR_TIMEOUT", timeout.ErrorCode);

            var invalida = await Crear((_, _) => Task.FromResult(JsonResponse("no-json")))
                .ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.False(invalida.Success);
            Assert.Equal("RESPUESTA_IA_INVALIDA", invalida.ErrorCode);

            // Sin choices/content pero con usage: falla con Exito=false conservando el uso.
            var sinContenido = await Crear((_, _) => Task.FromResult(JsonResponse(
                    """{"choices":[],"usage":{"prompt_tokens":10,"completion_tokens":5}}""")))
                .ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.True(sinContenido.Success);
            Assert.False(sinContenido.Data!.Exito);
            Assert.Equal("RESPUESTA_IA_INVALIDA", sinContenido.Data.ErrorCode);
            Assert.Equal(10, sinContenido.Data.Uso.TokensEntrada);

            var contenidoVacio = await Crear((_, _) => Task.FromResult(JsonResponse(Envelope("   "))))
                .ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.False(contenidoVacio.Data!.Exito);
            Assert.Equal("RESPUESTA_IA_INVALIDA", contenidoVacio.Data.ErrorCode);

            var extraccionInvalida = await Crear((_, _) => Task.FromResult(JsonResponse(Envelope("no-json"))))
                .ExtraerConUsoAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.True(extraccionInvalida.Success);
            Assert.False(extraccionInvalida.Data!.Exito);
            Assert.Equal("RESPUESTA_IA_INVALIDA", extraccionInvalida.Data.ErrorCode);

            // Clasificacion: JSON invalido, intencion vacia y respuesta valida.
            var clasifJsonMalo = await Crear((_, _) => Task.FromResult(JsonResponse(Envelope("no-json"))))
                .ClasificarIntencionConUsoAsync("stock");
            Assert.True(clasifJsonMalo.Success);
            Assert.False(clasifJsonMalo.Data!.Exito);
            Assert.Equal("RESPUESTA_IA_INVALIDA", clasifJsonMalo.Data.ErrorCode);

            var clasifSinIntencion = await Crear((_, _) => Task.FromResult(JsonResponse(
                    Envelope("""{"intencion":"   "}""", """{"prompt_tokens":7}"""))))
                .ClasificarIntencionConUsoAsync("stock");
            Assert.False(clasifSinIntencion.Data!.Exito);
            Assert.Equal(7, clasifSinIntencion.Data.Uso.TokensEntrada);

            var clasifOk = await Crear((_, _) => Task.FromResult(JsonResponse(
                    Envelope("""{"intencion":"StockBajo","loteReferencia":"  "}""", """{"prompt_tokens":7}"""))))
                .ClasificarIntencionConUsoAsync("stock");
            Assert.True(clasifOk.Data!.Exito);
            Assert.Equal("StockBajo", clasifOk.Data.Clasificacion.Intencion);
            Assert.Null(clasifOk.Data.Clasificacion.LoteReferencia);

            // El wrapper sin uso devuelve Failure cuando Exito=false.
            var wrapper = await Crear((_, _) => Task.FromResult(JsonResponse(Envelope("no-json"))))
                .ClasificarIntencionAsync("stock");
            Assert.False(wrapper.Success);
            Assert.Equal("RESPUESTA_IA_INVALIDA", wrapper.ErrorCode);

            var wrapperExtraer = await Crear((_, _) => Task.FromResult(JsonResponse(Envelope("no-json"))))
                .ExtraerAsync("a.pdf", "application/pdf", new byte[] { 1 }, null);
            Assert.False(wrapperExtraer.Success);
            Assert.Equal("RESPUESTA_IA_INVALIDA", wrapperExtraer.ErrorCode);

            // Fallo del chat con uso disponible al clasificar: Exito=false pero conserva el uso.
            var clasifFalloConUso = await Crear((_, _) => Task.FromResult(JsonResponse(
                    """{"choices":[],"usage":{"prompt_tokens":9}}""")))
                .ClasificarIntencionConUsoAsync("stock");
            Assert.True(clasifFalloConUso.Success);
            Assert.False(clasifFalloConUso.Data!.Exito);
            Assert.Equal("RESPUESTA_IA_INVALIDA", clasifFalloConUso.Data.ErrorCode);
            Assert.Equal(9, clasifFalloConUso.Data.Uso.TokensEntrada);
        }
    }
}
