using AgroForm.Model;
using AgroForm.Business.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AgroForm.Business.Contracts
{
    public interface ICampaniaService : IServiceBase<Campania>
    {
        Task<OperationResult<Campania>> GetCurrent();
        Task<OperationResult<Campania>> GetCurrentByLicencia(int? idLicencia);
        Task<OperationResult<Campania>> IniciarCampania(int id);
        Task<OperationResult<bool>> FinalizarCampaña(int id);
        Task<OperationResult<Campania>> ActualizarConLotesAsync(int id, Campania entity, IReadOnlyCollection<Lote>? lotes);
    }
}
