using AgroForm.Business.Services;
using AgroForm.Model.Unidades;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class UnidadConversionHelperTests
    {
        private static UnidadMedida Unidad(string nombre, CategoriaUnidad categoria, decimal factor)
            => new()
            {
                Nombre = nombre,
                Sigla = nombre,
                Categoria = categoria,
                DimensionBase = DimensionBase.Area,
                FactorConversion = factor
            };

        [Fact]
        public void ACanonico_DebeMultiplicarPorElFactor()
        {
            var hectarea = Unidad("Hectárea", CategoriaUnidad.Superficie, 1m);
            var metroCuadrado = Unidad("Metro cuadrado", CategoriaUnidad.Superficie, 0.0001m);

            Assert.Equal(5m, UnidadConversionHelper.ACanonico(5m, hectarea));
            Assert.Equal(0.0005m, UnidadConversionHelper.ACanonico(5m, metroCuadrado));
        }

        [Fact]
        public void ACanonico_ConFactorCero_LanzaExcepcion()
        {
            var invalida = Unidad("Inválida", CategoriaUnidad.Superficie, 0m);

            Assert.Throws<InvalidOperationException>(() =>
                UnidadConversionHelper.ACanonico(1m, invalida));
        }

        [Fact]
        public void Convertir_MismaCategoria_DebeConvertirCorrectamente()
        {
            var hectarea = Unidad("Hectárea", CategoriaUnidad.Superficie, 1m);
            var metroCuadrado = Unidad("Metro cuadrado", CategoriaUnidad.Superficie, 0.0001m);

            Assert.Equal(10000m, UnidadConversionHelper.Convertir(1m, hectarea, metroCuadrado));
            Assert.Equal(2.5m, UnidadConversionHelper.Convertir(25000m, metroCuadrado, hectarea));
        }

        [Fact]
        public void Convertir_CategoriasDistintas_LanzaExcepcion()
        {
            var hectarea = Unidad("Hectárea", CategoriaUnidad.Superficie, 1m);
            var kilogramo = Unidad("Kilogramo", CategoriaUnidad.Peso, 1m);

            Assert.Throws<InvalidOperationException>(() =>
                UnidadConversionHelper.Convertir(1m, hectarea, kilogramo));
        }

        [Fact]
        public void Convertir_FactorOrigenCero_LanzaExcepcion()
        {
            var origen = Unidad("Origen", CategoriaUnidad.Superficie, 0m);
            var destino = Unidad("Destino", CategoriaUnidad.Superficie, 1m);

            Assert.Throws<InvalidOperationException>(() =>
                UnidadConversionHelper.Convertir(1m, origen, destino));
        }

        [Fact]
        public void Convertir_FactorDestinoCero_LanzaExcepcion()
        {
            var origen = Unidad("Origen", CategoriaUnidad.Superficie, 1m);
            var destino = Unidad("Destino", CategoriaUnidad.Superficie, 0m);

            Assert.Throws<InvalidOperationException>(() =>
                UnidadConversionHelper.Convertir(1m, origen, destino));
        }
    }
}
