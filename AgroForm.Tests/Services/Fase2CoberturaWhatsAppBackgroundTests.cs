using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    /// <summary>
    /// Cobertura Ola E del job periodico WhatsAppWebhookBackgroundService:
    /// feature flag, log de actividad/errores y salida controlada por cancelacion.
    /// </summary>
    public class Fase2CoberturaWhatsAppBackgroundTests
    {
        private sealed class TestableService : WhatsAppWebhookBackgroundService
        {
            public TestableService(
                IServiceScopeFactory scopeFactory,
                IConfiguration configuration,
                ILogger<WhatsAppWebhookBackgroundService> logger)
                : base(scopeFactory, configuration, logger)
            {
            }

            public Task EjecutarAsync(CancellationToken cancellationToken)
                => ExecuteAsync(cancellationToken);
        }

        private static IConfiguration Config(params (string Key, string? Value)[] pares)
        {
            var dict = new Dictionary<string, string?>();
            foreach (var par in pares)
                dict[par.Key] = par.Value;
            return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        }

        private static (TestableService Job, Mock<IWhatsAppService> Service, ListLogger<WhatsAppWebhookBackgroundService> Logger, Mock<IServiceScopeFactory> ScopeFactory)
            Crear(IConfiguration config, bool usarScopeReal = true)
        {
            var logger = new ListLogger<WhatsAppWebhookBackgroundService>();
            var service = new Mock<IWhatsAppService>();
            IServiceScopeFactory scopeFactory;

            if (usarScopeReal)
            {
                var services = new ServiceCollection();
                services.AddSingleton(service.Object);
                scopeFactory = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
            }
            else
            {
                var mockScopeFactory = new Mock<IServiceScopeFactory>(MockBehavior.Strict);
                return (new TestableService(mockScopeFactory.Object, config, logger), service, logger, mockScopeFactory);
            }

            return (new TestableService(scopeFactory, config, logger), service, logger, null!);
        }

        [Fact]
        public async Task ExecuteAsync_Deshabilitado_RetornaSinCrearScopeNiLlamarServicio()
        {
            var config = Config(("WhatsApp:Habilitado", "false"));
            var (job, service, logger, scopeFactory) = Crear(config, usarScopeReal: false);

            await job.EjecutarAsync(CancellationToken.None);

            Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Information
                && e.Mensaje.Contains("deshabilitado", StringComparison.OrdinalIgnoreCase));
            scopeFactory.Verify(s => s.CreateScope(), Times.Never);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EjecutarCicloAsync_DeshabilitadoONoConfigurado_NoLlamaAlServicio()
        {
            var service = new Mock<IWhatsAppService>(MockBehavior.Strict);
            var services = new ServiceCollection();
            services.AddSingleton(service.Object);
            var scopeFactory = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

            foreach (var config in new[]
                     {
                         Config(("WhatsApp:Habilitado", "false")),
                         Config(("WhatsApp:Habilitado", "no-es-bool")),
                         Config()
                     })
            {
                var logger = new ListLogger<WhatsAppWebhookBackgroundService>();
                var job = new TestableService(scopeFactory, config, logger);

                await job.EjecutarCicloAsync();

                Assert.Empty(logger.Entradas);
            }

            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EjecutarCicloAsync_ResultadoExitosoConActividad_RegistraInformationConConteos()
        {
            var config = Config(("WhatsApp:Habilitado", "true"));
            var (job, service, logger, _) = Crear(config);
            service.Setup(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.SuccessResult(new ResultadoWebhookDto
                {
                    MensajesRecibidos = 4,
                    Procesados = 2,
                    Errores = 1,
                    Omitidos = 1,
                    Duplicados = 0
                }));

            await job.EjecutarCicloAsync();

            var entrada = Assert.Single(logger.Entradas);
            Assert.Equal(LogLevel.Information, entrada.Nivel);
            Assert.Contains("recibidos=4", entrada.Mensaje);
            Assert.Contains("procesados=2", entrada.Mensaje);
            Assert.Contains("errores=1", entrada.Mensaje);
            service.Verify(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task EjecutarCicloAsync_SinActividadONull_NoRegistraInformation()
        {
            var config = Config(("WhatsApp:Habilitado", "true"));
            var (job, service, logger, _) = Crear(config);

            service.Setup(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.SuccessResult(new ResultadoWebhookDto
                {
                    MensajesRecibidos = 0
                }));
            await job.EjecutarCicloAsync();
            Assert.Empty(logger.Entradas);

            service.Setup(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.SuccessResult(null!));
            await job.EjecutarCicloAsync();
            Assert.Empty(logger.Entradas);
        }

        [Fact]
        public async Task EjecutarCicloAsync_ResultadoFallido_RegistraWarningConError()
        {
            var config = Config(("WhatsApp:Habilitado", "true"));
            var (job, service, logger, _) = Crear(config);
            service.Setup(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.Failure(
                    "No se pudo procesar la cola del webhook.", "DATABASE_ERROR"));

            await job.EjecutarCicloAsync();

            var entrada = Assert.Single(logger.Entradas);
            Assert.Equal(LogLevel.Warning, entrada.Nivel);
            Assert.Contains("No se pudo procesar la cola del webhook.", entrada.Mensaje);
        }

        [Fact]
        public async Task ExecuteAsync_Habilitado_ConErrorEnCiclo_LoggeaErrorYTerminaAlCancelar()
        {
            var config = Config(
                ("WhatsApp:Habilitado", "true"),
                ("WhatsApp:WebhookJobSegundos", "60"));
            var (job, service, logger, _) = Crear(config);
            service.Setup(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("fallo simulado"));

            using var cts = new CancellationTokenSource();
            var tarea = job.EjecutarAsync(cts.Token);
            await Task.Delay(50);
            cts.Cancel();
            await tarea;

            Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Error
                && e.Mensaje.Contains("Error en el job de webhook de WhatsApp", StringComparison.Ordinal));
            service.Verify(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ExecuteAsync_Habilitado_EjecutaPrimerCicloYRespetaCancelacion()
        {
            var config = Config(
                ("WhatsApp:Habilitado", "true"),
                ("WhatsApp:WebhookJobSegundos", "1"));
            var (job, service, logger, _) = Crear(config);
            service.Setup(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()))
                .ReturnsAsync(OperationResult<ResultadoWebhookDto>.SuccessResult(new ResultadoWebhookDto
                {
                    MensajesRecibidos = 1,
                    Procesados = 1
                }));

            using var cts = new CancellationTokenSource();
            var tarea = job.EjecutarAsync(cts.Token);
            await Task.Delay(50);
            cts.Cancel();
            await tarea;

            service.Verify(s => s.ProcesarPendientesAsync(20, It.IsAny<CancellationToken>()), Times.AtLeastOnce);
            Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Information
                && e.Mensaje.Contains("procesados=1", StringComparison.Ordinal));
        }
    }
}
