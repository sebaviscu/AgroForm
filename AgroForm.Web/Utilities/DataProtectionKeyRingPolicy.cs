using Microsoft.Extensions.Configuration;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Resuelve y valida el key ring de DataProtection. En producción exige
    /// una ruta absoluta fuera del directorio de la aplicación y escribible;
    /// si no cumple, el arranque falla cerrado en lugar de usar claves
    /// efímeras o un directorio dentro del artefacto.
    /// </summary>
    public static class DataProtectionKeyRingPolicy
    {
        public const string ConfigurationKey = "DataProtection:KeysPath";

        public static string ResolveKeysPath(
            IConfiguration configuration,
            bool isDevelopment,
            string contentRootPath)
        {
            var configured = configuration[ConfigurationKey];
            string path;

            if (string.IsNullOrWhiteSpace(configured))
            {
                if (!isDevelopment)
                {
                    throw new InvalidOperationException(
                        "DataProtection:KeysPath es obligatorio en producción (ruta absoluta fuera del artefacto).");
                }

                path = Path.Combine(contentRootPath, "keys");
            }
            else
            {
                path = configured.Trim();
            }

            if (!Path.IsPathFullyQualified(path))
            {
                throw new InvalidOperationException(
                    "DataProtection:KeysPath debe ser una ruta absoluta.");
            }

            var fullPath = Path.GetFullPath(path);

            if (!isDevelopment && EstaDentroDe(fullPath, contentRootPath))
            {
                throw new InvalidOperationException(
                    "DataProtection:KeysPath debe estar fuera del directorio de la aplicación en producción.");
            }

            try
            {
                Directory.CreateDirectory(fullPath);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "No se pudo crear o acceder a DataProtection:KeysPath.", ex);
            }

            VerificarEscritura(fullPath);
            return fullPath;
        }

        private static void VerificarEscritura(string path)
        {
            var probe = Path.Combine(path, $".escritura-{Guid.NewGuid():N}.tmp");
            try
            {
                using var stream = new FileStream(
                    probe,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.DeleteOnClose);
                stream.WriteByte(0);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "DataProtection:KeysPath no es escribible por el proceso de la aplicación.", ex);
            }
        }

        private static bool EstaDentroDe(string path, string root)
        {
            if (string.IsNullOrWhiteSpace(root))
                return false;

            var rootFull = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var pathFull = Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            var comparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return pathFull.StartsWith(rootFull, comparison);
        }
    }
}
