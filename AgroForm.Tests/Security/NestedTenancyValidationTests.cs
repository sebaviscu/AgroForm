using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Tests.Services;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Security
{
    /// <summary>
    /// Verifica con el AppDbContext/write guard reales que los grafos anidados
    /// no puedan asociar lotes a campañas de otra licencia y que la campaña
    /// nueva fije la FK de sus lotes hija.
    /// </summary>
    public class NestedTenancyValidationTests : ServiceTestBase
    {
        private readonly ILoteService _loteService;
        private readonly ICampaniaService _campaniaService;

        public NestedTenancyValidationTests()
        {
            _loteService = GetService<ILoteService>();
            _campaniaService = GetService<ICampaniaService>();
        }

        [Fact]
        public async Task CreateRange_RechazaCampaniaDeOtraLicenciaYNoPersisteLotes()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo propio", IdLicencia = 1 });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña ajena",
                IdLicencia = 2,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            var resultado = await _loteService.CreateRangeAsync(new List<Lote>
            {
                new()
                {
                    Id = 77,
                    Nombre = "Lote con campaña ajena",
                    IdCampo = 1,
                    IdCampania = 2
                }
            });

            Assert.False(resultado.Success);
            Assert.Equal("VALIDATION_ERROR", resultado.ErrorCode);
            Assert.Contains("campaña", resultado.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(DbContext.Lotes);
        }

        [Fact]
        public async Task CreateRange_ConCampaniaYCampoPropios_PersisteEnLaLicenciaActiva()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo propio", IdLicencia = 1 });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña propia",
                IdLicencia = 1,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            var resultado = await _loteService.CreateRangeAsync(new List<Lote>
            {
                new()
                {
                    Nombre = "Lote válido",
                    IdCampo = 1,
                    IdCampania = 1
                }
            });

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var lote = Assert.Single(resultado.Data);
            Assert.True(lote.Id > 0);
            Assert.Equal(1, lote.IdLicencia);
            Assert.Equal(1, lote.IdCampania);
            Assert.Equal("Lote válido", lote.Nombre);
            Assert.Single(DbContext.Lotes);
        }

        [Fact]
        public async Task CampaniaService_CreateAsync_ReiniciaIdYCampaniaDeLotesAnidados()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo propio", IdLicencia = 1 });
            var campania = new Campania
            {
                Nombre = "Campaña nueva",
                EstadosCampania = EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                Lotes = new List<Lote>
                {
                    new()
                    {
                        Id = 77,
                        Nombre = "Lote anidado",
                        IdCampo = 1,
                        IdCampania = 2,
                        IdLicencia = 2
                    }
                }
            };

            var resultado = await _campaniaService.CreateAsync(campania);

            Assert.True(resultado.Success, resultado.ErrorMessage);
            var lote = Assert.Single(resultado.Data.Lotes);
            Assert.NotEqual(77, lote.Id);
            Assert.Equal(resultado.Data.Id, lote.IdCampania);
            Assert.Equal(1, lote.IdLicencia);
        }
    }
}
