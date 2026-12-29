using System;
using System.Security.Cryptography;
using System.Text;

namespace AgroForm.Business.Utilities
{
    /// <summary>
    /// Valida el header x-signature de los webhooks de Mercado Pago.
    /// Manifest: id:{data.id};request-id:{x-request-id};ts:{ts};
    /// </summary>
    public static class MercadoPagoWebhookSignature
    {
        public static bool Validar(string? xSignature, string? xRequestId, string? dataId, string? secreto)
        {
            if (string.IsNullOrWhiteSpace(xSignature)
                || string.IsNullOrWhiteSpace(xRequestId)
                || string.IsNullOrWhiteSpace(dataId)
                || string.IsNullOrWhiteSpace(secreto))
                return false;

            string? ts = null;
            string? v1 = null;

            foreach (var parte in xSignature.Split(','))
            {
                var kv = parte.Split('=', 2);
                if (kv.Length != 2)
                    continue;
                if (kv[0].Trim() == "ts")
                    ts = kv[1].Trim();
                if (kv[0].Trim() == "v1")
                    v1 = kv[1].Trim();
            }

            if (string.IsNullOrEmpty(ts) || string.IsNullOrEmpty(v1))
                return false;

            if (!long.TryParse(ts, out var tsValor))
                return false;

            // MP manda `ts` en milisegundos; se toleran segundos (webhooks
            // viejos o tests). Ventana de replay: ±10 minutos.
            // Un ts numérico fuera de rango es una firma inválida, no un error 500.
            DateTimeOffset emitido;
            try
            {
                emitido = tsValor > 10_000_000_000
                    ? DateTimeOffset.FromUnixTimeMilliseconds(tsValor)
                    : DateTimeOffset.FromUnixTimeSeconds(tsValor);
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }

            if ((DateTimeOffset.UtcNow - emitido).Duration() > TimeSpan.FromMinutes(10))
                return false;

            var manifest = $"id:{dataId};request-id:{xRequestId};ts:{ts};";
            var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secreto), Encoding.UTF8.GetBytes(manifest));
            var esperado = Convert.ToHexString(hash).ToLowerInvariant();

            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(esperado), Encoding.UTF8.GetBytes(v1.ToLowerInvariant()));
        }
    }
}
