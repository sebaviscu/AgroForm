using System.Buffers.Binary;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Validación defensiva de dimensiones reales de imágenes (PNG, JPEG y WebP)
    /// a partir de sus cabeceras, sin decodificar el contenido completo. Evita
    /// "image bombs" que declaran dimensiones enormes en archivos muy chicos y
    /// agotan memoria al incrustarlas en PDF o procesarlas.
    /// </summary>
    public static class ImagenDimensionValidator
    {
        public const int MaxDimensionPorDefecto = 2048;
        public const int MaxDimensionConfigurable = 4096;

        /// <summary>
        /// Valida que la imagen tenga dimensiones positivas y no supere
        /// <paramref name="maxDimensionLado"/> por lado. Devuelve false si el
        /// formato no es PNG/JPEG/WebP, si las cabeceras son inválidas o si
        /// excede el límite.
        /// </summary>
        public static bool TryValidarDimensiones(
            byte[]? bytes,
            string? contentType,
            int maxDimensionLado,
            out int ancho,
            out int alto)
        {
            ancho = 0;
            alto = 0;

            if (bytes == null || bytes.Length == 0 || maxDimensionLado <= 0)
                return false;

            var tipo = (contentType ?? string.Empty).Trim().ToLowerInvariant();
            if (tipo == "image/jpg")
                tipo = "image/jpeg";

            bool ok = tipo switch
            {
                "image/png" => TryPng(bytes, out ancho, out alto),
                "image/jpeg" => TryJpeg(bytes, out ancho, out alto),
                "image/webp" => TryWebp(bytes, out ancho, out alto),
                _ => false
            };

            if (!ok || ancho <= 0 || alto <= 0)
                return false;

            return ancho <= maxDimensionLado && alto <= maxDimensionLado;
        }

        public static int NormalizarMaxDimension(int configurado, int defecto = MaxDimensionPorDefecto)
        {
            if (configurado <= 0)
                return defecto;

            return Math.Min(configurado, MaxDimensionConfigurable);
        }

        private static bool TryPng(byte[] bytes, out int ancho, out int alto)
        {
            ancho = 0;
            alto = 0;
            if (bytes.Length < 24)
                return false;

            if (bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47
                || bytes[4] != 0x0D || bytes[5] != 0x0A || bytes[6] != 0x1A || bytes[7] != 0x0A)
            {
                return false;
            }

            if (bytes[12] != (byte)'I' || bytes[13] != (byte)'H' || bytes[14] != (byte)'D' || bytes[15] != (byte)'R')
                return false;

            ancho = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
            alto = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
            return ancho > 0 && alto > 0;
        }

        private static bool TryJpeg(byte[] bytes, out int ancho, out int alto)
        {
            ancho = 0;
            alto = 0;
            if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                return false;

            var i = 2;
            while (i + 1 < bytes.Length)
            {
                if (bytes[i] != 0xFF)
                    return false;

                while (i < bytes.Length && bytes[i] == 0xFF)
                    i++;
                if (i >= bytes.Length)
                    return false;

                var marcador = bytes[i++];
                if (marcador == 0x00 || marcador == 0x01 || (marcador >= 0xD0 && marcador <= 0xD7))
                    continue;
                if (marcador == 0xD9 || marcador == 0xDA)
                    return false;
                if (i + 2 > bytes.Length)
                    return false;

                var longitud = (bytes[i] << 8) | bytes[i + 1];
                if (longitud < 2 || i + longitud > bytes.Length)
                    return false;

                if (EsSof(marcador))
                {
                    if (longitud < 7 || i + 6 >= bytes.Length)
                        return false;

                    alto = (bytes[i + 3] << 8) | bytes[i + 4];
                    ancho = (bytes[i + 5] << 8) | bytes[i + 6];
                    return ancho > 0 && alto > 0;
                }

                i += longitud;
            }

            return false;
        }

        private static bool TryWebp(byte[] bytes, out int ancho, out int alto)
        {
            ancho = 0;
            alto = 0;
            // Mínimo RIFF/WEBP + identificador de chunk (16 bytes). Cada rama
            // exige su longitud mínima real: VP8X/VP8 30 bytes, VP8L 25 bytes.
            if (bytes.Length < 16)
                return false;

            if (bytes[0] != (byte)'R' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F' || bytes[3] != (byte)'F'
                || bytes[8] != (byte)'W' || bytes[9] != (byte)'E' || bytes[10] != (byte)'B' || bytes[11] != (byte)'P')
            {
                return false;
            }

            // Chunk "VP8X" (WebP extendido): ancho/alto canónicos de 24 bits LE - 1.
            if (bytes[12] == (byte)'V' && bytes[13] == (byte)'P' && bytes[14] == (byte)'8' && bytes[15] == (byte)'X')
            {
                if (bytes.Length < 30)
                    return false;

                ancho = 1 + (bytes[24] | (bytes[25] << 8) | (bytes[26] << 16));
                alto = 1 + (bytes[27] | (bytes[28] << 8) | (bytes[29] << 16));
                return ancho > 0 && alto > 0;
            }

            // Chunk "VP8 " (lossy): start code 9D 01 2A y dimensiones de 14 bits LE.
            if (bytes[12] == (byte)'V' && bytes[13] == (byte)'P' && bytes[14] == (byte)'8' && bytes[15] == (byte)' ')
            {
                if (bytes.Length < 30 || bytes[23] != 0x9D || bytes[24] != 0x01 || bytes[25] != 0x2A)
                    return false;

                ancho = (bytes[26] | (bytes[27] << 8)) & 0x3FFF;
                alto = (bytes[28] | (bytes[29] << 8)) & 0x3FFF;
                return ancho > 0 && alto > 0;
            }

            // Chunk "VP8L" (lossless): firma 0x2F y 14 bits por dimensión (ancho-1, alto-1).
            if (bytes[12] == (byte)'V' && bytes[13] == (byte)'P' && bytes[14] == (byte)'8' && bytes[15] == (byte)'L')
            {
                if (bytes.Length < 25 || bytes[20] != 0x2F)
                    return false;

                var bits = (uint)(bytes[21] | (bytes[22] << 8) | (bytes[23] << 16) | (bytes[24] << 24));
                ancho = 1 + (int)(bits & 0x3FFF);
                alto = 1 + (int)((bits >> 14) & 0x3FFF);
                return ancho > 0 && alto > 0;
            }

            return false;
        }

        private static bool EsSof(byte marcador)
            => marcador == 0xC0 || marcador == 0xC1 || marcador == 0xC2 || marcador == 0xC3
                || marcador == 0xC5 || marcador == 0xC6 || marcador == 0xC7
                || marcador == 0xC9 || marcador == 0xCA || marcador == 0xCB
                || marcador == 0xCD || marcador == 0xCE || marcador == 0xCF;
    }
}
