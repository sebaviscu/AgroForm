using System.Collections.Concurrent;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Prefijos públicos de API keys válidas vistos en esta instancia. Se usa
    /// sólo para particionar el rate limiting por key/licencia sin consultar la
    /// base en el middleware y sin aceptar prefijos arbitrarios enviados por
    /// clientes: un prefijo desconocido cae al límite por IP.
    /// </summary>
    public static class ApiKeyPrefixRegistry
    {
        private static readonly ConcurrentDictionary<string, byte> Prefijos = new(StringComparer.Ordinal);

        public static void Registrar(string? prefijo)
        {
            if (string.IsNullOrWhiteSpace(prefijo))
                return;

            Prefijos.TryAdd(prefijo, 0);
        }

        public static bool Conocer(string? prefijo)
            => !string.IsNullOrWhiteSpace(prefijo) && Prefijos.ContainsKey(prefijo);
    }
}
