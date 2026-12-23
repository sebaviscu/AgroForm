using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Ventas e ingresos reales de granos por campaña/cultivo/lote. Los importes
    /// se calculan siempre en el servidor (moneda y cotización oficial) y las
    /// ventas se anulan con auditoría, sin borrado físico.
    /// </summary>
    public interface IVentaGranoService : IServiceBase<VentaGrano>
    {
        Task<OperationResult<List<VentaGrano>>> ListarAsync(int? idCampania = null);
        Task<OperationResult> AnularAsync(int id, string? motivo);
        Task<OperationResult<VentaGranoResumenDto>> ObtenerResumenAsync(int? idCampania = null);
    }
}
