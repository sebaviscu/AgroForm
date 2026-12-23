using AgroForm.Business.Contracts;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Job periódico que evalúa vencimientos, gracia y suspensión de
    /// suscripciones de Mercado Pago. El intervalo se configura por
    /// MercadoPago:VigenciaCheckMinutos (default 60).
    /// </summary>
    public class SuscripcionVigenciaBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<SuscripcionVigenciaBackgroundService> _logger;

        public SuscripcionVigenciaBackgroundService(
            IServiceScopeFactory scopeFactory,
            IConfiguration configuration,
            ILogger<SuscripcionVigenciaBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var minutos = LeerEntero("MercadoPago:VigenciaCheckMinutos", 60, 1, 1440);
            var esperaInicial = LeerEntero("MercadoPago:VigenciaCheckInicialSegundos", 30, 0, 3600);

            try
            {
                if (esperaInicial > 0)
                    await Task.Delay(TimeSpan.FromSeconds(esperaInicial), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutos));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var servicio = scope.ServiceProvider.GetRequiredService<ISuscripcionVigenciaService>();
                    var cambios = await servicio.EvaluarVencimientosAsync(stoppingToken);
                    if (cambios > 0)
                        _logger.LogInformation("Vigencia de suscripciones: {Cambios} licencia(s) actualizada(s).", cambios);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error en el job de vigencia de suscripciones");
                }

                try
                {
                    await timer.WaitForNextTickAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private int LeerEntero(string clave, int porDefecto, int minimo, int maximo)
        {
            if (int.TryParse(_configuration[clave], out var valor))
                return Math.Clamp(valor, minimo, maximo);
            return porDefecto;
        }
    }
}
