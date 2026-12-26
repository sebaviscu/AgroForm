using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Cliente compartido para la API de Open-Meteo (pronóstico actual y precipitación diaria).
    /// </summary>
    public interface IOpenMeteoService
    {
        // Reemplaza la llamada actual de ReportService (forecast actual + diario)
        Task<OpenMeteoResponse?> ObtenerPronosticoAsync(double? latitud, double? longitud, CancellationToken cancellationToken = default);

        // Precipitación diaria (mm) para [desde, hasta] en America/Argentina/Buenos_Aires
        Task<OperationResult<List<PrecipitacionDiariaDto>>> ObtenerPrecipitacionDiariaAsync(
            double latitud, double longitud, DateTime desde, DateTime hasta, CancellationToken cancellationToken = default);

        // Pronóstico extendido para alertas: diario (helada/lluvia/viento) y horario
        // (temperatura/humedad para estimar ΔT). Devolución por defecto null para
        // mantener compatibilidad con implementaciones existentes.
        Task<OpenMeteoResponse?> ObtenerPronosticoAlertasAsync(
            double? latitud, double? longitud, CancellationToken cancellationToken = default)
            => Task.FromResult<OpenMeteoResponse?>(null);
    }
}
