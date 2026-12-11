using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Unidades;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class UnidadMedidaServiceTests : ServiceTestBase
    {
        private readonly UnidadMedidaService _service;

        public UnidadMedidaServiceTests()
        {
            _service = new UnidadMedidaService(DbContext);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarUnidad_CuandoExiste()
        {
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 1,
                Nombre = "Hectárea",
                Sigla = "ha",
                Categoria = CategoriaUnidad.Superficie,
                DimensionBase = DimensionBase.Area,
                FactorConversion = 1m
            });

            var unidad = await _service.GetByIdAsync(1);

            Assert.NotNull(unidad);
            Assert.Equal("Hectárea", unidad!.Nombre);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNull_CuandoNoExiste()
        {
            var unidad = await _service.GetByIdAsync(999);

            Assert.Null(unidad);
        }

        [Fact]
        public async Task GetConfigUnidadesAsync_DebeRetornarSoloActivasYOrdenadas()
        {
            await AddTestDataAsync(new TipoActividad { Id = 1, Nombre = "Siembra" });
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 10,
                Nombre = "Hectárea",
                Sigla = "ha",
                Categoria = CategoriaUnidad.Superficie,
                DimensionBase = DimensionBase.Area,
                FactorConversion = 1m
            });
            await AddTestDataAsync(new UnidadMedida
            {
                Id = 11,
                Nombre = "Metro cuadrado",
                Sigla = "m2",
                Categoria = CategoriaUnidad.Superficie,
                DimensionBase = DimensionBase.Area,
                FactorConversion = 0.0001m
            });

            await AddTestDataAsync(new CampoLaborUnidad
            {
                Id = 1,
                IdTipoActividad = 1,
                NombreCampo = "Superficie",
                NombrePropiedad = "Superficie",
                Etiqueta = "Superficie",
                Requerido = true,
                Orden = 1,
                Activo = true
            });
            await AddTestDataAsync(new CampoLaborUnidad
            {
                Id = 2,
                IdTipoActividad = 1,
                NombreCampo = "Densidad",
                NombrePropiedad = "Densidad",
                Etiqueta = "Densidad",
                Orden = 2,
                Activo = true
            });
            await AddTestDataAsync(new CampoLaborUnidad
            {
                Id = 3,
                IdTipoActividad = 1,
                NombreCampo = "Inactivo",
                NombrePropiedad = "Inactivo",
                Etiqueta = "Inactivo",
                Orden = 0,
                Activo = false
            });

            await AddTestDataAsync(new CampoLaborUnidadPermitida
            {
                Id = 1,
                IdCampoLaborUnidad = 1,
                IdUnidadMedida = 10,
                EsPredeterminado = true,
                Orden = 1
            });
            await AddTestDataAsync(new CampoLaborUnidadPermitida
            {
                Id = 2,
                IdCampoLaborUnidad = 1,
                IdUnidadMedida = 11,
                EsPredeterminado = false,
                Orden = 2
            });
            await AddTestDataAsync(new CampoLaborUnidadPermitida
            {
                Id = 3,
                IdCampoLaborUnidad = 2,
                IdUnidadMedida = 10,
                EsPredeterminado = true,
                Orden = 1
            });

            var config = await _service.GetConfigUnidadesAsync(1);

            Assert.Equal(2, config.Count);
            Assert.Equal("Superficie", config[0].NombreCampo);
            Assert.Equal("Densidad", config[1].NombreCampo);
            Assert.Equal(10, config[0].IdUnidadPredeterminada);
            Assert.Equal(2, config[0].Unidades.Count);
            Assert.Contains(config[0].Unidades, u => u.Id == 10 && u.EsPredeterminado);
            Assert.Contains(config[0].Unidades, u => u.Id == 11 && !u.EsPredeterminado);
        }

        [Fact]
        public async Task ValidarUnidadPermitidaAsync_DebeValidarSoloConfiguracionesExistentes()
        {
            await AddTestDataAsync(new CampoLaborUnidadPermitida
            {
                Id = 1,
                IdCampoLaborUnidad = 1,
                IdUnidadMedida = 10,
                EsPredeterminado = true,
                Orden = 1
            });

            Assert.True(await _service.ValidarUnidadPermitidaAsync(1, 10));
            Assert.False(await _service.ValidarUnidadPermitidaAsync(1, 11));
            Assert.False(await _service.ValidarUnidadPermitidaAsync(999, 10));
        }
    }
}
