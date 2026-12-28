using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class CatalogoServiceCoberturaTests : ServiceTestBase
    {
        private readonly ICatalogoService _service;

        public CatalogoServiceCoberturaTests()
        {
            _service = GetService<ICatalogoService>();
        }

        private CatalogoService CrearServicioSinLicencia()
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            userContext.SetupGet(u => u.UserName).Returns("testuser");
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);

            return new CatalogoService(
                GetService<IUnitOfWork>(),
                Mock.Of<ILogger<CatalogoService>>(),
                userContext.Object,
                GetService<ITenantScopeAccessor>());
        }

        private async Task<AppDbContext> CrearContextoLecturaAsync()
            => await GetService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

        private static Catalogo CrearCatalogo(
            int id,
            string nombre,
            TipoCatalogoEnum tipo = TipoCatalogoEnum.Plaga,
            int? idLicencia = 1,
            bool activo = true)
            => new()
            {
                Id = id,
                Nombre = nombre,
                Tipo = tipo,
                Activo = activo,
                IdLicencia = idLicencia,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            };

        // ============================================================
        // GetByType / GetAllActive / GetVisibleByLicenseAsync
        // ============================================================

        [Fact]
        public async Task GetByType_CuandoFallaConsulta_DevuelveFailureSinCodigo()
        {
            DbContext.Dispose();

            var result = await _service.GetByType(TipoCatalogoEnum.Plaga);

            Assert.False(result.Success);
            Assert.Equal("Error al obtener Catálogos por tipo", result.ErrorMessage);
            Assert.Equal(string.Empty, result.ErrorCode);
        }

        [Fact]
        public async Task GetAllActive_CuandoFallaConsulta_DevuelveFailureSinCodigo()
        {
            DbContext.Dispose();

            var result = await _service.GetAllActive();

            Assert.False(result.Success);
            Assert.Equal("Error al obtener todos los Catálogos activos", result.ErrorMessage);
            Assert.Equal(string.Empty, result.ErrorCode);
        }

        [Fact]
        public async Task GetVisibleByLicenseAsync_DebeOrdenarPorNombre()
        {
            await AddTestDataAsync(CrearCatalogo(1, "Zeta", TipoCatalogoEnum.Plaga, 1));
            await AddTestDataAsync(CrearCatalogo(2, "Alfa", TipoCatalogoEnum.Maleza, null));
            await AddTestDataAsync(CrearCatalogo(3, "Media", TipoCatalogoEnum.Enfermedad, null));

            var result = await _service.GetVisibleByLicenseAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(new[] { 2, 3, 1 }, result.Data.Select(c => c.Id).ToArray());
        }

        [Fact]
        public async Task GetVisibleByLicenseAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetVisibleByLicenseAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al obtener los catálogos visibles.", result.ErrorMessage);
        }

        // ============================================================
        // GetAllForLicenseConfigAsync / GetByTipoForLicenseAsync
        // ============================================================

        [Fact]
        public async Task GetAllForLicenseConfigAsync_DebeRetornarGlobalesYPropiosOrdenados()
        {
            await AddTestDataAsync(CrearCatalogo(1, "Zeta", TipoCatalogoEnum.Plaga, null));
            await AddTestDataAsync(CrearCatalogo(2, "Beta", TipoCatalogoEnum.Maleza, null));
            await AddTestDataAsync(CrearCatalogo(3, "Alfa", TipoCatalogoEnum.Plaga, 1));
            await AddTestDataAsync(CrearCatalogo(4, "Otra Licencia", TipoCatalogoEnum.Plaga, 2));

            var result = await _service.GetAllForLicenseConfigAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(new[] { 3, 1, 2 }, result.Data.Select(c => c.Id).ToArray());
            Assert.DoesNotContain(result.Data, c => c.Id == 4);
        }

        [Fact]
        public async Task GetAllForLicenseConfigAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetAllForLicenseConfigAsync();

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al obtener los catálogos.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByTipoForLicenseAsync_DebeRetornarPropiosYGlobalesNoOcultosDelTipo()
        {
            await AddTestDataAsync(CrearCatalogo(1, "A Global Visible", TipoCatalogoEnum.Plaga, null));
            await AddTestDataAsync(CrearCatalogo(2, "B Global Oculto", TipoCatalogoEnum.Plaga, null));
            await AddTestDataAsync(CrearCatalogo(3, "C Propio", TipoCatalogoEnum.Plaga, 1));
            await AddTestDataAsync(CrearCatalogo(4, "D Global OcultaOtra", TipoCatalogoEnum.Plaga, null));
            await AddTestDataAsync(CrearCatalogo(5, "E Propio Maleza", TipoCatalogoEnum.Maleza, 1));
            await AddTestDataAsync(CrearCatalogo(6, "F Otra Licencia", TipoCatalogoEnum.Plaga, 2));

            await AddTestDataAsync(new LicenciasCatalogos
            {
                Id = 1,
                IdLicencia = 1,
                IdCatalogo = 2,
                Activo = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new LicenciasCatalogos
            {
                Id = 2,
                IdLicencia = 2,
                IdCatalogo = 4,
                Activo = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            });

            var result = await _service.GetByTipoForLicenseAsync(TipoCatalogoEnum.Plaga);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(new[] { 1, 3, 4 }, result.Data.Select(c => c.Id).ToArray());
            Assert.DoesNotContain(result.Data, c => c.Id == 2);
            Assert.DoesNotContain(result.Data, c => c.Id == 5);
            Assert.DoesNotContain(result.Data, c => c.Id == 6);
        }

        [Fact]
        public async Task GetByTipoForLicenseAsync_CuandoFallaConsulta_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.GetByTipoForLicenseAsync(TipoCatalogoEnum.Plaga);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Error al obtener Catálogos por tipo", result.ErrorMessage);
        }

        // ============================================================
        // ToggleActivoAsync
        // ============================================================

        [Fact]
        public async Task ToggleActivoAsync_CatalogoPropio_DebeAlternarActivoYAuditar()
        {
            await AddTestDataAsync(CrearCatalogo(1, "Propio", activo: true, idLicencia: 1));

            var result = await _service.ToggleActivoAsync(1);

            Assert.True(result.Success);
            await using var context = await CrearContextoLecturaAsync();
            var guardado = await context.Catalogos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.False(guardado.Activo);
            Assert.NotNull(guardado.ModificationDate);
            Assert.Equal(TestUserAuth.UserName, guardado.ModificationUser);
        }

        [Fact]
        public async Task ToggleActivoAsync_CatalogoGlobalODeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(CrearCatalogo(1, "Global", idLicencia: null, activo: true));
            await AddTestDataAsync(CrearCatalogo(2, "Otra", idLicencia: 2, activo: true));

            var global = await _service.ToggleActivoAsync(1);
            var otra = await _service.ToggleActivoAsync(2);

            Assert.False(global.Success);
            Assert.Equal("NOT_FOUND", global.ErrorCode);
            Assert.False(otra.Success);
            Assert.Equal("NOT_FOUND", otra.ErrorCode);

            await using var context = await CrearContextoLecturaAsync();
            var filas = await context.Catalogos.IgnoreQueryFilters().AsNoTracking().ToListAsync();
            Assert.True(filas.Single(c => c.Id == 1).Activo);
            Assert.True(filas.Single(c => c.Id == 2).Activo);
        }

        [Fact]
        public async Task ToggleActivoAsync_SinLicencia_DevuelveNoLicense()
        {
            var service = CrearServicioSinLicencia();

            var result = await service.ToggleActivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
            Assert.Equal("No hay una licencia activa.", result.ErrorMessage);
        }

        [Fact]
        public async Task ToggleActivoAsync_CuandoFallaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.ToggleActivoAsync(1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al alternar el estado.", result.ErrorMessage);
        }

        // ============================================================
        // CheckVisibilityAsync
        // ============================================================

        [Fact]
        public async Task CheckVisibilityAsync_SinRegistro_DevuelveTrue()
        {
            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_ConRegistroActivo_DevuelveTrue()
        {
            await AddTestDataAsync(new LicenciasCatalogos
            {
                Id = 1,
                IdLicencia = 1,
                IdCatalogo = 1,
                Activo = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_ConRegistroOculto_DevuelveFalse()
        {
            await AddTestDataAsync(new LicenciasCatalogos
            {
                Id = 1,
                IdLicencia = 1,
                IdCatalogo = 1,
                Activo = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.False(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_RegistroDeOtraLicencia_NoAfectaVisibilidadPropia()
        {
            await AddTestDataAsync(new LicenciasCatalogos
            {
                Id = 1,
                IdLicencia = 2,
                IdCatalogo = 1,
                Activo = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            });

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        [Fact]
        public async Task CheckVisibilityAsync_CuandoFallaConsulta_DevuelveTruePorDefecto()
        {
            DbContext.Dispose();

            var visible = await _service.CheckVisibilityAsync(1, 1);

            Assert.True(visible);
        }

        // ============================================================
        // SetVisibilityAsync (ramas no cubiertas)
        // ============================================================

        [Fact]
        public async Task SetVisibilityAsync_SinLicencia_DevuelveNoLicense()
        {
            var service = CrearServicioSinLicencia();

            var result = await service.SetVisibilityAsync(1, true);

            Assert.False(result.Success);
            Assert.Equal("NO_LICENSE", result.ErrorCode);
            Assert.Equal("No hay una licencia activa.", result.ErrorMessage);
        }

        [Fact]
        public async Task SetVisibilityAsync_CuandoFallaBase_DevuelveDatabaseError()
        {
            DbContext.Dispose();

            var result = await _service.SetVisibilityAsync(1, true);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("Ocurrió un problema al establecer la visibilidad.", result.ErrorMessage);
        }
    }
}
