using AgroForm.Web.Utilities;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// El key ring de DataProtection debe fallar cerrado en producción si la
    /// ruta no está configurada, no es absoluta, cae dentro del artefacto o
    /// no es escribible. En Development mantiene el default bajo content root.
    /// </summary>
    public class DataProtectionKeyRingPolicyTests
    {
        private static IConfiguration Config(string? keysPath)
        {
            var valores = new Dictionary<string, string?>();
            if (keysPath != null)
                valores[DataProtectionKeyRingPolicy.ConfigurationKey] = keysPath;

            return new ConfigurationBuilder()
                .AddInMemoryCollection(valores)
                .Build();
        }

        private static string CrearRaizTemporal()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "agroform-dp-policy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        [Fact]
        public void Development_SinConfiguracion_UsaContentRootKeysYCreaDirectorio()
        {
            var contentRoot = CrearRaizTemporal();
            try
            {
                var result = DataProtectionKeyRingPolicy.ResolveKeysPath(
                    Config(keysPath: null),
                    isDevelopment: true,
                    contentRoot);

                Assert.Equal(Path.Combine(contentRoot, "keys"), result);
                Assert.True(Directory.Exists(result));
            }
            finally
            {
                Directory.Delete(contentRoot, recursive: true);
            }
        }

        [Fact]
        public void Produccion_SinConfiguracion_LanzaError()
        {
            var contentRoot = CrearRaizTemporal();
            try
            {
                Assert.Throws<InvalidOperationException>(() =>
                    DataProtectionKeyRingPolicy.ResolveKeysPath(
                        Config(keysPath: null),
                        isDevelopment: false,
                        contentRoot));
            }
            finally
            {
                Directory.Delete(contentRoot, recursive: true);
            }
        }

        [Theory]
        [InlineData("keys")]
        [InlineData(".\\keys")]
        [InlineData("..\\keys")]
        public void RutaRelativa_LanzaError(string relativePath)
        {
            var contentRoot = CrearRaizTemporal();
            try
            {
                Assert.Throws<InvalidOperationException>(() =>
                    DataProtectionKeyRingPolicy.ResolveKeysPath(
                        Config(relativePath),
                        isDevelopment: false,
                        contentRoot));
            }
            finally
            {
                Directory.Delete(contentRoot, recursive: true);
            }
        }

        [Fact]
        public void Produccion_RutaDentroDelContentRoot_LanzaError()
        {
            var contentRoot = CrearRaizTemporal();
            try
            {
                var dentro = Path.Combine(contentRoot, "keys");

                Assert.Throws<InvalidOperationException>(() =>
                    DataProtectionKeyRingPolicy.ResolveKeysPath(
                        Config(dentro),
                        isDevelopment: false,
                        contentRoot));
            }
            finally
            {
                Directory.Delete(contentRoot, recursive: true);
            }
        }

        [Fact]
        public void Produccion_RutaExternaAbsoluta_CreaYDevuelveRutaCompleta()
        {
            var baseDir = CrearRaizTemporal();
            var contentRoot = Path.Combine(baseDir, "app");
            var keysPath = Path.Combine(baseDir, "keys");

            try
            {
                var result = DataProtectionKeyRingPolicy.ResolveKeysPath(
                    Config(keysPath),
                    isDevelopment: false,
                    contentRoot);

                Assert.Equal(Path.GetFullPath(keysPath), result);
                Assert.True(Directory.Exists(result));
                Assert.Empty(Directory.EnumerateFiles(result));
            }
            finally
            {
                Directory.Delete(baseDir, recursive: true);
            }
        }

        [Fact]
        public void Produccion_ContentRootVacioConRutaAbsolutaExterna_EsValida()
        {
            var baseDir = CrearRaizTemporal();
            var keysPath = Path.Combine(baseDir, "keys");
            try
            {
                var result = DataProtectionKeyRingPolicy.ResolveKeysPath(
                    Config(keysPath),
                    isDevelopment: false,
                    contentRootPath: string.Empty);

                Assert.Equal(Path.GetFullPath(keysPath), result);
            }
            finally
            {
                Directory.Delete(baseDir, recursive: true);
            }
        }

        [Fact]
        public void RutaQueEsUnArchivo_LanzaErrorDeCreacion()
        {
            var baseDir = CrearRaizTemporal();
            var contentRoot = Path.Combine(baseDir, "app");
            var archivo = Path.Combine(baseDir, "no-es-directorio");
            File.WriteAllText(archivo, "x");

            try
            {
                Assert.Throws<InvalidOperationException>(() =>
                    DataProtectionKeyRingPolicy.ResolveKeysPath(
                        Config(archivo),
                        isDevelopment: false,
                        contentRoot));
            }
            finally
            {
                Directory.Delete(baseDir, recursive: true);
            }
        }
    }
}
