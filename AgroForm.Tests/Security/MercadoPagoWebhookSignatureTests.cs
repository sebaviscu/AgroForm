using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Utilities;
using Xunit;

namespace AgroForm.Tests.Security
{
    public class MercadoPagoWebhookSignatureTests
    {
        private const string Secreto = "secreto-webhook-test";

        private static string Firmar(string dataId, string requestId, string ts)
        {
            var manifest = $"id:{dataId};request-id:{requestId};ts:{ts};";
            var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secreto), Encoding.UTF8.GetBytes(manifest));
            return $"ts={ts},v1={Convert.ToHexString(hash).ToLowerInvariant()}";
        }

        private static string TsAhoraMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();

        [Fact]
        public void FirmaValida_EsAceptada()
        {
            var xSignature = Firmar("123", "req-1", TsAhoraMs());

            Assert.True(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Fact]
        public void FirmaConOtroDataId_EsRechazada()
        {
            var xSignature = Firmar("123", "req-1", TsAhoraMs());

            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "999", Secreto));
        }

        [Fact]
        public void FirmaConOtroRequestId_EsRechazada()
        {
            var xSignature = Firmar("123", "req-1", TsAhoraMs());

            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, "req-2", "123", Secreto));
        }

        [Fact]
        public void TsViejoEsUnReplay_EsRechazado()
        {
            var viejo = DateTimeOffset.UtcNow.AddMinutes(-11).ToUnixTimeMilliseconds().ToString();
            var xSignature = Firmar("123", "req-1", viejo);

            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Fact]
        public void TsFuturoFueraDeTolerancia_EsRechazado()
        {
            var futuro = DateTimeOffset.UtcNow.AddMinutes(11).ToUnixTimeMilliseconds().ToString();
            var xSignature = Firmar("123", "req-1", futuro);

            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Fact]
        public void TsDentroDeLaTolerancia_EsAceptado()
        {
            var hace9Min = DateTimeOffset.UtcNow.AddMinutes(-9).ToUnixTimeMilliseconds().ToString();
            var xSignature = Firmar("123", "req-1", hace9Min);

            Assert.True(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Fact]
        public void TsEnSegundos_SeInterpretaComoSegundos()
        {
            var hace1Min = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds().ToString();
            var xSignature = Firmar("123", "req-1", hace1Min);

            Assert.True(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Fact]
        public void TsNoNumerico_EsRechazado()
        {
            var xSignature = $"ts=abc,v1={new string('a', 64)}";

            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Theory]
        [InlineData("9223372036854775807")]
        [InlineData("-9223372036854775808")]
        [InlineData("999999999999999999")]
        [InlineData("-999999999999999999")]
        public void TsNumericoFueraDeRango_EsRechazadoSinLanzar(string ts)
        {
            var xSignature = $"ts={ts},v1={new string('a', 64)}";

            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Fact]
        public void FirmaConCaracteresNoHexadecimales_EsRechazada()
        {
            var ts = TsAhoraMs();
            var firma = Firmar("123", "req-1", ts);
            var adulterada = firma[..^1] + "z";

            Assert.False(MercadoPagoWebhookSignature.Validar(adulterada, "req-1", "123", Secreto));
        }

        [Fact]
        public void HeaderSinV1ConTsVigente_EsRechazado()
        {
            var xSignature = $"ts={TsAhoraMs()}";

            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, "req-1", "123", Secreto));
        }

        [Fact]
        public void HeaderMalFormado_EsRechazado()
        {
            Assert.False(MercadoPagoWebhookSignature.Validar("basura", "req-1", "123", Secreto));
            Assert.False(MercadoPagoWebhookSignature.Validar("ts=1,v1=", "req-1", "123", Secreto));
            Assert.False(MercadoPagoWebhookSignature.Validar("ts=1", "req-1", "123", Secreto));
            Assert.False(MercadoPagoWebhookSignature.Validar("ts", "req-1", "123", Secreto));
            Assert.False(MercadoPagoWebhookSignature.Validar("ts=1,v1=abc,sinIgual", "req-1", "123", Secreto));
        }

        [Fact]
        public void PartesConEspaciosYMayusculas_FirmanNormalizado()
        {
            var ts = TsAhoraMs();
            var firma = Firmar("123", "req-1", ts).ToUpperInvariant().Replace("TS=", "ts=").Replace("V1=", "v1=");
            var conEspacios = $" ts = {ts} , v1 = {firma.Split("v1=")[1]} ";

            Assert.True(MercadoPagoWebhookSignature.Validar(conEspacios, "req-1", "123", Secreto));
        }

        [Theory]
        [InlineData(null, "req-1", "123", Secreto)]
        [InlineData("ts=1,v1=abc", null, "123", Secreto)]
        [InlineData("ts=1,v1=abc", "req-1", null, Secreto)]
        [InlineData("ts=1,v1=abc", "req-1", "123", null)]
        [InlineData("", "req-1", "123", Secreto)]
        public void DatosFaltantes_EsRechazada(string? xSignature, string? xRequestId, string? dataId, string? secreto)
        {
            Assert.False(MercadoPagoWebhookSignature.Validar(xSignature, xRequestId, dataId, secreto));
        }
    }
}
