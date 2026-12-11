using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class MapsterConfigTests
    {
        public MapsterConfigTests()
        {
            MapsterConfig.Configure();
        }

        [Fact]
        public void Gasto_A_GastoDto_DebeConvertirFechaYDescripcion()
        {
            var gasto = new Gasto
            {
                Fecha = new DateOnly(2026, 1, 2),
                TipoGasto = TipoGastoEnum.Combustible,
                CostoARS = 1500m,
                CostoUSD = 1.5m
            };

            var dto = gasto.Adapt<GastoDto>();

            Assert.Equal(new DateTime(2026, 1, 2), dto.Fecha);
            Assert.Equal("Combustible", dto.Descripcion);
            Assert.Equal(1500m, dto.CostoARS);
            Assert.False(dto.EsLabor);
        }

        [Fact]
        public void Riego_A_RiegoVM_DebeMapearVolumenYUnidad()
        {
            var riego = new Riego
            {
                HorasRiego = 2.5m,
                VolumenAgua = 100m,
                VolumenAguaM3 = 100m,
                IdUnidadVolumenAgua = 3
            };

            var vm = riego.Adapt<RiegoVM>();

            Assert.Equal(2.5m, vm.HorasRiego);
            Assert.Equal(100m, vm.VolumenAgua);
            Assert.Equal(100m, vm.VolumenAguaM3);
            Assert.Equal(3, vm.IdUnidadVolumenAgua);
        }
    }
}
