using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Envío Web Push (RFC 8030/8291/8292) con cifrado aes128gcm y VAPID ES256.
    /// Configuración: WebPush:PublicKey/PrivateKey (base64url, P-256), Subject,
    /// Habilitado, TimeoutSeconds y TTL. No envía nada si Habilitado=false.
    /// </summary>
    public class WebPushSenderService : IWebPushSenderService
    {
        private const int DefaultTimeoutSeconds = 10;
        private const int DefaultTtlSeconds = 86400;
        private const int MaxTitulo = 120;
        private const int MaxMensaje = 500;
        private const int RecordSize = 4096;
        private const string DefaultUrl = "/Alertas/Index";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<WebPushSenderService> _logger;

        public WebPushSenderService(
            IHttpClientFactory httpClientFactory,
            IConfiguration configuration,
            ILogger<WebPushSenderService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<WebPushResultDto> EnviarAsync(
            SuscripcionPush suscripcion,
            string titulo,
            string mensaje,
            string? url = null,
            CancellationToken cancellationToken = default)
        {
            if (!LeerBool("WebPush:Habilitado"))
                return Omitido("Web Push está deshabilitado.");

            if (suscripcion == null || string.IsNullOrWhiteSpace(suscripcion.Endpoint))
                return Error("Suscripción push inválida.", null, false);

            var endpoint = suscripcion.Endpoint.Trim();
            if (!SuscripcionPushService.EsEndpointValido(endpoint))
                return Error("El endpoint de la suscripción no es válido.", null, false);

            var publicKey = (_configuration["WebPush:PublicKey"] ?? string.Empty).Trim();
            var privateKey = (_configuration["WebPush:PrivateKey"] ?? string.Empty).Trim();
            var subject = (_configuration["WebPush:Subject"] ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(publicKey) || string.IsNullOrWhiteSpace(privateKey) || string.IsNullOrWhiteSpace(subject))
                return Omitido("Web Push no está configurado (claves VAPID o Subject faltantes).");

            byte[] body;
            string vapidHeader;
            try
            {
                var payload = ConstruirPayload(titulo, mensaje, url);
                var uaPublic = DecodificarBase64Url(suscripcion.P256dh);
                var authSecret = DecodificarBase64Url(suscripcion.Auth);
                if (uaPublic.Length != 65 || uaPublic[0] != 0x04 || authSecret.Length == 0)
                    return Error("Las claves de la suscripción push no son válidas.", null, false);

                var asKeys = GenerarClavesEfimeras();
                body = CifrarAes128Gcm(payload, uaPublic, authSecret, asKeys.PublicKey, asKeys.PrivateKey);
                vapidHeader = ConstruirVapidHeader(endpoint, subject, publicKey, privateKey);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo preparar el payload Web Push");
                return Omitido("La configuración Web Push no es válida.");
            }

            var timeoutSeconds = Math.Clamp(LeerEntero("WebPush:TimeoutSeconds", DefaultTimeoutSeconds), 1, 60);
            var ttl = Math.Clamp(LeerEntero("WebPush:TTL", DefaultTtlSeconds), 0, 2419200);

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
                request.Headers.TryAddWithoutValidation("Authorization", vapidHeader);
                request.Headers.TryAddWithoutValidation("TTL", ttl.ToString());
                request.Headers.TryAddWithoutValidation("Urgency", "normal");

                var content = new ByteArrayContent(body);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                content.Headers.ContentEncoding.Add("aes128gcm");
                request.Content = content;

                var client = _httpClientFactory.CreateClient("WebPush");
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                using var response = await client.SendAsync(request, timeoutCts.Token);
                var status = (int)response.StatusCode;

                if (response.IsSuccessStatusCode)
                    return new WebPushResultDto { Exito = true, StatusCode = status };

                if (status == 404 || status == 410)
                    return new WebPushResultDto
                    {
                        Exito = false,
                        SuscripcionExpirada = true,
                        StatusCode = status,
                        Error = "La suscripción push expiró o ya no existe."
                    };

                _logger.LogWarning("Web Push respondió {StatusCode}", status);
                return Error($"Web Push respondió con estado {status}.", status, false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return Error("Tiempo de espera agotado al enviar la notificación push.", null, false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error al enviar notificación Web Push");
                return Error("No se pudo enviar la notificación push.", null, false);
            }
        }

        internal static string ConstruirPayload(string? titulo, string? mensaje, string? url)
        {
            var tituloSeguro = Recortar(string.IsNullOrWhiteSpace(titulo) ? "Alerta RindeCampo" : titulo.Trim(), MaxTitulo);
            var mensajeSeguro = Recortar((mensaje ?? string.Empty).Trim(), MaxMensaje);
            var urlSegura = EsUrlInternaValida(url) ? url!.Trim() : DefaultUrl;

            return JsonSerializer.Serialize(new
            {
                title = tituloSeguro,
                body = mensajeSeguro,
                url = urlSegura,
                tag = "alerta"
            });
        }

        internal static bool EsUrlInternaValida(string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return false;
            var texto = url.Trim();
            return texto.StartsWith('/') && !texto.StartsWith("//", StringComparison.Ordinal)
                && !texto.Any(c => char.IsControl(c) || char.IsWhiteSpace(c));
        }

        private static string Recortar(string texto, int max)
            => texto.Length <= max ? texto : texto[..max];

        private static WebPushResultDto Omitido(string error) => new()
        {
            Exito = false,
            Omitido = true,
            Error = error
        };

        private static WebPushResultDto Error(string error, int? statusCode, bool expirada) => new()
        {
            Exito = false,
            Omitido = false,
            SuscripcionExpirada = expirada,
            StatusCode = statusCode,
            Error = error
        };

        private bool LeerBool(string clave)
            => bool.TryParse(_configuration[clave], out var valor) && valor;

        private int LeerEntero(string clave, int porDefecto)
            => int.TryParse(_configuration[clave], out var valor) ? valor : porDefecto;

        // ============================================================
        // Criptografía Web Push (RFC 8291)
        // ============================================================

        private sealed record ClavesEfimeras(byte[] PublicKey, byte[] PrivateKey);

        internal static byte[] DecodificarBase64Url(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return Array.Empty<byte>();

            var texto = valor.Trim().Replace('-', '+').Replace('_', '/');
            switch (texto.Length % 4)
            {
                case 2: texto += "=="; break;
                case 3: texto += "="; break;
                case 1: throw new FormatException("Base64url inválido.");
            }
            return Convert.FromBase64String(texto);
        }

        internal static string CodificarBase64Url(byte[] data)
            => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static ClavesEfimeras GenerarClavesEfimeras()
        {
            using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            var p = ecdh.ExportParameters(includePrivateParameters: true);
            return new ClavesEfimeras(ConstruirPuntoSinComprimir(p.Q), Ajustar32(p.D!));
        }

        private static byte[] Ajustar32(byte[] valor)
        {
            if (valor.Length == 32) return valor;
            var resultado = new byte[32];
            Buffer.BlockCopy(valor, 0, resultado, 32 - valor.Length, valor.Length);
            return resultado;
        }

        private static byte[] ConstruirPuntoSinComprimir(ECPoint punto)
        {
            var x = Ajustar32(punto.X!);
            var y = Ajustar32(punto.Y!);
            var raw = new byte[65];
            raw[0] = 0x04;
            Buffer.BlockCopy(x, 0, raw, 1, 32);
            Buffer.BlockCopy(y, 0, raw, 33, 32);
            return raw;
        }

        private static ECParameters ParsearPuntoPublico(byte[] raw)
        {
            if (raw.Length != 65 || raw[0] != 0x04)
                throw new FormatException("Punto P-256 inválido.");

            var x = new byte[32];
            var y = new byte[32];
            Buffer.BlockCopy(raw, 1, x, 0, 32);
            Buffer.BlockCopy(raw, 33, y, 0, 32);
            return new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = x, Y = y }
            };
        }

        internal static byte[] CifrarAes128Gcm(
            string payload,
            byte[] uaPublic,
            byte[] authSecret,
            byte[] asPublic,
            byte[] asPrivate)
        {
            var parametrosReceptor = ParsearPuntoPublico(uaPublic);
            using var receptor = ECDiffieHellman.Create(parametrosReceptor);
            using var emisor = ECDiffieHellman.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                D = asPrivate,
                Q = new ECPoint
                {
                    X = asPublic[1..33],
                    Y = asPublic[33..65]
                }
            });

            var secretoEcdh = emisor.DeriveRawSecretAgreement(receptor.PublicKey);
            var prkKey = HKDF.Extract(HashAlgorithmName.SHA256, secretoEcdh, authSecret);

            var keyInfo = new byte[14 + 65 + 65];
            Encoding.ASCII.GetBytes("WebPush: info\0").CopyTo(keyInfo, 0);
            Buffer.BlockCopy(uaPublic, 0, keyInfo, 14, 65);
            Buffer.BlockCopy(asPublic, 0, keyInfo, 14 + 65, 65);
            var ikm = HKDF.Expand(HashAlgorithmName.SHA256, prkKey, 32, keyInfo);

            var salt = RandomNumberGenerator.GetBytes(16);
            var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
            var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
            var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

            var plaintextBytes = Encoding.UTF8.GetBytes(payload);
            var plaintext = new byte[plaintextBytes.Length + 1];
            Buffer.BlockCopy(plaintextBytes, 0, plaintext, 0, plaintextBytes.Length);
            plaintext[^1] = 0x02; // último registro

            var header = new byte[16 + 4 + 1 + 65];
            Buffer.BlockCopy(salt, 0, header, 0, 16);
            header[16] = (byte)(RecordSize >> 24);
            header[17] = (byte)(RecordSize >> 16);
            header[18] = (byte)(RecordSize >> 8);
            header[19] = (byte)(RecordSize & 0xFF);
            header[20] = 65;
            Buffer.BlockCopy(asPublic, 0, header, 21, 65);

            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(cek, 16))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag, header);
            }

            var body = new byte[header.Length + ciphertext.Length + tag.Length];
            Buffer.BlockCopy(header, 0, body, 0, header.Length);
            Buffer.BlockCopy(ciphertext, 0, body, header.Length, ciphertext.Length);
            Buffer.BlockCopy(tag, 0, body, header.Length + ciphertext.Length, tag.Length);
            return body;
        }

        internal static string ConstruirVapidHeader(string endpoint, string subject, string publicKey, string privateKey)
        {
            var publicRaw = DecodificarBase64Url(publicKey);
            var privateRaw = Ajustar32(DecodificarBase64Url(privateKey));
            var parametros = ParsearPuntoPublico(publicRaw);
            parametros.D = privateRaw;

            var uri = new Uri(endpoint);
            var aud = $"{uri.Scheme}://{uri.Authority}";
            var exp = DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds();

            var headerJson = JsonSerializer.Serialize(new { typ = "JWT", alg = "ES256" });
            var claimsJson = JsonSerializer.Serialize(new { aud, exp, sub = subject });
            var signingInput = $"{CodificarBase64Url(Encoding.UTF8.GetBytes(headerJson))}.{CodificarBase64Url(Encoding.UTF8.GetBytes(claimsJson))}";

            using var ecdsa = ECDsa.Create(parametros);
            var firma = ecdsa.SignData(
                Encoding.ASCII.GetBytes(signingInput),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            var jwt = $"{signingInput}.{CodificarBase64Url(firma)}";

            return $"vapid t={jwt}, k={CodificarBase64Url(publicRaw)}";
        }
    }
}
