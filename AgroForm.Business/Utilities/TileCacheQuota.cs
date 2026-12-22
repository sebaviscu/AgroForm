using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Utilities
{
    /// <summary>
    /// Tope de caché de tiles en disco: elimina archivos vencidos por TTL y,
    /// si hace falta, los más antiguos hasta entrar en los límites de
    /// archivos/bytes. Si el tile entrante no cabe, no se escribe (se sirve
    /// igual al cliente).
    /// </summary>
    public static class TileCacheQuota
    {
        private static readonly SemaphoreSlim Gate = new(1, 1);

        public static async Task<bool> TryWriteFileAsync(
            string root,
            string fullPath,
            byte[] content,
            int ttlDays,
            long maxBytes,
            int maxFiles,
            ILogger? logger = null,
            DateTime? utcNow = null,
            CancellationToken cancellationToken = default)
        {
            if (content == null || content.Length == 0
                || string.IsNullOrWhiteSpace(root)
                || string.IsNullOrWhiteSpace(fullPath)
                || maxBytes <= 0 || maxFiles <= 0
                || content.LongLength > maxBytes)
            {
                return false;
            }

            await Gate.WaitAsync(cancellationToken);
            try
            {
                Directory.CreateDirectory(root);
                var ahora = utcNow ?? DateTime.UtcNow;

                if (!PrepararCapacidad(root, fullPath, content.LongLength, ttlDays, maxBytes, maxFiles, ahora, logger))
                    return false;

                var dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                await File.WriteAllBytesAsync(fullPath, content, cancellationToken);
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "No se pudo escribir el tile en caché: {Path}", fullPath);
                return false;
            }
            finally
            {
                Gate.Release();
            }
        }

        private static bool PrepararCapacidad(
            string root,
            string fullPath,
            long incomingBytes,
            int ttlDays,
            long maxBytes,
            int maxFiles,
            DateTime ahoraUtc,
            ILogger? logger)
        {
            var fullPathNormalizado = Path.GetFullPath(fullPath);
            var archivos = new List<FileInfo>();
            var totalBytes = 0L;

            foreach (var ruta in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(ruta);
                if (string.Equals(Path.GetFullPath(ruta), fullPathNormalizado,
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    BorrarArchivo(info, logger);
                    continue;
                }

                if (ttlDays > 0 && (ahoraUtc - info.LastWriteTimeUtc).TotalDays >= ttlDays)
                {
                    BorrarArchivo(info, logger);
                    continue;
                }

                archivos.Add(info);
                totalBytes += info.Length;
            }

            foreach (var info in archivos.OrderBy(a => a.LastWriteTimeUtc).ToList())
            {
                if (archivos.Count + 1 <= maxFiles && totalBytes + incomingBytes <= maxBytes)
                    break;

                var length = info.Length;
                if (BorrarArchivo(info, logger))
                {
                    archivos.Remove(info);
                    totalBytes -= length;
                }
            }

            return archivos.Count + 1 <= maxFiles && totalBytes + incomingBytes <= maxBytes;
        }

        private static bool BorrarArchivo(FileInfo info, ILogger? logger)
        {
            try
            {
                if (!info.Exists)
                    return true;
                var length = info.Length;
                info.Delete();
                return true;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "No se pudo eliminar el tile vencido o excedente: {Path}", info.FullName);
                return false;
            }
        }
    }
}
