using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class EstadoFenologicoServiceCoberturaTests : ServiceTestBase
    {
        private readonly IEstadoFenologicoService _service;

        public EstadoFenologicoServiceCoberturaTests()
        {
            _service = GetService<IEstadoFenologicoService>();
        }

        private async Task<AppDbContext> CrearContextoLecturaAsync()
            => await GetService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

        private static EstadoFenologico CrearEstado(
            int id,
            int idCultivo = 1,
            string codigo = "E",
            string nombre = "Emergencia",
            int? idLicencia = 1,
            bool activo = true)
            => new()
            {
                Id = id,
                IdCultivo = idCultivo,
                Codigo = codigo,
                Nombre = nombre,
                Descripcion = "Descripción",
                Activo = activo,
                IdLicencia = idLicencia,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };

        [Fact]
        public async Task GetAllAsync_DebeRetornarGlobalesYPropiosYExcluirOtraLicencia()
        {
            await AddTestDataAsync(CrearEstado(1, 1, "G", "Global", null));
            await AddTestDataAsync(CrearEstado(2, 1, "P", "Propio", 1));
            await AddTestDataAsync(CrearEstado(3, 1, "O", "Otra Licencia", 2));

            var result = await _service.GetAllAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count);
            Assert.Contains(result.Data, e => e.Id == 1);
            Assert.Contains(result.Data, e => e.Id == 2);
            Assert.DoesNotContain(result.Data, e => e.Id == 3);
        }

        [Fact]
        public async Task GetByIdAsync_DeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearEstado(1, 1, "E", "Ajeno", 2));

            var result = await _service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_RegistroGlobal_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(CrearEstado(1, 1, "G", "Global", null));

            var result = await _service.UpdateAsync(new EstadoFenologico
            {
                Id = 1,
                IdCultivo = 1,
                Codigo = "G",
                Nombre = "Global Editado",
                Activo = false
            });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("El registro que intenta actualizar no existe.", result.ErrorMessage);

            await using var context = await CrearContextoLecturaAsync();
            var guardado = await context.EstadosFenologicos.IgnoreQueryFilters()
                .AsNoTracking().SingleAsync(e => e.Id == 1);
            Assert.Equal("Global", guardado.Nombre);
            Assert.True(guardado.Activo);
        }

        [Fact]
        public async Task DeleteAsync_RegistroGlobal_DevuelveNotFoundYNoElimina()
        {
            await AddTestDataAsync(CrearEstado(1, 1, "G", "Global", null));

            var result = await _service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("El registro que intenta eliminar no existe.", result.ErrorMessage);

            await using var context = await CrearContextoLecturaAsync();
            Assert.True(await context.EstadosFenologicos.IgnoreQueryFilters().AnyAsync(e => e.Id == 1));
        }

        [Fact]
        public async Task DeleteAsync_DeOtraLicencia_DevuelveNotFoundYNoElimina()
        {
            await AddTestDataAsync(CrearEstado(1, 1, "E", "Ajeno", 2));

            var result = await _service.DeleteAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);

            await using var context = await CrearContextoLecturaAsync();
            Assert.True(await context.EstadosFenologicos.IgnoreQueryFilters().AnyAsync(e => e.Id == 1));
        }

        [Fact]
        public async Task GetFenologicosByCultivoAsync_DeOtraLicencia_NoDevuelveRegistros()
        {
            await AddTestDataAsync(CrearEstado(1, 1, "E", "Propio", 1));
            await AddTestDataAsync(CrearEstado(2, 1, "E", "Ajeno", 2));

            var result = await _service.GetFenologicosByCultivoAsync(1);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data);
            Assert.Equal(1, result.Data[0].Id);
        }

        [Fact]
        public async Task GetFenologicosByCultivoAsync_CuandoFallaConsulta_DevuelveFailure()
        {
            DbContext.Dispose();

            var result = await _service.GetFenologicosByCultivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("Error al obtener Fenologicos por Cultivo", result.ErrorMessage);
            Assert.Equal(string.Empty, result.ErrorCode);
        }

        [Fact]
        public async Task ToggleActivoAsync_NoExiste_DevuelveNotFound()
        {
            var result = await _service.ToggleActivoAsync(999);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("El estado fenológico no existe.", result.ErrorMessage);
        }

        [Fact]
        public async Task ToggleActivoAsync_EstadoDeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(CrearEstado(1, 1, "E", "Ajeno", 2, activo: true));

            var result = await _service.ToggleActivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);

            await using var context = await CrearContextoLecturaAsync();
            var guardado = await context.EstadosFenologicos.IgnoreQueryFilters()
                .AsNoTracking().SingleAsync(e => e.Id == 1);
            Assert.True(guardado.Activo);
        }

        [Fact]
        public async Task ToggleActivoAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.ToggleActivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al alternar el estado.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateWithValidationAsync_CultivoGlobal_DebePermitirCrear()
        {
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Cultivo Global",
                Orden = 1,
                Activo = true,
                IdLicencia = null
            });

            var result = await _service.CreateWithValidationAsync(new EstadoFenologico
            {
                IdCultivo = 1,
                Codigo = "G",
                Nombre = "Estado Global",
                Activo = true
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(TestUserAuth.UserName, result.Data.RegistrationUser);
            Assert.NotNull(result.Data.RegistrationDate);
        }

        [Fact]
        public async Task CreateWithValidationAsync_CultivoInexistente_DevuelveValidationError()
        {
            var result = await _service.CreateWithValidationAsync(new EstadoFenologico
            {
                IdCultivo = 999,
                Codigo = "X",
                Nombre = "Estado"
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El cultivo no existe o no pertenece a su licencia.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateWithValidationAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.CreateWithValidationAsync(new EstadoFenologico
            {
                IdCultivo = 1,
                Codigo = "X",
                Nombre = "Estado"
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al crear el estado fenológico.", result.ErrorMessage);
        }
    }
}
