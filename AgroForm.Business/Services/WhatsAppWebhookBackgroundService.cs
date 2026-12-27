using AgroForm.Business.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Job periódico que procesa la cola persistente del webhook de WhatsApp.
    /// El webhook sólo encola y responde rápido; este worker reintenta los
    /// mensajes pendientes/vencidos con el límite configurado en
    /// WhatsApp:WebhookMaxIntentos. Config: WhatsApp:Habilitado,
    /// WhatsApp:WebhookJobSegundos.
    /// </summary>
    public class WhatsAppWebhookBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<WhatsAppWebhookBackgroundService> _logger;

        public WhatsAppWebhookBackgroundService(
            IServiceScopeFactory scopeFactory,
            IConfiguration configuration,
            ILogger<WhatsAppWebhookBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!LeerBool("WhatsApp:Habilitado", false))
            {
                _logger.LogInformation("Job de webhook WhatsApp deshabilitado por configuración (WhatsApp:Habilitado=false).");
                return;
            }

            var segundos = LeerEntero("WhatsApp:WebhookJobSegundos", 5, 1, 300);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(segundos));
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
                    _logger.LogError(ex, "Error en el job de webhook de WhatsApp");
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

        public async Task EjecutarCicloAsync(CancellationToken cancellationToken = default)
        {
            if (!LeerBool("WhatsApp:Habilitado", false))
                return;

            using var scope = _scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IWhatsAppService>();
            var resultado = await service.ProcesarPendientesAsync(20, cancellationToken);
            if (!resultado.Success)
            {
                _logger.LogWarning(
                    "No se pudo procesar la cola del webhook de WhatsApp: {Error}",
                    resultado.ErrorMessage);
                return;
            }

            var data = resultado.Data;
            if (data != null
                && (data.Procesados > 0 || data.Errores > 0 || data.Omitidos > 0 || data.Duplicados > 0))
            {
                _logger.LogInformation(
                    "Cola webhook WhatsApp procesada: recibidos={Recibidos}, procesados={Procesados}, omitidos={Omitidos}, duplicados={Duplicados}, errores={Errores}.",
                    data.MensajesRecibidos,
                    data.Procesados,
                    data.Omitidos,
                    data.Duplicados,
                    data.Errores);
            }
        }

        private bool LeerBool(string clave, bool porDefecto)
            => bool.TryParse(_configuration[clave], out var valor) ? valor : porDefecto;

        private int LeerEntero(string clave, int porDefecto, int min, int max)
            => int.TryParse(_configuration[clave], out var valor)
                ? Math.Clamp(valor, min, max)
                : porDefecto;
    }
}
