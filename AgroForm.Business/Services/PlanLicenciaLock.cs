namespace AgroForm.Business.Services
{
    /// <summary>
    /// Serializa validación + alta/edición de entidades sujetas al Plan Gratuito
    /// por licencia dentro del proceso. Evita carreras entre requests concurrentes
    /// que validan el límite antes de que el otro haya persistido.
    /// Deuda documentada: el semáforo es por proceso; en múltiples instancias se
    /// requiere una transacción serializable / lock de aplicación SQL o índices
    /// únicos donde aplique.
    /// </summary>
    internal static class PlanLicenciaLock
    {
        private static readonly object Sync = new();
        private static readonly Dictionary<int, Entrada> EnCurso = new();

        private sealed class Entrada
        {
            public SemaphoreSlim Semaforo { get; } = new(1, 1);
            public int Referencias { get; set; }
        }

        private sealed class Liberador : IDisposable
        {
            private readonly int _clave;
            private readonly Entrada _entrada;
            private bool _liberado;

            public Liberador(int clave, Entrada entrada)
            {
                _clave = clave;
                _entrada = entrada;
            }

            public void Dispose()
            {
                if (_liberado)
                    return;
                _liberado = true;
                Liberar(_clave, _entrada);
            }
        }

        internal static async Task<IDisposable> AdquirirAsync(int idLicencia)
        {
            Entrada entrada;
            lock (Sync)
            {
                if (!EnCurso.TryGetValue(idLicencia, out var existente))
                {
                    existente = new Entrada();
                    EnCurso[idLicencia] = existente;
                }

                entrada = existente;
                entrada.Referencias++;
            }

            await entrada.Semaforo.WaitAsync();
            return new Liberador(idLicencia, entrada);
        }

        private static void Liberar(int clave, Entrada entrada)
        {
            entrada.Semaforo.Release();

            var eliminar = false;
            lock (Sync)
            {
                entrada.Referencias--;
                if (entrada.Referencias == 0)
                {
                    EnCurso.Remove(clave);
                    eliminar = true;
                }
            }

            if (eliminar)
                entrada.Semaforo.Dispose();
        }
    }
}
