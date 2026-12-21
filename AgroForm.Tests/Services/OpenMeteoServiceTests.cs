using System.Globalization;
using System.Net;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class OpenMeteoServiceTests
    {
        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

            public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
            {
                _responder = responder;
            }

            public List<Uri> RequestUris { get; } = new();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequestUris.Add(request.RequestUri!);
                return _responder(request, cancellationToken);
            }
        }

        private sealed class StubHttpClientFactory : IHttpClientFactory
        {
            private readonly StubHttpMessageHandler _handler;

            public StubHttpClientFactory(StubHttpMessageHandler handler)
            {
                _handler = handler;
            }

            public int CreateClientCalls { get; private set; }
            public List<Uri> RequestUris => _handler.RequestUris;

            public HttpClient CreateClient(string name)
            {
                CreateClientCalls++;
                return new HttpClient(_handler, disposeHandler: false);
            }
        }

        private static HttpResponseMessage JsonResponse(
            string json,
            HttpStatusCode statusCode = HttpStatusCode.OK,
            string? retryAfter = null)
        {
            var response = new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

            if (retryAfter != null)
                response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);

            return response;
        }

        private static string JsonUnDia(DateTime fecha, double precipitacion = 0.0)
        {
            return $$"""
            {
              "daily": {
                "time": ["{{fecha:yyyy-MM-dd}}"],
                "precipitation_sum": [{{precipitacion.ToString(CultureInfo.InvariantCulture)}}]
              }
            }
            """;
        }

        private static (OpenMeteoService Service, StubHttpClientFactory Factory) CreateService(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder,
            IConfiguration? configuration = null)
        {
            var handler = new StubHttpMessageHandler(responder);
            var factory = new StubHttpClientFactory(handler);
            var logger = Mock.Of<ILogger<OpenMeteoService>>();
            var service = new OpenMeteoService(factory, logger, configuration);
            return (service, factory);
        }

        private static (OpenMeteoService Service, StubHttpClientFactory Factory) CreateService(
            string json,
            HttpStatusCode statusCode = HttpStatusCode.OK,
            IConfiguration? configuration = null,
            string? retryAfter = null)
        {
            return CreateService(
                (_, _) => Task.FromResult(JsonResponse(json, statusCode, retryAfter)),
                configuration);
        }

        // ============================================================
        // ObtenerPrecipitacionDiariaAsync
        // ============================================================

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_ArmaUrlInvariableFiltraFechasYSinRedondear()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desde = hoy.AddDays(-3);
            var hasta = hoy; // incluye hoy para verificar que los días no cerrados se descartan

            var json = $$"""
            {
              "daily": {
                "time": [
                  "{{hoy.AddDays(-4):yyyy-MM-dd}}",
                  "{{hoy.AddDays(-3):yyyy-MM-dd}}",
                  "{{hoy.AddDays(-2):yyyy-MM-dd}}",
                  "{{hoy.AddDays(-1):yyyy-MM-dd}}",
                  "{{hoy:yyyy-MM-dd}}",
                  "{{hoy.AddDays(1):yyyy-MM-dd}}"
                ],
                "precipitation_sum": [9.9, 1.24, 12.44, 0.05, 5.5, 8.8]
              }
            }
            """;

            var (service, factory) = CreateService(json);

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, desde, hasta);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(3, result.Data.Count);

            Assert.Equal(desde, result.Data[0].Fecha);
            Assert.Equal(1.24m, result.Data[0].Milimetros);

            Assert.Equal(desde.AddDays(1), result.Data[1].Fecha);
            Assert.Equal(12.44m, result.Data[1].Milimetros);

            Assert.Equal(hoy.AddDays(-1), result.Data[2].Fecha);
            Assert.Equal(0.05m, result.Data[2].Milimetros);

            Assert.Single(factory.RequestUris);
            Assert.Equal(
                "https://api.open-meteo.com/v1/forecast?latitude=-34.6000&longitude=-58.3800&daily=precipitation_sum&timezone=America%2FArgentina%2FBuenos_Aires&past_days=3&forecast_days=1",
                factory.RequestUris[0].OriginalString);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_UsaBaseUrlYTimezoneConfigurados()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["OpenMeteo:BaseUrl"] = "https://open-meteo.example.test/api/",
                    ["OpenMeteo:Timezone"] = "Europe/Madrid"
                })
                .Build();

            var (service, factory) = CreateService(JsonUnDia(hoy.AddDays(-1)), configuration: configuration);

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(10.5, 20.25, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Single(factory.RequestUris);

            var url = factory.RequestUris[0].OriginalString;
            Assert.StartsWith("https://open-meteo.example.test/api/v1/forecast?", url);
            Assert.Contains("latitude=10.5000&longitude=20.2500", url);
            Assert.Contains("timezone=Europe%2FMadrid", url);
            Assert.Contains("past_days=1&forecast_days=1", url);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_ConfiguracionVacia_UsaValoresPorDefecto()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["OpenMeteo:BaseUrl"] = "   ",
                    ["OpenMeteo:Timezone"] = ""
                })
                .Build();

            var (service, factory) = CreateService(JsonUnDia(hoy.AddDays(-1), 1.0), configuration: configuration);

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(factory.RequestUris);
            var url = factory.RequestUris[0].OriginalString;
            Assert.StartsWith("https://api.open-meteo.com/v1/forecast?", url);
            Assert.Contains("timezone=America%2FArgentina%2FBuenos_Aires", url);
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("{\"daily\":{}}")]
        [InlineData("{\"daily\":{\"time\":null,\"precipitation_sum\":null}}")]
        [InlineData("{\"daily\":{\"time\":null,\"precipitation_sum\":[1.0]}}")]
        [InlineData("{\"daily\":{\"time\":[],\"precipitation_sum\":[]}}")]
        [InlineData("{\"daily\":{\"time\":[\"2026-01-01\"],\"precipitation_sum\":null}}")]
        [InlineData("{\"daily\":{\"time\":[\"2026-01-01\"],\"precipitation_sum\":[1.0,2.0]}}")]
        [InlineData("{\"daily\":{\"time\":[\"2026-01-01\",\"2026-01-02\"],\"precipitation_sum\":[1.0]}}")]
        [InlineData("null")]
        public async Task ObtenerPrecipitacionDiariaAsync_RespuestaIncompleta_DevuelveOpenMeteoError(string json)
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, _) = CreateService(json);

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(0, 0, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Equal("La respuesta de Open-Meteo está incompleta.", result.ErrorMessage);
        }

        [Theory]
        [InlineData("-2.5")]
        [InlineData("1e400")]
        [InlineData("-1e400")]
        [InlineData("1e300")]
        public async Task ObtenerPrecipitacionDiariaAsync_ValorPrecipitacionInvalido_DevuelveOpenMeteoError(string valor)
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var json = $$"""
            {
              "daily": {
                "time": ["{{hoy.AddDays(-1):yyyy-MM-dd}}"],
                "precipitation_sum": [{{valor}}]
              }
            }
            """;
            var (service, _) = CreateService(json);

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Equal("La respuesta de Open-Meteo contiene valores de precipitación inválidos.", result.ErrorMessage);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_ValorMayorA9999_SeDevuelveCrudo()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, _) = CreateService(JsonUnDia(hoy.AddDays(-1), 1234.56));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(1234.56m, result.Data[0].Milimetros);
        }

        [Theory]
        [InlineData(double.NaN, true)]
        [InlineData(double.PositiveInfinity, true)]
        [InlineData(double.NegativeInfinity, true)]
        [InlineData(-0.1, true)]
        [InlineData(1e300, true)]
        [InlineData(0.0, false)]
        [InlineData(0.05, false)]
        [InlineData(999.9, false)]
        [InlineData(1234.56, false)]
        public void EsValorPrecipitacionInvalido_ClasificaCorrectamente(double valor, bool esperadoInvalido)
        {
            // Arrange
            var method = typeof(OpenMeteoService).GetMethod(
                "EsValorPrecipitacionInvalido", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.NotNull(method);

            // Act
            var resultado = (bool)method!.Invoke(null, new object[] { valor })!;

            // Assert
            Assert.Equal(esperadoInvalido, resultado);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_FechaInvalidaSeDescartaYOrdena()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var d1 = hoy.AddDays(-3);
            var d2 = hoy.AddDays(-2);
            var d3 = hoy.AddDays(-1);

            var json = $$"""
            {
              "daily": {
                "time": [
                  "fecha-invalida",
                  "{{d3:yyyy-MM-dd}}",
                  "{{d1:yyyy-MM-dd}}",
                  "{{d2:yyyy-MM-dd}}"
                ],
                "precipitation_sum": [99.9, 2.5, 0.05, 12.44]
              }
            }
            """;

            var (service, _) = CreateService(json);

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, d1, d3);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(3, result.Data.Count);

            Assert.Equal(d1, result.Data[0].Fecha);
            Assert.Equal(0.05m, result.Data[0].Milimetros);

            Assert.Equal(d2, result.Data[1].Fecha);
            Assert.Equal(12.44m, result.Data[1].Milimetros);

            Assert.Equal(d3, result.Data[2].Fecha);
            Assert.Equal(2.5m, result.Data[2].Milimetros);
        }

        [Theory]
        [InlineData(90.0001, 0)]
        [InlineData(-90.0001, 0)]
        [InlineData(0, 180.0001)]
        [InlineData(0, -180.0001)]
        [InlineData(double.NaN, 0)]
        [InlineData(0, double.NaN)]
        [InlineData(double.PositiveInfinity, 0)]
        [InlineData(0, double.NegativeInfinity)]
        public async Task ObtenerPrecipitacionDiariaAsync_CoordenadasInvalidas_DevuelveValidacionError(
            double latitud, double longitud)
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService("{}");

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(latitud, longitud, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, factory.CreateClientCalls);
        }

        [Theory]
        [InlineData(90, 180)]
        [InlineData(-90, -180)]
        [InlineData(0, 0)]
        public async Task ObtenerPrecipitacionDiariaAsync_CoordenadasEnLimite_SonValidas(double latitud, double longitud)
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService(JsonUnDia(hoy.AddDays(-1)));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(latitud, longitud, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(1, factory.CreateClientCalls);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_RangoInvertido_DevuelveValidacionError()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService("{}");

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-2));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, factory.CreateClientCalls);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_RangoDe93DiasInclusivos_DevuelveValidacionError()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desde = hoy.AddDays(-92);
            var hasta = desde.AddDays(92); // diferencia 92 -> 93 días inclusivos
            var (service, factory) = CreateService("{}");

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, desde, hasta);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, factory.CreateClientCalls);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_DesdeConPastDaysMayorA92_DevuelveValidacionError()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desde = hoy.AddDays(-93);
            var hasta = desde.AddDays(10); // rango corto para que valide past_days
            var (service, factory) = CreateService("{}");

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, desde, hasta);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, factory.CreateClientCalls);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_RangoDe92DiasInclusivosYPastDays92_EsValido()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var desde = hoy.AddDays(-92);
            var hasta = hoy.AddDays(-1); // diferencia 91 -> 92 días inclusivos
            var (service, factory) = CreateService(JsonUnDia(hasta));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, desde, hasta);

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(hasta, result.Data[0].Fecha);
            Assert.Single(factory.RequestUris);
            Assert.Contains("past_days=92&forecast_days=1", factory.RequestUris[0].OriginalString);
        }

        [Theory]
        [InlineData(1, 2)]
        [InlineData(0, 0)]
        public async Task ObtenerPrecipitacionDiariaAsync_RangoDesdeHoyOFuturo_DevuelveListaVaciaSinLlamarApi(
            int diasDesde, int diasHasta)
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService("{}");

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(
                -34.6, -58.38, hoy.AddDays(diasDesde), hoy.AddDays(diasHasta));

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
            Assert.Equal(0, factory.CreateClientCalls);
        }

        [Theory]
        [InlineData(400)]
        [InlineData(600)]
        public async Task ObtenerPrecipitacionDiariaAsync_HttpNoTransitorio_NoReintenta(int statusCode)
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService((_, _) =>
                Task.FromResult(JsonResponse("{}", (HttpStatusCode)statusCode)));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Single(factory.RequestUris);
        }

        [Theory]
        [InlineData(408)]
        [InlineData(429)]
        [InlineData(500)]
        [InlineData(502)]
        [InlineData(503)]
        [InlineData(504)]
        [InlineData(599)]
        public async Task ObtenerPrecipitacionDiariaAsync_EstadoTransitorio_ReintentaTresVecesYFalla(int statusCode)
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService((_, _) =>
                Task.FromResult(JsonResponse("{}", (HttpStatusCode)statusCode, retryAfter: "0")));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_500SinRetryAfter_ReintentaTresVecesYFalla()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService((_, _) =>
                Task.FromResult(JsonResponse("{}", HttpStatusCode.InternalServerError)));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_RetryAfterExcesivo_UsaDelayBaseYReintenta()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var intentos = 0;
            var (service, factory) = CreateService((_, _) =>
            {
                intentos++;
                return Task.FromResult(intentos == 1
                    ? JsonResponse("{}", HttpStatusCode.ServiceUnavailable, retryAfter: "999")
                    : JsonResponse(JsonUnDia(hoy.AddDays(-1))));
            });

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(2, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_429Luego200_ReintentaYDevuelveDatos()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var intentos = 0;
            var (service, factory) = CreateService((_, _) =>
            {
                intentos++;
                return Task.FromResult(intentos == 1
                    ? JsonResponse("{}", HttpStatusCode.TooManyRequests, retryAfter: "0")
                    : JsonResponse(JsonUnDia(hoy.AddDays(-1), 4.5)));
            });

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(4.5m, result.Data[0].Milimetros);
            Assert.Equal(2, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_ExcepcionTransitoriaHttpRequestException_ReintentaYDevuelveDatos()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var intentos = 0;
            var (service, factory) = CreateService((_, _) =>
            {
                intentos++;
                if (intentos == 1)
                    throw new HttpRequestException("network down");

                return Task.FromResult(JsonResponse(JsonUnDia(hoy.AddDays(-1))));
            });

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(2, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_ExcepcionTransitoriaPersistente_ReintentaTresVecesYFalla()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService((_, _) => throw new HttpRequestException("network down"));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_TaskCanceledTransitorio_ReintentaYDevuelveDatos()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var intentos = 0;
            var (service, factory) = CreateService((_, _) =>
            {
                intentos++;
                if (intentos == 1)
                    throw new TaskCanceledException("timeout simulado");

                return Task.FromResult(JsonResponse(JsonUnDia(hoy.AddDays(-1))));
            });

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(2, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_TaskCanceledTransitorioPersistente_ReintentaTresVecesYFalla()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService((_, _) => throw new TaskCanceledException("timeout simulado"));

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_JsonInvalido_DevuelveOpenMeteoError()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService("esto no es json");

            // Act
            var result = await service.ObtenerPrecipitacionDiariaAsync(-34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1));

            // Assert
            Assert.False(result.Success);
            Assert.Equal("OPENMETEO_ERROR", result.ErrorCode);
            Assert.Single(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_TokenCancelado_NoLlamaAlHandlerNiReintenta()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var (service, factory) = CreateService("{}");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ObtenerPrecipitacionDiariaAsync(
                    -34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1), cts.Token));
            Assert.Empty(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPrecipitacionDiariaAsync_CancelacionDelCallerDuranteRequest_NoReintenta()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            using var cts = new CancellationTokenSource();
            var (service, factory) = CreateService((_, _) =>
            {
                cts.Cancel();
                throw new TaskCanceledException("cancelado por el caller");
            });

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ObtenerPrecipitacionDiariaAsync(
                    -34.6, -58.38, hoy.AddDays(-1), hoy.AddDays(-1), cts.Token));
            Assert.Single(factory.RequestUris);
        }

        // ============================================================
        // ObtenerPronosticoAsync
        // ============================================================

        [Theory]
        [InlineData(null, -58.38)]
        [InlineData(-34.6, null)]
        [InlineData(null, null)]
        public async Task ObtenerPronosticoAsync_SinCoordenadas_DevuelveNullSinLlamarApi(
            double? latitud, double? longitud)
        {
            // Arrange
            var (service, factory) = CreateService("{}");

            // Act
            var result = await service.ObtenerPronosticoAsync(latitud, longitud);

            // Assert
            Assert.Null(result);
            Assert.Equal(0, factory.CreateClientCalls);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_HttpOk_ParseaRespuestaYUsaUrlEsperada()
        {
            // Arrange
            const string json = """
            {
              "latitude": -34.6,
              "longitude": -58.38,
              "generationtime_ms": 0.123,
              "utc_offset_seconds": -10800,
              "timezone": "America/Argentina/Buenos_Aires",
              "timezone_abbreviation": "-03",
              "elevation": 25.0,
              "current_units": { "temperature_2m": "C" },
              "current": {
                "time": "2026-12-20T12:00",
                "interval": 900,
                "temperature_2m": 25.5,
                "relative_humidity_2m": 60,
                "apparent_temperature": 26.5,
                "precipitation": 0.0,
                "weather_code": 2
              },
              "daily_units": { "temperature_2m_max": "C" },
              "daily": {
                "time": ["2026-12-20", "2026-12-21", "2026-12-22"],
                "temperature_2m_max": [30.1, 31.2, 29.3],
                "temperature_2m_min": [18.1, 19.2, 17.3],
                "temperature_2m_mean": [24.1, 25.2, 23.3],
                "precipitation_sum": [0.0, 2.4, 5.6],
                "precipitation_probability_max": [10, 60, 80]
              }
            }
            """;

            var (service, factory) = CreateService(json);

            // Act
            var data = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.NotNull(data);
            Assert.Equal(-34.6, data!.Latitude);
            Assert.Equal(-58.38, data.Longitude);
            Assert.Equal(0.123, data.GenerationTimeMs);
            Assert.Equal(-10800, data.UtcOffsetSeconds);
            Assert.Equal("America/Argentina/Buenos_Aires", data.Timezone);
            Assert.Equal("-03", data.TimezoneAbbreviation);
            Assert.Equal(25.0, data.Elevation);
            Assert.NotNull(data.CurrentUnits);
            Assert.NotNull(data.DailyUnits);

            Assert.NotNull(data.Current);
            Assert.Equal("2026-12-20T12:00", data.Current!.Time);
            Assert.Equal(900, data.Current.Interval);
            Assert.Equal(25.5, data.Current.Temperature2m);
            Assert.Equal(60, data.Current.RelativeHumidity2m);
            Assert.Equal(26.5, data.Current.ApparentTemperature);
            Assert.Equal(0.0, data.Current.Precipitation);
            Assert.Equal(2, data.Current.WeatherCode);

            Assert.NotNull(data.Daily);
            Assert.Equal(3, data.Daily!.Time!.Count);
            Assert.Equal(30.1, data.Daily.Temperature2mMax![0]);
            Assert.Equal(18.1, data.Daily.Temperature2mMin![0]);
            Assert.Equal(24.1, data.Daily.Temperature2mMean![0]);
            Assert.Equal(2.4, data.Daily.PrecipitationSum![1]);
            Assert.Equal(60, data.Daily.PrecipitationProbabilityMax![1]);

            Assert.Single(factory.RequestUris);
            Assert.Equal(
                "https://api.open-meteo.com/v1/forecast?latitude=-34.6000&longitude=-58.3800&current=temperature_2m,relative_humidity_2m,apparent_temperature,precipitation,weather_code&daily=temperature_2m_max,temperature_2m_min,temperature_2m_mean,precipitation_sum,precipitation_probability_max&timezone=auto&forecast_days=3",
                factory.RequestUris[0].OriginalString);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_UsaBaseUrlConfigurada()
        {
            // Arrange
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["OpenMeteo:BaseUrl"] = "https://custom.openmeteo.test"
                })
                .Build();
            var (service, factory) = CreateService("{}", configuration: configuration);

            // Act
            var result = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.NotNull(result);
            Assert.Single(factory.RequestUris);
            Assert.StartsWith("https://custom.openmeteo.test/v1/forecast?", factory.RequestUris[0].OriginalString);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_Http400_DevuelveNullSinReintentar()
        {
            // Arrange
            var (service, factory) = CreateService("{}", HttpStatusCode.BadRequest);

            // Act
            var result = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.Null(result);
            Assert.Single(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_500Persistente_ReintentaTresVecesYDevuelveNull()
        {
            // Arrange
            var (service, factory) = CreateService(
                "{}", HttpStatusCode.InternalServerError, retryAfter: "0");

            // Act
            var result = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.Null(result);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_429LuegoOk_ReintentaYDevuelveRespuesta()
        {
            // Arrange
            var intentos = 0;
            var (service, factory) = CreateService((_, _) =>
            {
                intentos++;
                return Task.FromResult(intentos == 1
                    ? JsonResponse("{}", HttpStatusCode.TooManyRequests, retryAfter: "0")
                    : JsonResponse("{\"timezone\":\"America/Argentina/Buenos_Aires\"}"));
            });

            // Act
            var result = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.NotNull(result);
            Assert.Equal("America/Argentina/Buenos_Aires", result!.Timezone);
            Assert.Equal(2, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_ExcepcionDeRedPersistente_ReintentaTresVecesYDevuelveNull()
        {
            // Arrange
            var (service, factory) = CreateService((_, _) => throw new HttpRequestException("network down"));

            // Act
            var result = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.Null(result);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_JsonInvalido_DevuelveNull()
        {
            // Arrange
            var (service, factory) = CreateService("esto no es json");

            // Act
            var result = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.Null(result);
            Assert.Single(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_TaskCanceledTransitorioPersistente_ReintentaTresVecesYDevuelveNull()
        {
            // Arrange
            var (service, factory) = CreateService((_, _) => throw new TaskCanceledException("timeout simulado"));

            // Act
            var result = await service.ObtenerPronosticoAsync(-34.6, -58.38);

            // Assert
            Assert.Null(result);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_TokenCancelado_NoLlamaAlHandlerNiReintenta()
        {
            // Arrange
            var (service, factory) = CreateService("{}");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ObtenerPronosticoAsync(-34.6, -58.38, cts.Token));
            Assert.Empty(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPronosticoAsync_CancelacionDelCallerDuranteRequest_NoReintenta()
        {
            // Arrange
            using var cts = new CancellationTokenSource();
            var (service, factory) = CreateService((_, _) =>
            {
                cts.Cancel();
                throw new TaskCanceledException("cancelado por el caller");
            });

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ObtenerPronosticoAsync(-34.6, -58.38, cts.Token));
            Assert.Single(factory.RequestUris);
        }
    }
}
