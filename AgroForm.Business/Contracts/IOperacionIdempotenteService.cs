using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Controla la idempotencia de las operaciones que la PWA sincroniza desde
    /// el campo. La clave es única por licencia, tipo de operación y clave, y
    /// la ejecución atómica reclama la clave dentro de una única transacción
    /// junto con el alta de la labor o del gasto.
    /// </summary>
    public interface IOperacionIdempotenteService : IServiceBase<OperacionIdempotente>
    {
        OperationResult<string> NormalizarClave(string? clave);
        Task<OperationResult<OperacionIdempotenteDto?>> BuscarAsync(string clave, string tipo);
        Task<OperationResult<OperacionIdempotenteDto>> RegistrarAsync(string clave, string tipo, int? idResultado = null);

        /// <summary>
        /// Ejecuta <paramref name="operacion"/> de forma atómica con el reclamo
        /// de la clave de idempotencia. Si la clave ya existe (o colisiona el
        /// índice único), revierte y devuelve <c>YaSincronizada = true</c> sin
        /// invocar la operación. Si la operación o el registro fallan, revierte
        /// todo y devuelve error.
        /// </summary>
        Task<OperationResult<IdempotenciaResultado<T>>> EjecutarConIdempotenciaAsync<T>(
            string clave,
            string tipo,
            Func<Task<OperationResult<T>>> operacion,
            Func<T, int?>? obtenerIdResultado = null,
            CancellationToken cancellationToken = default);
    }
}
