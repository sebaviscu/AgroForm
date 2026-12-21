using System.Security.Cryptography;
using System.Text;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Compara API keys en tiempo constante. Se hashea cada valor con SHA-256
    /// para que el tiempo no dependa de la longitud ni del contenido, y se
    /// rechaza cualquier valor nulo, vacío o solo con espacios.
    /// </summary>
    public static class ApiKeyComparer
    {
        public static bool IsMatch(string? provided, string? expected)
        {
            if (string.IsNullOrWhiteSpace(provided) || string.IsNullOrWhiteSpace(expected))
                return false;

            var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
            var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(expected));

            return CryptographicOperations.FixedTimeEquals(providedHash, expectedHash);
        }

        /// <summary>
        /// Identificador estable y no reversible para particionar rate limits u
        /// observabilidad sin conservar la API key en texto plano.
        /// </summary>
        public static string Fingerprint(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        }
    }
}
