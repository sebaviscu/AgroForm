using System.Net;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class OpenMeteoServiceCoberturaExtraTests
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

        [Theory]
        [InlineData(null, -58.38)]
        [InlineData(-34.6, null)]
        [InlineData(null, null)]
        public async Task ObtenerPronosticoAlertasAsync_SinCoordenadas_DevuelveNullSinLlamarApi(
            double? latitud, double? longitud)
        {
            // Arrange
            var (service, factory) = CreateService("{}");

            // Act
            var result = await service.ObtenerPronosticoAlertasAsync(latitud, longitud);

            // Assert
            Assert.Null(result);
            Assert.Equal(0, factory.CreateClientCalls);
            Assert.Empty(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPronosticoAlertasAsync_HttpOk_DeserializaDiarioYHorarioYUsaUrlEsperada()
        {
            // Arrange
            const string json = """
            {
              "daily": {
                "time": ["2026-12-28", "2026-12-29"],
                "temperature_2m_min": [12.5, 13.5],
                "temperature_2m_max": [28.5, 29.5],
                "precipitation_sum": [0.0, 4.2],
                "precipitation_probability_max": [10, 70],
                "wind_speed_10m_max": [15.5, 22.0]
              },
              "hourly": {
                "time": ["2026-12-28T12:00", "2026-12-28T13:00"],
                "temperature_2m": [25.0, 26.0],
                "relative_humidity_2m": [55.0, 50.0],
                "wind_speed_10m": [10.0, 11.0]
              }
            }
            """;
            var (service, factory) = CreateService(json);

            // Act
            var data = await service.ObtenerPronosticoAlertasAsync(-34.6, -58.38);

            // Assert
            Assert.NotNull(data);
            Assert.NotNull(data!.Daily);
            Assert.Equal(2, data.Daily!.Time!.Count);
            Assert.Equal(12.5, data.Daily.Temperature2mMin![0]);
            Assert.Equal(29.5, data.Daily.Temperature2mMax![1]);
            Assert.Equal(4.2, data.Daily.PrecipitationSum![1]);
            Assert.Equal(70.0, data.Daily.PrecipitationProbabilityMax![1]);
            Assert.Equal(22.0, data.Daily.WindSpeed10mMax![1]);

            Assert.NotNull(data.Hourly);
            Assert.Equal(2, data.Hourly!.Time!.Count);
            Assert.Equal(25.0, data.Hourly.Temperature2m![0]!.Value);
            Assert.Equal(55.0, data.Hourly.RelativeHumidity2m![0]!.Value);
            Assert.Equal(11.0, data.Hourly.WindSpeed10m![1]!.Value);

            Assert.Single(factory.RequestUris);
            Assert.Equal(
                "https://api.open-meteo.com/v1/forecast?latitude=-34.6000&longitude=-58.3800&daily=temperature_2m_min,temperature_2m_max,precipitation_sum,precipitation_probability_max,wind_speed_10m_max&hourly=temperature_2m,relative_humidity_2m,wind_speed_10m&timezone=auto&forecast_days=3",
                factory.RequestUris[0].OriginalString);
        }

        [Fact]
        public async Task ObtenerPronosticoAlertasAsync_BaseUrlConfigurada_UsaEndpointConfigurado()
        {
            // Arrange
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["OpenMeteo:BaseUrl"] = "https://alertas.open-meteo.example.test/api/"
                })
                .Build();
            var (service, factory) = CreateService("{\"timezone\":\"America/Argentina/Buenos_Aires\"}", configuration: configuration);

            // Act
            var data = await service.ObtenerPronosticoAlertasAsync(-34.6, -58.38);

            // Assert
            Assert.NotNull(data);
            Assert.Equal("America/Argentina/Buenos_Aires", data!.Timezone);
            Assert.Single(factory.RequestUris);
            Assert.StartsWith("https://alertas.open-meteo.example.test/api/v1/forecast?", factory.RequestUris[0].OriginalString);
        }

        [Theory]
        [InlineData(HttpStatusCode.BadRequest)]
        [InlineData(HttpStatusCode.NotFound)]
        public async Task ObtenerPronosticoAlertasAsync_HttpNoTransitorio_DevuelveNullSinReintentar(
            HttpStatusCode statusCode)
        {
            // Arrange
            var (service, factory) = CreateService("{}", statusCode);

            // Act
            var result = await service.ObtenerPronosticoAlertasAsync(-34.6, -58.38);

            // Assert
            Assert.Null(result);
            Assert.Single(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPronosticoAlertasAsync_TransitorioLuegoOk_ReintentaYDevuelveDatos()
        {
            // Arrange
            var intentos = 0;
            var (service, factory) = CreateService((_, _) =>
            {
                intentos++;
                return Task.FromResult(intentos == 1
                    ? JsonResponse("{}", HttpStatusCode.ServiceUnavailable, retryAfter: "0")
                    : JsonResponse("{\"timezone\":\"America/Argentina/Buenos_Aires\"}"));
            });

            // Act
            var result = await service.ObtenerPronosticoAlertasAsync(-34.6, -58.38);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(2, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPronosticoAlertasAsync_ErrorPersistente_ReintentaTresVecesYDevuelveNull()
        {
            // Arrange
            var (service, factory) = CreateService(
                "{}", HttpStatusCode.InternalServerError, retryAfter: "0");

            // Act
            var result = await service.ObtenerPronosticoAlertasAsync(-34.6, -58.38);

            // Assert
            Assert.Null(result);
            Assert.Equal(3, factory.RequestUris.Count);
        }

        [Fact]
        public async Task ObtenerPronosticoAlertasAsync_JsonInvalidoYExcepcion_DevuelvenNull()
        {
            // Arrange
            var (jsonInvalido, factoryInvalido) = CreateService("esto no es json");
            var (excepcion, factoryExcepcion) = CreateService((_, _) => throw new InvalidOperationException("boom"));

            // Act
            var rJson = await jsonInvalido.ObtenerPronosticoAlertasAsync(-34.6, -58.38);
            var rExc = await excepcion.ObtenerPronosticoAlertasAsync(-34.6, -58.38);

            // Assert
            Assert.Null(rJson);
            Assert.Single(factoryInvalido.RequestUris);
            Assert.Null(rExc);
            Assert.Single(factoryExcepcion.RequestUris);
        }

        [Fact]
        public async Task ObtenerPronosticoAlertasAsync_TokenCancelado_NoLlamaAlHandlerNiReintenta()
        {
            // Arrange
            var (service, factory) = CreateService("{}");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.ObtenerPronosticoAlertasAsync(-34.6, -58.38, cts.Token));
            Assert.Empty(factory.RequestUris);
        }

        [Fact]
        public async Task ObtenerPronosticoAlertasAsync_CancelacionDelCallerDuranteRequest_NoReintenta()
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
                service.ObtenerPronosticoAlertasAsync(-34.6, -58.38, cts.Token));
            Assert.Single(factory.RequestUris);
        }
    }
}
