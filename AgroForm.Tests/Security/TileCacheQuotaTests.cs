using AgroForm.Business.Utilities;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class TileCacheQuotaTests
    {
        private static string CrearRaiz()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "agroform-tile-quota-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        [Fact]
        public async Task TryWrite_DentroDeCuota_EscribeElArchivo()
        {
            var root = CrearRaiz();
            try
            {
                var destino = Path.Combine(root, "NDVI", "2026-01-01", "10", "1", "2.png");
                var bytes = new byte[] { 1, 2, 3 };

                var ok = await TileCacheQuota.TryWriteFileAsync(
                    root, destino, bytes, ttlDays: 7, maxBytes: 1024, maxFiles: 10,
                    logger: Mock.Of<ILogger>(), utcNow: DateTime.UtcNow);

                Assert.True(ok);
                Assert.Equal(bytes, await File.ReadAllBytesAsync(destino));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task TryWrite_TileMayorAlTopeDeBytes_SeRechaza()
        {
            var root = CrearRaiz();
            try
            {
                var destino = Path.Combine(root, "tile.png");

                var ok = await TileCacheQuota.TryWriteFileAsync(
                    root, destino, new byte[1025], ttlDays: 7, maxBytes: 1024, maxFiles: 10,
                    logger: Mock.Of<ILogger>(), utcNow: DateTime.UtcNow);

                Assert.False(ok);
                Assert.False(File.Exists(destino));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Theory]
        [InlineData(0, 10)]
        [InlineData(1024, 0)]
        public async Task TryWrite_CuotaNoPositiva_SeRechaza(long maxBytes, int maxFiles)
        {
            var root = CrearRaiz();
            try
            {
                var ok = await TileCacheQuota.TryWriteFileAsync(
                    root, Path.Combine(root, "tile.png"), new byte[4],
                    ttlDays: 7, maxBytes, maxFiles, Mock.Of<ILogger>(), DateTime.UtcNow);

                Assert.False(ok);
                Assert.Empty(Directory.EnumerateFiles(root));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task TryWrite_SuperaMaximoDeArchivos_EliminaElMasAntiguo()
        {
            var root = CrearRaiz();
            try
            {
                var ahora = DateTime.UtcNow;
                var a = Path.Combine(root, "a.png");
                var b = Path.Combine(root, "b.png");
                var c = Path.Combine(root, "c.png");

                Assert.True(await TileCacheQuota.TryWriteFileAsync(root, a, new byte[4], 7, 1024, 2, null, ahora));
                Assert.True(await TileCacheQuota.TryWriteFileAsync(root, b, new byte[4], 7, 1024, 2, null, ahora));
                File.SetLastWriteTimeUtc(a, ahora.AddMinutes(-10));
                File.SetLastWriteTimeUtc(b, ahora.AddMinutes(-5));

                Assert.True(await TileCacheQuota.TryWriteFileAsync(root, c, new byte[4], 7, 1024, 2, null, ahora));

                Assert.False(File.Exists(a));
                Assert.True(File.Exists(b));
                Assert.True(File.Exists(c));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task TryWrite_SuperaMaximoDeBytes_EliminaLosMasAntiguosHastaEntrar()
        {
            var root = CrearRaiz();
            try
            {
                var ahora = DateTime.UtcNow;
                var a = Path.Combine(root, "a.png");
                var b = Path.Combine(root, "b.png");
                var c = Path.Combine(root, "c.png");

                Assert.True(await TileCacheQuota.TryWriteFileAsync(root, a, new byte[40], 7, 100, 10, null, ahora));
                Assert.True(await TileCacheQuota.TryWriteFileAsync(root, b, new byte[40], 7, 100, 10, null, ahora));
                File.SetLastWriteTimeUtc(a, ahora.AddMinutes(-10));
                File.SetLastWriteTimeUtc(b, ahora.AddMinutes(-5));

                Assert.True(await TileCacheQuota.TryWriteFileAsync(root, c, new byte[40], 7, 100, 10, null, ahora));

                Assert.False(File.Exists(a));
                Assert.True(File.Exists(b));
                Assert.True(File.Exists(c));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task TryWrite_SiElDestinoYaExiste_LoReemplaza()
        {
            var root = CrearRaiz();
            try
            {
                var destino = Path.Combine(root, "NDVI", "tile.png");
                Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
                await File.WriteAllBytesAsync(destino, new byte[] { 9, 9, 9 });

                var nuevo = new byte[] { 1, 2 };
                Assert.True(await TileCacheQuota.TryWriteFileAsync(
                    root, destino, nuevo, 7, 1024, 10, Mock.Of<ILogger>(), DateTime.UtcNow));

                Assert.Equal(nuevo, await File.ReadAllBytesAsync(destino));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task TryWrite_SiNoPuedeEscribirElArchivo_DevuelveFalseYNoLanza()
        {
            var root = CrearRaiz();
            try
            {
                var destino = Path.Combine(root, "NDVI", "tile.png");
                Directory.CreateDirectory(destino);

                var ok = await TileCacheQuota.TryWriteFileAsync(
                    root, destino, new byte[] { 1, 2 }, 7, 1024, 10,
                    Mock.Of<ILogger>(), DateTime.UtcNow);

                Assert.False(ok);
                Assert.True(Directory.Exists(destino));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public async Task TryWrite_EliminaArchivosVencidosPorTtl()
        {
            var root = CrearRaiz();
            try
            {
                var ahora = DateTime.UtcNow;
                var vencido = Path.Combine(root, "NDVI", "viejo.png");
                var nuevo = Path.Combine(root, "NDVI", "nuevo.png");
                Directory.CreateDirectory(Path.GetDirectoryName(vencido)!);
                await File.WriteAllBytesAsync(vencido, new byte[8]);
                File.SetLastWriteTimeUtc(vencido, ahora.AddDays(-10));

                Assert.True(await TileCacheQuota.TryWriteFileAsync(root, nuevo, new byte[4], 7, 1024, 10, null, ahora));

                Assert.False(File.Exists(vencido));
                Assert.True(File.Exists(nuevo));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
