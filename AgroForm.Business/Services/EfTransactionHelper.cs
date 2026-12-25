using Microsoft.EntityFrameworkCore;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Ejecuta operaciones que requieren transacción compatible con
    /// EnableRetryOnFailure. Si no hay proveedor relacional o ya existe una
    /// transacción ambiente (idempotencia/lock), ejecuta directo para no
    /// abrir una transacción anidada ni limpiar el tracker del llamador.
    /// Las excepciones se dejan propagar para que la execution strategy pueda
    /// reintentar; cada intento limpia el tracker y abre su propia transacción.
    /// </summary>
    internal static class EfTransactionHelper
    {
        internal static async Task<OperationResult<T>> ExecuteAsync<T>(
            DbContext context,
            Func<Task<OperationResult<T>>> operacion,
            CancellationToken cancellationToken = default)
        {
            if (!context.Database.IsRelational() || context.Database.CurrentTransaction != null)
                return await operacion();

            var strategy = context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<OperationResult<T>>(async ct =>
            {
                context.ChangeTracker.Clear();
                var transaccion = await context.Database.BeginTransactionAsync(ct);
                try
                {
                    var resultado = await operacion();
                    if (resultado.Success)
                    {
                        await transaccion.CommitAsync(ct);
                    }
                    else
                    {
                        context.ChangeTracker.Clear();
                        await transaccion.RollbackAsync(ct);
                    }

                    return resultado;
                }
                finally
                {
                    transaccion.Dispose();
                }
            }, cancellationToken);
        }

        internal static async Task<OperationResult> ExecuteAsync(
            DbContext context,
            Func<Task<OperationResult>> operacion,
            CancellationToken cancellationToken = default)
        {
            if (!context.Database.IsRelational() || context.Database.CurrentTransaction != null)
                return await operacion();

            var strategy = context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<OperationResult>(async ct =>
            {
                context.ChangeTracker.Clear();
                var transaccion = await context.Database.BeginTransactionAsync(ct);
                try
                {
                    var resultado = await operacion();
                    if (resultado.Success)
                    {
                        await transaccion.CommitAsync(ct);
                    }
                    else
                    {
                        context.ChangeTracker.Clear();
                        await transaccion.RollbackAsync(ct);
                    }

                    return resultado;
                }
                finally
                {
                    transaccion.Dispose();
                }
            }, cancellationToken);
        }
    }
}
