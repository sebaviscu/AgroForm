using System.Data;
using System.Data.Common;
using System.Globalization;
using AgroForm.Data.DBContext;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Serializa validación + persistencia de operaciones sujetas al plan o a
    /// importaciones por licencia/campaña. En SQL Server usa sp_getapplock con
    /// @LockOwner = 'Transaction' dentro de una transacción: reutiliza la
    /// transacción ambiente si ya existe y, si no, abre/confirma/revierte una
    /// propia usando la ExecutionStrategy del contexto (compatible con
    /// EnableRetryOnFailure). Mantiene un semáforo por proceso como fallback
    /// para proveedores no relacionales (InMemory) y para reducir contención
    /// local.
    ///
    /// Contrato: el llamador hace await using del handle y ejecuta la operación
    /// dentro de EjecutarAsync; el lock cubre validación + SaveAsync y se libera
    /// al finalizar (commit, rollback o dispose). Si sp_getapplock devuelve un
    /// valor negativo se retorna un OperationResult fallido con
    /// CONCURRENCY_ERROR, sin lanzar excepción.
    /// </summary>
    public static class PlanLicenciaLock
    {
        public const string CodigoConcurrencia = "CONCURRENCY_ERROR";
        public const string MensajeConcurrencia =
            "Hay otra operación en curso para esta licencia. Intentá nuevamente.";
        internal const int TimeoutAppLockPorDefectoMs = 5000;
        internal const int TimeoutAppLockMinimoMs = 5000;
        internal const int TimeoutAppLockMaximoMs = 10000;
        internal static int TimeoutAppLockMs { get; private set; } = TimeoutAppLockPorDefectoMs;

        /// <summary>
        /// Configura el timeout de sp_getapplock para el proceso. El valor se
        /// acota al rango [5000, 10000] ms; null o inválido usa el default.
        /// </summary>
        public static void ConfigurarTimeoutMs(int? valor)
        {
            TimeoutAppLockMs = valor.HasValue
                ? Math.Clamp(valor.Value, TimeoutAppLockMinimoMs, TimeoutAppLockMaximoMs)
                : TimeoutAppLockPorDefectoMs;
        }

        private static readonly object Sync = new();
        private static readonly Dictionary<string, Entrada> EnCurso = new(StringComparer.Ordinal);

        private sealed class Entrada
        {
            public SemaphoreSlim Semaforo { get; } = new(1, 1);
            public int Referencias { get; set; }
        }

        internal static Task<PlanLicenciaLockHandle> AdquirirAsync(
            IUnitOfWork? unitOfWork,
            int idLicencia,
            CancellationToken cancellationToken = default)
            => AdquirirRecursoAsync(unitOfWork, $"plan-licencia:{idLicencia}", cancellationToken);

        internal static async Task<PlanLicenciaLockHandle> AdquirirRecursoAsync(
            IUnitOfWork? unitOfWork,
            string recurso,
            CancellationToken cancellationToken = default,
            int? timeoutMilisegundos = null)
        {
            var timeout = timeoutMilisegundos is > 0 ? timeoutMilisegundos.Value : TimeoutAppLockMs;
            Entrada entrada;
            lock (Sync)
            {
                if (!EnCurso.TryGetValue(recurso, out var existente))
                {
                    existente = new Entrada();
                    EnCurso[recurso] = existente;
                }

                entrada = existente;
                entrada.Referencias++;
            }

            bool adquirido;
            try
            {
                adquirido = await entrada.Semaforo.WaitAsync(
                    TimeSpan.FromMilliseconds(timeout), cancellationToken);
            }
            catch
            {
                LiberarEntrada(recurso, entrada, liberarSemaforo: false);
                throw;
            }

            if (!adquirido)
            {
                LiberarEntrada(recurso, entrada, liberarSemaforo: false);
                return new PlanLicenciaLockHandle(
                    unitOfWork,
                    recurso,
                    timeout,
                    static () => { },
                    adquirido: false);
            }

            return new PlanLicenciaLockHandle(
                unitOfWork,
                recurso,
                timeout,
                () => LiberarEntrada(recurso, entrada, liberarSemaforo: true),
                adquirido: true);
        }

        internal static int ReferenciasRecurso(string recurso)
        {
            lock (Sync)
            {
                return EnCurso.TryGetValue(recurso, out var entrada)
                    ? entrada.Referencias
                    : 0;
            }
        }

        internal static int ContarRecursosActivos(string prefijo)
        {
            lock (Sync)
            {
                return EnCurso.Keys.Count(k => k.StartsWith(prefijo, StringComparison.Ordinal));
            }
        }

        private static void LiberarEntrada(string recurso, Entrada entrada, bool liberarSemaforo)
        {
            if (liberarSemaforo)
                entrada.Semaforo.Release();

            var eliminar = false;
            lock (Sync)
            {
                entrada.Referencias--;
                if (entrada.Referencias == 0)
                {
                    EnCurso.Remove(recurso);
                    eliminar = true;
                }
            }

            if (eliminar)
                entrada.Semaforo.Dispose();
        }
    }

    internal sealed class PlanLicenciaLockHandle : IAsyncDisposable, IDisposable
    {
        private readonly IUnitOfWork? _unitOfWork;
        private readonly string _recurso;
        private readonly int _timeoutMilisegundos;
        private readonly Action _liberar;
        private readonly bool _adquirido;
        private bool _liberado;

        internal int TimeoutMilisegundos => _timeoutMilisegundos;

        internal PlanLicenciaLockHandle(
            IUnitOfWork? unitOfWork,
            string recurso,
            int timeoutMilisegundos,
            Action liberar,
            bool adquirido = true)
        {
            _unitOfWork = unitOfWork;
            _recurso = recurso;
            _timeoutMilisegundos = timeoutMilisegundos;
            _liberar = liberar;
            _adquirido = adquirido;
        }

        internal async Task<OperationResult<T>> EjecutarAsync<T>(
            Func<Task<OperationResult<T>>> operacion,
            CancellationToken cancellationToken = default)
        {
            if (!_adquirido)
            {
                return OperationResult<T>.Failure(
                    PlanLicenciaLock.MensajeConcurrencia,
                    PlanLicenciaLock.CodigoConcurrencia);
            }

            var context = _unitOfWork?.Context;
            if (context == null || !context.Database.IsRelational())
                return await operacion();

            if (context.Database.CurrentTransaction != null)
            {
                var adquiridoAmbiente = await AdquirirAppLockAsync(
                    context, context.Database.CurrentTransaction, cancellationToken);
                if (!adquiridoAmbiente)
                {
                    return OperationResult<T>.Failure(
                        PlanLicenciaLock.MensajeConcurrencia,
                        PlanLicenciaLock.CodigoConcurrencia);
                }

                return await operacion();
            }

            var strategy = context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<OperationResult<T>>(async ct =>
            {
                // Un reintento transitorio de la estrategia debe empezar con el
                // change tracker limpio para no reinsertar entidades del intento
                // anterior (la transacción previa ya fue revertida).
                context.ChangeTracker.Clear();

                await using var transaccion = await context.Database.BeginTransactionAsync(ct);
                var adquirido = await AdquirirAppLockAsync(context, transaccion, ct);
                if (!adquirido)
                {
                    return OperationResult<T>.Failure(
                        PlanLicenciaLock.MensajeConcurrencia,
                        PlanLicenciaLock.CodigoConcurrencia);
                }

                OperationResult<T> resultado;
                try
                {
                    resultado = await operacion();
                }
                catch
                {
                    context.ChangeTracker.Clear();
                    throw;
                }

                if (resultado.Success)
                {
                    await transaccion.CommitAsync(ct);
                }
                else
                {
                    context.ChangeTracker.Clear();
                }

                return resultado;
            }, cancellationToken);
        }

        private async Task<bool> AdquirirAppLockAsync(
            DbContext context,
            IDbContextTransaction transaccion,
            CancellationToken cancellationToken)
        {
            var connection = context.Database.GetDbConnection();

            await using DbCommand command = connection.CreateCommand();
            command.Transaction = transaccion.GetDbTransaction();
            command.CommandText = """
DECLARE @resultado int;
EXEC @resultado = sys.sp_getapplock
    @Resource = @recurso,
    @LockMode = 'Exclusive',
    @LockOwner = 'Transaction',
    @LockTimeout = @timeout;
SELECT @resultado;
""";

            var parametroRecurso = command.CreateParameter();
            parametroRecurso.ParameterName = "@recurso";
            parametroRecurso.Value = _recurso;
            command.Parameters.Add(parametroRecurso);

            var parametroTimeout = command.CreateParameter();
            parametroTimeout.ParameterName = "@timeout";
            parametroTimeout.Value = _timeoutMilisegundos;
            command.Parameters.Add(parametroTimeout);

            var resultado = await command.ExecuteScalarAsync(cancellationToken);
            return Convert.ToInt32(resultado, CultureInfo.InvariantCulture) >= 0;
        }

        public void Dispose()
        {
            if (_liberado || !_adquirido)
                return;
            _liberado = true;
            _liberar();
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
