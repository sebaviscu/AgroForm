using System.Globalization;
using AgroForm.Business.Services;

namespace AgroForm.Tests.Services
{
    public class CapturaTextoHelperCoberturaExtraTests
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData("", "")]
        [InlineData("   ", "")]
        [InlineData("  Soja   de   primera  ", "soja de primera")]
        [InlineData("ÑANDÚ ÁRBOL", "nandu arbol")]
        [InlineData("CanciÓn", "cancion")]
        public void Normalizar_ValorConAcentosYEspacios_DevuelveTextoNormalizado(
            string? valor,
            string esperado)
        {
            var resultado = CapturaTextoHelper.Normalizar(valor);

            Assert.Equal(esperado, resultado);
        }

        [Fact]
        public void Normalizar_CaracterCombinado_RemueveMarcaDiacritica()
        {
            var resultado = CapturaTextoHelper.Normalizar("a\u0301b");

            Assert.Equal("ab", resultado);
        }

        [Theory]
        [InlineData(null, 5, null)]
        [InlineData("abc", 5, "abc")]
        [InlineData("abc", 3, "abc")]
        [InlineData("abcdef", 3, "abc")]
        [InlineData("abcdef", 0, "")]
        public void Truncar_SegunLongitud_DevuelveValorEsperado(
            string? valor,
            int maximo,
            string? esperado)
        {
            var resultado = CapturaTextoHelper.Truncar(valor, maximo);

            Assert.Equal(esperado, resultado);
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", null)]
        [InlineData("   ", null)]
        [InlineData("123", "123")]
        [InlineData("123,45", "123.45")]
        [InlineData("123.45", "123.45")]
        [InlineData("1.234,56", "1234.56")]
        [InlineData("1 234,56", "1234.56")]
        [InlineData("  12,5  ", "12.5")]
        [InlineData("-1.234,5", "-1234.5")]
        [InlineData("1.234.567", null)]
        [InlineData("1,2,3", null)]
        [InlineData("abc", null)]
        public void ParsearDecimal_TextoConSeparadores_DevuelveNumeroONulo(
            string? texto,
            string? esperado)
        {
            var esperadoDecimal = esperado == null
                ? (decimal?)null
                : decimal.Parse(esperado, CultureInfo.InvariantCulture);

            var resultado = CapturaTextoHelper.ParsearDecimal(texto);

            Assert.Equal(esperadoDecimal, resultado);
        }

        [Theory]
        [InlineData("lote 12", "12")]
        [InlineData("lote   12  ", "12")]
        [InlineData("lote ", "")]
        [InlineData("lote", "lote")]
        [InlineData("Lote 12", "Lote 12")]
        [InlineData("mi lote 3", "mi lote 3")]
        public void QuitarPrefijoLote_TextoNormalizado_QuitaSoloPrefijoMinuscula(
            string normalizado,
            string esperado)
        {
            var resultado = CapturaTextoHelper.QuitarPrefijoLote(normalizado);

            Assert.Equal(esperado, resultado);
        }
    }
}
