using AgroForm.Business.Services;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class ImagenDimensionValidatorTests
    {
        private static byte[] CrearWebpVp8l(int ancho, int alto, int bytesExtra = 0)
        {
            // RIFF/WEBP + chunk VP8L + firma 0x2F + 14 bits ancho-1 + 14 bits alto-1.
            var bytes = new byte[25 + bytesExtra];
            bytes[0] = (byte)'R';
            bytes[1] = (byte)'I';
            bytes[2] = (byte)'F';
            bytes[3] = (byte)'F';
            bytes[8] = (byte)'W';
            bytes[9] = (byte)'E';
            bytes[10] = (byte)'B';
            bytes[11] = (byte)'P';
            bytes[12] = (byte)'V';
            bytes[13] = (byte)'P';
            bytes[14] = (byte)'8';
            bytes[15] = (byte)'L';
            bytes[20] = 0x2F;
            var bits = (uint)(((ancho - 1) & 0x3FFF) | (((alto - 1) & 0x3FFF) << 14));
            bytes[21] = (byte)(bits & 0xFF);
            bytes[22] = (byte)((bits >> 8) & 0xFF);
            bytes[23] = (byte)((bits >> 16) & 0xFF);
            bytes[24] = (byte)((bits >> 24) & 0xFF);
            return bytes;
        }

        private static byte[] CrearPngCabecera(int ancho, int alto)
        {
            var bytes = new byte[24];
            bytes[0] = 0x89;
            bytes[1] = 0x50;
            bytes[2] = 0x4E;
            bytes[3] = 0x47;
            bytes[4] = 0x0D;
            bytes[5] = 0x0A;
            bytes[6] = 0x1A;
            bytes[7] = 0x0A;
            bytes[12] = (byte)'I';
            bytes[13] = (byte)'H';
            bytes[14] = (byte)'D';
            bytes[15] = (byte)'R';
            bytes[16] = (byte)(ancho >> 24);
            bytes[17] = (byte)(ancho >> 16);
            bytes[18] = (byte)(ancho >> 8);
            bytes[19] = (byte)ancho;
            bytes[20] = (byte)(alto >> 24);
            bytes[21] = (byte)(alto >> 16);
            bytes[22] = (byte)(alto >> 8);
            bytes[23] = (byte)alto;
            return bytes;
        }

        [Fact]
        public void WebpVp8l_Minimo25Bytes_EsValido()
        {
            var bytes = CrearWebpVp8l(2, 3);

            var ok = ImagenDimensionValidator.TryValidarDimensiones(
                bytes, "image/webp", 2048, out var ancho, out var alto);

            Assert.True(ok);
            Assert.Equal(2, ancho);
            Assert.Equal(3, alto);
        }

        [Fact]
        public void WebpVp8l_Entre25Y29BytesConPadding_EsValido()
        {
            foreach (var extra in new[] { 1, 2, 3, 4 })
            {
                var bytes = CrearWebpVp8l(10, 20, extra);

                var ok = ImagenDimensionValidator.TryValidarDimensiones(
                    bytes, "image/webp", 2048, out var ancho, out var alto);

                Assert.True(ok);
                Assert.Equal(10, ancho);
                Assert.Equal(20, alto);
            }
        }

        [Fact]
        public void WebpVp8l_ExcedeMaximoLado_EsRechazado()
        {
            var bytes = CrearWebpVp8l(2500, 10);

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                bytes, "image/webp", 2048, out _, out _));
        }

        [Fact]
        public void Png_DimensionesValidasYFueraDeLimite()
        {
            Assert.True(ImagenDimensionValidator.TryValidarDimensiones(
                CrearPngCabecera(800, 600), "image/png", 2048, out var ancho, out var alto));
            Assert.Equal(800, ancho);
            Assert.Equal(600, alto);

            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                CrearPngCabecera(2049, 10), "image/png", 2048, out _, out _));
        }

        [Fact]
        public void ContentTypeOFirmaInvalida_EsRechazado()
        {
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                Array.Empty<byte>(), "image/png", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                CrearPngCabecera(10, 10), "image/jpeg", 2048, out _, out _));
            Assert.False(ImagenDimensionValidator.TryValidarDimensiones(
                CrearPngCabecera(10, 10), "application/pdf", 2048, out _, out _));
        }
    }
}
