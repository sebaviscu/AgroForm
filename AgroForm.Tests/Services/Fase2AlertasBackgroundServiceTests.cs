using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class Fase2AlertasBackgroundServiceTests
    {
        private sealed class ServicioTestable : AlertasBackgroundService
        {
            public ServicioTestable(
                IServiceScopeFactory scopeFactory,
                IConfiguration configuration,
                ILogger<AlertasBackgroundService> logger,
                ITenantScopeAccessor tenantAccessor)
                : base(scopeFactory, configuration, logger, tenantAccessor)
            {
            }

            public Task EjecutarAsync(CancellationToken cancellationToken)
                => ExecuteAsync(cancellationToken);
        }

        private static IConfiguration Config(Dictionary<string, string?> valores)
            => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

        private static IServiceScopeFactory CrearScopeFactory(
            IAlertasService servicio,
            List<IServiceScope>? scopes = null)
        {
            var provider = new Mock<IServiceProvider>();
            provider.Setup(p => p.GetService(typeof(IAlertasService))).Returns(servicio);
            var scope = new Mock<IServiceScope>();
            scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
            var factory = new Mock<IServiceScopeFactory>();
            factory.Setup(f => f.CreateScope()).Returns(() =>
            {
                var nueva = new Mock<IServiceScope>();
                nueva.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
                scopes?.Add(nueva.Object);
                return nueva.Object;
            });
            return factory.Object;
        }

        private static AlertasBackgroundService Crear(
            IAlertasService servicio,
            Dictionary<string, string?> config,
            ITenantScopeAccessor? accessor = null,
            ILogger<AlertasBackgroundService>? logger = null,
            List<IServiceScope>? scopes = null)
            => new AlertasBackgroundService(
                CrearScopeFactory(servicio, scopes),
                Config(config),
                logger ?? Mock.Of<ILogger<AlertasBackgroundService>>(),
                accessor ?? new TenantScopeAccessor());

        [Fact]
        public async Task EjecutarCiclo_HabilitadoFalse_NoHaceNada()
        {
            var servicio = new Mock<IAlertasService>(MockBehavior.Strict);
            var background = Crear(servicio.Object, new Dictionary<string, string?>
            {
                ["Alertas:Habilitado"] = "false"
            });

            await background.EjecutarCicloAsync(CancellationToken.None);

            servicio.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EjecutarCiclo_HoraNoAlcanzada_NoListaNiEvalua()
        {
            var servicio = new Mock<IAlertasService>(MockBehavior.Strict);
            var background = Crear(servicio.Object, new Dictionary<string, string?>
            {
                ["Alertas:Habilitado"] = "true",
                ["Alertas:HoraEvaluacion"] = "07:00"
            });

            await background.EjecutarCicloAsync(CancellationToken.None, new DateTime(2026, 7, 10, 6, 59, 0));

            servicio.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task EjecutarCiclo_IteraLicenciasAisladasConSystemScopeAcotado()
        {
            var accessor = new TenantScopeAccessor { Default = new TenantScope(1, 1, 1, "test", false) };
            var servicio = new Mock<IAlertasService>();
            var momento = new DateTime(2026, 7, 10, 8, 0, 0);
            var dentroDeScope = new List<bool>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .Callback(() => dentroDeScope.Add(accessor.Current?.EsScopeSistema == true))
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<List<int>>.SuccessResult(new List<int> { 2, 1, 2 }));
            var evaluadas = new List<(int Id, DateTime? Fecha)>();
            servicio.Setup(s => s.EvaluarLicenciaAsync(It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                .Callback<int, DateTime?, CancellationToken>((id, fecha, _) =>
                {
                    dentroDeScope.Add(accessor.Current?.EsScopeSistema == true);
                    evaluadas.Add((id, fecha));
                })
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<ResultadoEvaluacionAlertasDto>.SuccessResult(
                    new ResultadoEvaluacionAlertasDto { AlertasEnviadas = 1 }));
            var logger = new Mock<ILogger<AlertasBackgroundService>>();
            var scopes = new List<IServiceScope>();
            var background = Crear(servicio.Object, new Dictionary<string, string?>
            {
                ["Alertas:Habilitado"] = "true",
                ["Alertas:CheckMinutos"] = "5"
            }, accessor, logger.Object, scopes);

            await background.EjecutarCicloAsync(CancellationToken.None, momento);

            Assert.Equal(new[] { 1, 2 }, evaluadas.Select(e => e.Id).ToArray());
            Assert.All(evaluadas, e => Assert.Equal(momento, e.Fecha));
            Assert.True(dentroDeScope[0]); // listado dentro de system scope
            Assert.All(dentroDeScope.Skip(1), system => Assert.False(system)); // evaluación fuera del scope del job
            Assert.False(accessor.Current?.EsScopeSistema ?? false);
            Assert.Equal(3, scopes.Count); // listado + una por licencia
            logger.Verify(l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("licencia")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }

        [Fact]
        public async Task EjecutarCiclo_ListarFalla_NoEvaluaYRegistraError()
        {
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<List<int>>.Failure("db caida", "DATABASE_ERROR"));
            var logger = new Mock<ILogger<AlertasBackgroundService>>();
            var background = Crear(servicio.Object, new Dictionary<string, string?>
            {
                ["Alertas:Habilitado"] = "true"
            }, logger: logger.Object);

            await background.EjecutarCicloAsync(CancellationToken.None, new DateTime(2026, 7, 10, 8, 0, 0));

            servicio.Verify(s => s.EvaluarLicenciaAsync(It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Never);
            logger.Verify(l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }

        [Fact]
        public async Task EjecutarCiclo_LicenciaFallidaOExcepcion_ContinuaConLasDemas()
        {
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<List<int>>.SuccessResult(new List<int> { 1, 2, 3 }));
            servicio.Setup(s => s.EvaluarLicenciaAsync(1, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<ResultadoEvaluacionAlertasDto>.Failure("falla", "DATABASE_ERROR"));
            servicio.Setup(s => s.EvaluarLicenciaAsync(2, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("boom"));
            servicio.Setup(s => s.EvaluarLicenciaAsync(3, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<ResultadoEvaluacionAlertasDto>.SuccessResult(
                    new ResultadoEvaluacionAlertasDto { AlertasEnviadas = 2 }));
            var logger = new Mock<ILogger<AlertasBackgroundService>>();
            var background = Crear(servicio.Object, new Dictionary<string, string?>
            {
                ["Alertas:Habilitado"] = "true"
            }, logger: logger.Object);

            await background.EjecutarCicloAsync(CancellationToken.None, new DateTime(2026, 7, 10, 8, 0, 0));

            servicio.Verify(s => s.EvaluarLicenciaAsync(3, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Once);
            logger.Verify(l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
            logger.Verify(l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<InvalidOperationException>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }

        [Fact]
        public async Task EjecutarCiclo_CancelacionDuranteEvaluacion_Propaga()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<List<int>>.SuccessResult(new List<int> { 1 }));
            servicio.Setup(s => s.EvaluarLicenciaAsync(1, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
                .Callback(() => cts.Cancel())
                .ThrowsAsync(new OperationCanceledException());
            var background = Crear(servicio.Object, new Dictionary<string, string?>
            {
                ["Alertas:Habilitado"] = "true"
            });

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                background.EjecutarCicloAsync(cts.Token, new DateTime(2026, 7, 10, 8, 0, 0)));
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public async Task EjecutarCiclo_SinHoraConfigurada_EjecutaSiempre(string? hora)
        {
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<List<int>>.SuccessResult(new List<int>()));
            var cfg = new Dictionary<string, string?> { ["Alertas:Habilitado"] = "true" };
            if (hora != null) cfg["Alertas:HoraEvaluacion"] = hora;
            var background = Crear(servicio.Object, cfg);

            await background.EjecutarCicloAsync(CancellationToken.None, new DateTime(2026, 7, 10, 3, 0, 0));

            servicio.Verify(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData("07:00", 6, 0, false)]
        [InlineData("07:00", 7, 0, true)]
        [InlineData("07:00", 8, 0, false)]
        [InlineData("7", 7, 1, true)]
        [InlineData("7", 6, 59, false)]
        [InlineData("7:30", 7, 29, false)]
        [InlineData("7:30", 7, 30, true)]
        [InlineData("invalida", 3, 0, true)]
        [InlineData("24", 3, 0, true)]
        [InlineData("-1", 3, 0, true)]
        public void DebeEjecutarPorHoraConfigurada_InterpretaFormatos(string hora, int h, int m, bool esperado)
        {
            Assert.Equal(esperado, AlertasBackgroundService.DebeEjecutarPorHoraConfigurada(new DateTime(2026, 7, 10, h, m, 0), hora));
        }

        [Fact]
        public async Task ExecuteAsync_HabilitadoFalse_SaleSinEjecutar()
        {
            var servicio = new Mock<IAlertasService>(MockBehavior.Strict);
            var background = Crear(servicio.Object, new Dictionary<string, string?>
            {
                ["Alertas:Habilitado"] = "false"
            });
            var testable = new ServicioTestable(
                CrearScopeFactory(servicio.Object),
                Config(new Dictionary<string, string?> { ["Alertas:Habilitado"] = "false" }),
                Mock.Of<ILogger<AlertasBackgroundService>>(),
                new TenantScopeAccessor());

            await testable.EjecutarAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
            servicio.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task ExecuteAsync_HabilitadoEjecutaCicloYPermaneceHastaCancelar()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .Callback(() => cts.Cancel())
                .ReturnsAsync(AgroForm.Business.Services.OperationResult<List<int>>.SuccessResult(new List<int>()));
            var testable = new ServicioTestable(
                CrearScopeFactory(servicio.Object),
                Config(new Dictionary<string, string?>
                {
                    ["Alertas:Habilitado"] = "true",
                    ["Alertas:CheckMinutos"] = "no-numero",
                    ["Alertas:Timezone"] = "America/Argentina/Buenos_Aires"
                }),
                Mock.Of<ILogger<AlertasBackgroundService>>(),
                new TenantScopeAccessor());

            await testable.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            servicio.Verify(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ExecuteAsync_ErrorEnCiclo_SeRegistraYEsperaCancelacion()
        {
            using var cts = new CancellationTokenSource();
            var servicio = new Mock<IAlertasService>();
            servicio.Setup(s => s.ListarLicenciasActivasAsync(It.IsAny<CancellationToken>()))
                .Callback(() => cts.Cancel())
                .ThrowsAsync(new InvalidOperationException("boom"));
            var logger = new Mock<ILogger<AlertasBackgroundService>>();
            var testable = new ServicioTestable(
                CrearScopeFactory(servicio.Object),
                Config(new Dictionary<string, string?>
                {
                    ["Alertas:Habilitado"] = "true",
                    ["Alertas:CheckMinutos"] = "1"
                }),
                logger.Object,
                new TenantScopeAccessor());

            await testable.EjecutarAsync(cts.Token).WaitAsync(TimeSpan.FromSeconds(5));

            logger.Verify(l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<InvalidOperationException>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.AtLeastOnce);
        }
    }
}
