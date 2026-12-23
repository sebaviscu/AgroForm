using AgroForm.Model;
using AgroForm.Business.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AgroForm.Business.Contracts
{
    public interface ILoteService : IServiceBase<Lote>
    {
        Task<OperationResult<List<Lote>>> GetByIdCampoAsync(int idCampo);
        Task<OperationResult<List<Lote>>> GetByIds(List<int> idsLotes);

        /// <summary>
        /// Crea lotes nuevos asignándolos explícitamente a la campaña indicada
        /// (validada dentro de la licencia activa). Se usa al editar una campaña
        /// que no es la campaña activa del usuario, sin abrir mass assignment de
        /// IdCampania en el alta genérica.
        /// </summary>
        Task<OperationResult<List<Lote>>> CreateRangeForCampaniaAsync(List<Lote> entityList, int idCampania);
    }
}
