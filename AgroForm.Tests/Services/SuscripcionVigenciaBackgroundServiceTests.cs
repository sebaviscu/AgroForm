using AgroForm.Business.Contracts;
using AgroForm.Web.Utilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class SuscripcionVigenciaBackgroundServiceTests
    {
        private sealed class ServicioTestable : SuscripcionVigenciaBackgroundService
        {
            public ServicioTestable(
                IServiceScopeFactory scopeFactory,
                IConfiguration configuration,
                ILogger<SuscripcionVigenciaBackgroundService> logger)
                : base(scopeFactory, configuration, logger)
            {
            }

            public Task EjecutarAsync(CancellationToken cancellationToken)
                => ExecuteAsync(cancellationToken);
        }

        private static IConfiguration Config(string inicial, string minutos)
            => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["MercadoPago:VigenciaCheckInicialSegundos"] = inicial,
                    ["MercadoPago:VigenciaCheckMinutos"] = minutos
                })
                .Build();

        private static IServiceScopeFactory CrearScopeFactory(ISuscripcionVigenciaService servicio)
        {
            var provider = new Mock<IServiceProvider>();
            provider.Setup(p => p.GetService(typeof(ISuscripcionVigenciaService))).Returns(servicio);
            var scope = new Mock<IServiceScope>();
            scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
            var factory = new Mock<IServiceScopeFactory>();
            factory.Setup(f => f.CreateScope()).Returns(scope.Object);
            return factory.Object;
        }

        private static ServicioTestable Crear(
            ISuscripcionVigenciaService servicio,
            string inicial,
            string minutos,
            ILogger<SuscripcionVigenciaBackgroundService>? logger = null)
            => new(CrearScopeFactory(servicio), Config(inicial, minutos),
                logger ?? Mock.Of<ILogger<SuscripcionVigenciaBackgroundService>>());

        [Fact]
        public async Task ExecuteAsync_EjecutaUnaVezYRegistraCambios_HastaCancelar()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<ISuscripcionVigenciaService>();
            servicio.Setup(s => s.EvaluarVencimientosAsync(It.IsAny<CancellationToken>()))
                .Callback(() => cts.Cancel())
                .ReturnsAsync(2);
            var logger = new Mock<ILogger<SuscripcionVigenciaBackgroundService>>();
            var background = Crear(servicio.Object, "0", "1", logger.Object);

            await background.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            servicio.Verify(s => s.EvaluarVencimientosAsync(It.IsAny<CancellationToken>()), Times.Once);
            logger.Verify(l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("licencia")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }

        [Fact]
        public async Task ExecuteAsync_EsperaInicialCancelada_SaleSinEjecutar()
        {
            var servicio = new Mock<ISuscripcionVigenciaService>();
            var background = Crear(servicio.Object, "60", "60");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await background.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            servicio.Verify(s => s.EvaluarVencimientosAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ExecuteAsync_ErrorDelServicio_SeRegistraYNoCortaElJob()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<ISuscripcionVigenciaService>();
            servicio.Setup(s => s.EvaluarVencimientosAsync(It.IsAny<CancellationToken>()))
                .Callback(() => cts.Cancel())
                .ThrowsAsync(new InvalidOperationException("falla simulada"));
            var logger = new Mock<ILogger<SuscripcionVigenciaBackgroundService>>();
            var background = Crear(servicio.Object, "0", "1", logger.Object);

            await background.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            logger.Verify(l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<InvalidOperationException>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }

        [Fact]
        public async Task ExecuteAsync_CancelacionDuranteEvaluacion_SaleLimpiamente()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<ISuscripcionVigenciaService>();
            servicio.Setup(s => s.EvaluarVencimientosAsync(It.IsAny<CancellationToken>()))
                .Callback(() => cts.Cancel())
                .ThrowsAsync(new OperationCanceledException());
            var background = Crear(servicio.Object, "0", "1");

            await background.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            servicio.Verify(s => s.EvaluarVencimientosAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData("no-numero", "no-numero")]
        [InlineData("999999", "-5")]
        public async Task ExecuteAsync_ConfiguracionInvalidaOExtrema_UsaDefaultOClampYSaleAlCancelar(string inicial, string minutos)
        {
            var servicio = new Mock<ISuscripcionVigenciaService>();
            var background = Crear(servicio.Object, inicial, minutos);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await background.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            servicio.Verify(s => s.EvaluarVencimientosAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
