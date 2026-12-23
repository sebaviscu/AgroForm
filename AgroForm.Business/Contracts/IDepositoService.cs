using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    public interface IDepositoService : IServiceBase<Deposito>
    {
        Task<OperationResult<Deposito>> ObtenerDepositoPredeterminadoAsync();
    }
}
