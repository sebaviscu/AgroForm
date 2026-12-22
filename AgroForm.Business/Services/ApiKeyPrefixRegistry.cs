using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Huellas SHA-256 de las API keys completas validadas en esta instancia,
    /// asociadas al prefijo público de la clave. Se usa sólo para particionar
    /// el rate limiting por key/licencia sin consultar la base en el middleware
    /// y sin guardar la clave en claro. Una request con el prefijo correcto
    /// pero secreto inválido no coincide con ninguna huella y cae al límite
    /// por usuario/IP; al revocar/rotar se quita el prefijo del registro.
    /// </summary>
    public static class ApiKeyPrefixRegistry
    {
        private static readonly ConcurrentDictionary<string, string> PrefijosPorHuella =
            new(StringComparer.Ordinal);

        public static void RegistrarClaveValidada(string? apiKey, string? prefijo)
        {
            if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(prefijo))
                return;

            PrefijosPorHuella[Huella(apiKey)] = prefijo.Trim();
        }

        public static bool TryObtenerPrefijo(string? apiKey, out string prefijo)
        {
            prefijo = string.Empty;
            if (string.IsNullOrWhiteSpace(apiKey))
                return false;

            if (!PrefijosPorHuella.TryGetValue(Huella(apiKey), out var encontrado))
                return false;

            prefijo = encontrado;
            return true;
        }

        public static void QuitarPrefijo(string? prefijo)
        {
            if (string.IsNullOrWhiteSpace(prefijo))
                return;

            var normalizado = prefijo.Trim();
            foreach (var par in PrefijosPorHuella)
            {
                if (string.Equals(par.Value, normalizado, StringComparison.Ordinal))
                    PrefijosPorHuella.TryRemove(par.Key, out _);
            }
        }

        private static string Huella(string apiKey)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey.Trim()));
            return Convert.ToHexString(bytes);
        }
    }
}
