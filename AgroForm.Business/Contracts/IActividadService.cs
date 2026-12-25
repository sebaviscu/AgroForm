using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Business.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Contracts
{
    public interface IActividadService
    {
        Task<OperationResult<List<LaborDTO>>> GetLaboresByAsync(int? IdCampania = null, int? IdLote = null, List<int> IdsLotes = null);
        [Obsolete("Usar GetLaboresByAsync (el nuevo que ejecuta el SP) en su lugar.")]
        Task<OperationResult<List<LaborDTO>>> GetLaboresByAsyncLegacy(int? IdCampania = null, int? IdLote = null, List<int> IdsLotes = null);
        Task<OperationResult<bool>> SaveActividadAsync(List<ILabor> actividades);
        Task DeteleActividadAsync(int idActividad, TipoActividadEnum IdTipoActividad);
        Task<OperationResult> EliminarActividadAsync(int idActividad, TipoActividadEnum idTipoActividad);
        Task<object> GetLaboresByAsync(int idActividad, TipoActividadEnum idTipoActividad);
        Task<OperationResult<ILabor>> UpdateActividadAsync(ILabor actividad);
        Task<OperationResult<List<Siembra>>> GetSiembrasAsync();
        Task<OperationResult<List<Acopio>>> GetAcopiosAsync();

    }
}
