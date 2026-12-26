using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Job periódico de evaluación de alertas. Configuración:
    /// Alertas:Habilitado, Alertas:CheckMinutos, Alertas:HoraEvaluacion y
    /// Alertas:Timezone (default America/Argentina/Buenos_Aires).
    /// </summary>
    public class AlertasBackgroundService : BackgroundService
    {
        private const string TimezoneDefault = "America/Argentina/Buenos_Aires";

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<AlertasBackgroundService> _logger;
        private readonly ITenantScopeAccessor _tenantAccessor;

        public AlertasBackgroundService(
            IServiceScopeFactory scopeFactory,
            IConfiguration configuration,
            ILogger<AlertasBackgroundService> logger,
            ITenantScopeAccessor tenantAccessor)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
            _tenantAccessor = tenantAccessor;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!LeerBool("Alertas:Habilitado", false))
            {
                _logger.LogInformation("Job de alertas deshabilitado por configuración (Alertas:Habilitado=false).");
                return;
            }

            var minutos = Math.Clamp(LeerEntero("Alertas:CheckMinutos", 30), 1, 1440);

            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutos));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await EjecutarCicloAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error en el job de alertas");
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

        public async Task EjecutarCicloAsync(CancellationToken cancellationToken = default, DateTime? ahora = null)
        {
            if (!LeerBool("Alertas:Habilitado", false))
                return;

            var momento = ahora ?? ObtenerHoraLocal();
            if (!DebeEjecutarPorHora(momento))
            {
                _logger.LogInformation("Job de alertas fuera de la hora configurada; se omite la corrida.");
                return;
            }

            List<int> licencias;
            using (var _ = _tenantAccessor.BeginSystemScope("job de alertas: licencias activas"))
            using (var scope = _scopeFactory.CreateScope())
            {
                var servicio = scope.ServiceProvider.GetRequiredService<IAlertasService>();
                var result = await servicio.ListarLicenciasActivasAsync(cancellationToken);
                if (!result.Success)
                {
                    _logger.LogError("No se pudieron listar las licencias activas para alertas: {Error}", result.ErrorMessage);
                    return;
                }
                licencias = result.Data ?? new List<int>();
            }

            var totalEnviadas = 0;
            foreach (var idLicencia in licencias.Distinct().OrderBy(id => id))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var servicio = scope.ServiceProvider.GetRequiredService<IAlertasService>();
                    var resultado = await servicio.EvaluarLicenciaAsync(idLicencia, momento, cancellationToken);
                    if (!resultado.Success)
                    {
                        _logger.LogWarning("No se pudieron evaluar alertas de la licencia {IdLicencia}: {Error}",
                            idLicencia, resultado.ErrorMessage);
                        continue;
                    }
                    totalEnviadas += resultado.Data?.AlertasEnviadas ?? 0;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al evaluar alertas de la licencia {IdLicencia}", idLicencia);
                }
            }

            _logger.LogInformation("Alertas evaluadas en {Licencias} licencia(s): {Enviadas} alerta(s) enviada(s).",
                licencias.Count, totalEnviadas);
        }

        internal static bool DebeEjecutarPorHoraConfigurada(DateTime ahora, string? horaEvaluacion)
        {
            if (string.IsNullOrWhiteSpace(horaEvaluacion))
                return true;
            var texto = horaEvaluacion.Trim();
            if (TimeSpan.TryParseExact(texto, new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out var hora))
                return ahora.Hour == hora.Hours && ahora.Minute == hora.Minutes;
            if (int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var entero) && entero >= 0 && entero <= 23)
                return ahora.Hour == entero;
            return true;
        }

        private bool DebeEjecutarPorHora(DateTime ahora)
            => DebeEjecutarPorHoraConfigurada(ahora, _configuration["Alertas:HoraEvaluacion"]);

        private DateTime ObtenerHoraLocal()
        {
            var tz = (_configuration["Alertas:Timezone"] ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(tz))
                tz = TimezoneDefault;
            try
            {
                var zona = TimeZoneInfo.FindSystemTimeZoneById(tz);
                return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zona);
            }
            catch (Exception)
            {
                return TimeHelper.GetArgentinaTime();
            }
        }

        private bool LeerBool(string clave, bool porDefecto)
            => bool.TryParse(_configuration[clave], out var valor) ? valor : porDefecto;

        private int LeerEntero(string clave, int porDefecto)
            => int.TryParse(_configuration[clave], out var valor) ? valor : porDefecto;
    }
}
