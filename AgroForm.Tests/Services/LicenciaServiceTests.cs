using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Models;
using Mapster;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class LicenciaServiceTests : ServiceTestBase
    {
        private readonly ILicenciaService _licenciaService;

        public LicenciaServiceTests()
        {
            _licenciaService = GetService<ILicenciaService>();
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarTodasLasLicencias()
        {
            // Arrange
            var licencia1 = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa Premium", 
                NombreContacto = "Contacto Premium",
                Activo = true
            };
            var licencia2 = new Licencia 
            { 
                Id = 2, 
                RazonSocial = "Empresa Básica", 
                Activo = true
            };
            var licencia3 = new Licencia 
            { 
                Id = 3, 
                RazonSocial = "Empresa Test", 
                NombreContacto = "Contacto Test",
                Activo = false
            };

            await AddTestDataAsync(licencia1);
            await AddTestDataAsync(licencia2);
            await AddTestDataAsync(licencia3);

            // Act
            var result = await _licenciaService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(3, result.Data.Count); // Todas las licencias (sin filtro por licencia)
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarVacio_CuandoNoHayDatos()
        {
            // Act
            var result = await _licenciaService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_DebeRetornarTodasLasLicencias()
        {
            // Arrange
            var licencia1 = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa Premium", 
                NombreContacto = "Contacto Premium",
                Activo = true
            };
            var licencia2 = new Licencia 
            { 
                Id = 2, 
                RazonSocial = "Empresa Básica", 
                NombreContacto = "Contacto Básico",
                Activo = false
            };

            await AddTestDataAsync(licencia1);
            await AddTestDataAsync(licencia2);

            // Act
            var result = await _licenciaService.GetAllWithDetailsAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count); // Todas las licencias (sin filtro por licencia)
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var licencia = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa Test", 
                NombreContacto = "Contacto Test",
                Activo = true
            };
            await AddTestDataAsync(licencia);

            // Act
            var result = await _licenciaService.GetByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal("Empresa Test", result.Data.RazonSocial);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _licenciaService.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró la licencia", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var licencia = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa Test", 
                NombreContacto = "Contacto Test",
                Activo = true
            };
            await AddTestDataAsync(licencia);

            // Act
            var result = await _licenciaService.GetByIdWithDetailsAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
        }

        [Fact]
        public async Task CreateAsync_DebeCrearNuevaLicencia()
        {
            // Arrange
            var nuevaLicencia = new Licencia 
            { 
                RazonSocial = "Nueva Empresa", 
                NombreContacto = "Nuevo Contacto",
                Activo = true
            };

            // Act
            var result = await _licenciaService.CreateAsync(nuevaLicencia);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Id > 0); // Asignado automáticamente
            Assert.Equal(TestUserAuth.UserName, result.Data.RegistrationUser);
            Assert.NotNull(result.Data.RegistrationDate);
        }

        [Fact]
        public async Task UpdateAsync_DebeActualizarLicenciaExistente()
        {
            // Arrange
            var licenciaOriginal = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa Original", 
                NombreContacto = "Contacto Original",
                Activo = true,
                RegistrationDate = DateTime.Now.AddDays(-1),
                RegistrationUser = "usuario_original"
            };
            await AddTestDataAsync(licenciaOriginal);

            var licenciaActualizada = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa Actualizada", 
                NombreContacto = "Contacto Actualizado",
                Activo = false,
                RegistrationUser = "usuario_original" // Preservar el usuario original
            };

            // Act
            var result = await _licenciaService.UpdateAsync(licenciaActualizada);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Empresa Actualizada", result.Data.RazonSocial);
            Assert.Equal("Contacto Actualizado", result.Data.NombreContacto);
            Assert.False(result.Data.Activo);
            Assert.Equal("usuario_original", result.Data.RegistrationUser); // Preservado
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Arrange
            var licenciaInexistente = new Licencia 
            { 
                Id = 999, 
                RazonSocial = "Empresa Inexistente", 
                NombreContacto = "Contacto Inexistente",
                Activo = true
            };

            // Act
            var result = await _licenciaService.UpdateAsync(licenciaInexistente);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_ConservaEsPlanGratuitoTrue()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Empresa Gratis",
                Activo = true,
                EsPlanGratuito = true
            });

            var result = await _licenciaService.UpdateAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Empresa Gratis Editada",
                Activo = true,
                EsPlanGratuito = false
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.EsPlanGratuito);
            var guardada = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(guardada.EsPlanGratuito);
        }

        [Fact]
        public async Task UpdateAsync_MapeadaDesdeLicenciaVMSinCampo_ConservaEsPlanGratuitoTrue()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Empresa Gratis",
                Activo = true,
                EsPlanGratuito = true
            });
            var desdeVm = new LicenciaVM
            {
                Id = 1,
                RazonSocial = "Empresa desde VM",
                Activo = true
            }.Adapt<Licencia>();

            var result = await _licenciaService.UpdateAsync(desdeVm);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.True(result.Data!.EsPlanGratuito);
            var guardada = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(guardada.EsPlanGratuito);
        }

        [Fact]
        public async Task UpdateRangeAsync_ConservaEsPlanGratuitoTrue()
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Empresa Gratis",
                Activo = true,
                EsPlanGratuito = true
            });

            var result = await _licenciaService.UpdateRangeAsync(new List<Licencia>
            {
                new() { Id = 1, RazonSocial = "Empresa Gratis Editada", Activo = true, EsPlanGratuito = false }
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardada = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.True(guardada.EsPlanGratuito);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarLicenciaExistente()
        {
            // Arrange
            var licencia = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa a Eliminar", 
                NombreContacto = "Contacto a Eliminar",
                Activo = true
            };
            await AddTestDataAsync(licencia);

            // Act
            var result = await _licenciaService.DeleteAsync(1);

            // Assert
            Assert.True(result.Success);
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Act
            var result = await _licenciaService.DeleteAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarTrue_CuandoExiste()
        {
            // Arrange
            var licencia = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa Test", 
                NombreContacto = "Contacto Test",
                Activo = true
            };
            await AddTestDataAsync(licencia);

            // Act
            var exists = await _licenciaService.ExistsAsync(1);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarFalse_CuandoNoExiste()
        {
            // Act
            var exists = await _licenciaService.ExistsAsync(999);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        public async Task GetQuery_DebeRetornarQueryable()
        {
            // Arrange
            var licencia1 = new Licencia 
            { 
                Id = 1, 
                RazonSocial = "Empresa 1", 
                NombreContacto = "Contacto 1",
                Activo = true
            };
            var licencia2 = new Licencia 
            { 
                Id = 2, 
                RazonSocial = "Empresa 2", 
                NombreContacto = "Contacto 2",
                Activo = true
            };
            await AddTestDataAsync(licencia1);
            await AddTestDataAsync(licencia2);

            // Act
            var query = _licenciaService.GetQuery();

            // Assert
            Assert.NotNull(query);
            
            // Verificar que el query incluye todas las licencias (sin filtro por licencia)
            var resultados = await query.ToListAsync();
            Assert.Equal(2, resultados.Count); // Todas las licencias (sin filtro por licencia)
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_DebeCrearRelacionesLicenciasCultivos()
        {
            // Arrange: crear cultivos globales (IdLicencia = null)
            var cultivoGlobal1 = new Cultivo { Nombre = "Soja", IdLicencia = null, Orden = 1, Activo = true };
            var cultivoGlobal2 = new Cultivo { Nombre = "Maíz", IdLicencia = null, Orden = 2, Activo = true };
            await AddTestDataAsync(cultivoGlobal1);
            await AddTestDataAsync(cultivoGlobal2);

            var licencia = new Licencia
            {
                RazonSocial = "Empresa Test",
                NombreContacto = "Contacto Test",
                Activo = true
            };

            // Act
            var result = await _licenciaService.CreateLicenseWithAdminAsync(
                licencia,
                "Admin Test",
                "admin@test.com",
                "Password123!");

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Id > 0);

            // Verificar que se crearon las relaciones en LicenciasCultivos
            var licenciasCultivos = await DbContext.Set<LicenciasCultivos>()
                .Where(lc => lc.IdLicencia == result.Data.Id)
                .ToListAsync();

            Assert.Equal(2, licenciasCultivos.Count);
            
            var lcSoja = licenciasCultivos.First(lc => lc.IdCultivo == cultivoGlobal1.Id);
            Assert.True(lcSoja.Activo);
            Assert.Equal(1, lcSoja.Orden);

            var lcMaiz = licenciasCultivos.First(lc => lc.IdCultivo == cultivoGlobal2.Id);
            Assert.True(lcMaiz.Activo);
            Assert.Equal(2, lcMaiz.Orden);
        }

        [Fact]
        public async Task CreateLicenseWithAdminAsync_DebeCrearRelacionesLicenciasCatalogos()
        {
            // Arrange: crear catálogos globales (IdLicencia = null)
            var catalogoGlobal1 = new Catalogo { Nombre = "Glifosato", IdLicencia = null, Tipo = TipoCatalogoEnum.ProductoAgroquimico, Activo = true };
            var catalogoGlobal2 = new Catalogo { Nombre = "Urea", IdLicencia = null, Tipo = TipoCatalogoEnum.TipoFertilizante, Activo = true };
            await AddTestDataAsync(catalogoGlobal1);
            await AddTestDataAsync(catalogoGlobal2);

            var licencia = new Licencia
            {
                RazonSocial = "Empresa Test 2",
                NombreContacto = "Contacto Test 2",
                Activo = true
            };

            // Act
            var result = await _licenciaService.CreateLicenseWithAdminAsync(
                licencia,
                "Admin Test",
                "admin2@test.com",
                "Password123!");

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Id > 0);

            // Verificar que se crearon las relaciones en LicenciasCatalogos
            var licenciasCatalogos = await DbContext.Set<LicenciasCatalogos>()
                .Where(lc => lc.IdLicencia == result.Data.Id)
                .ToListAsync();

            Assert.Equal(2, licenciasCatalogos.Count);
            Assert.Contains(licenciasCatalogos, lc => lc.IdCatalogo == catalogoGlobal1.Id && lc.Activo);
            Assert.Contains(licenciasCatalogos, lc => lc.IdCatalogo == catalogoGlobal2.Id && lc.Activo);
        }

        [Fact]
        public async Task CreatePagarLicencia_DebeCrearPagoDeLaLicenciaActual()
        {
            // Arrange
            var pago = new PagoLicencia
            {
                IdLicencia = TestUserAuth.IdLicencia,
                TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                Precio = 1500m,
                Fecha = TimeHelper.GetArgentinaTime()
            };

            // Act
            var result = await _licenciaService.CreatePagarLicencia(pago);

            // Assert
            Assert.True(result.Success);
            var pagos = await DbContext.PagoLicencias.IgnoreQueryFilters().ToListAsync();
            Assert.Single(pagos);
            Assert.Equal(TestUserAuth.IdLicencia, pagos[0].IdLicencia);
            Assert.Equal(1500m, pagos[0].Precio);
        }

        [Fact]
        public async Task CreatePagarLicencia_DeOtraLicencia_DevuelveError()
        {
            // Arrange: el write guard debe impedir pagos de otra licencia.
            var pago = new PagoLicencia
            {
                IdLicencia = 2,
                TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                Precio = 1500m,
                Fecha = TimeHelper.GetArgentinaTime()
            };

            // Act
            var result = await _licenciaService.CreatePagarLicencia(pago);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Empty(await DbContext.PagoLicencias.IgnoreQueryFilters().ToListAsync());
        }

        [Fact]
        public async Task DeletePagoLicencia_DebeEliminarPagoPropio()
        {
            // Arrange
            var pago = new PagoLicencia
            {
                Id = 1,
                IdLicencia = TestUserAuth.IdLicencia,
                TipoPagoLicencia = TipoPagoLicenciaEnum.Mantenimiento,
                Precio = 1500m,
                Fecha = TimeHelper.GetArgentinaTime()
            };
            await AddTestDataAsync(pago);

            // Act
            var result = await _licenciaService.DeletePagoLicencia(1);

            // Assert
            Assert.True(result.Success);
            Assert.Empty(await DbContext.PagoLicencias.IgnoreQueryFilters().ToListAsync());
        }

        [Fact]
        public async Task DeletePagoLicencia_DebeRetornarNotFound_CuandoNoExiste()
        {
            var result = await _licenciaService.DeletePagoLicencia(999);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }
    }
}
