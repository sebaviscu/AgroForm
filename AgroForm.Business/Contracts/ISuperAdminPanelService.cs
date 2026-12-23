using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Consola SuperAdmin: dashboard/KPIs, clientes/licencias, altas y
    /// activación, riesgo/morosos, métricas, ficha con notas/auditoría y
    /// eventos de webhook. Todas las lecturas/escrituras administrativas usan
    /// un scope de sistema explícito y exigen SuperAdmin.
    /// </summary>
    public interface ISuperAdminPanelService
    {
        Task<OperationResult<AdminDashboardDto>> ObtenerDashboardAsync();
        Task<OperationResult<List<AdminClienteDto>>> ObtenerClientesAsync(string? estado = null, string? plan = null, string? riesgo = null, string? texto = null);
        Task<OperationResult<AdminNuevasDto>> ObtenerNuevasAsync(int dias = 30);
        Task<OperationResult<List<AdminRiesgoItemDto>>> ObtenerRiesgoAsync();
        Task<OperationResult<AdminMetricasDto>> ObtenerMetricasAsync(int meses = 12);
        Task<OperationResult<string>> ExportarMetricasCsvAsync(int meses = 12);
        Task<OperationResult<AdminFichaDto>> ObtenerFichaAsync(int idLicencia);
        Task<OperationResult<List<AdminNotaDto>>> ListarNotasAsync(int idLicencia);
        Task<OperationResult<AdminNotaDto>> CrearNotaAsync(int idLicencia, string? contenido, bool importante);
        Task<OperationResult> ExtenderPruebaAsync(int idLicencia, int dias);
        Task<OperationResult> SuspenderAsync(int idLicencia, string? motivo);
        Task<OperationResult> ReactivarAsync(int idLicencia, string? motivo);
        Task<OperationResult<List<AdminEventoWebhookDto>>> ObtenerEventosWebhookAsync(string? estado = null, string? texto = null);
    }
}
