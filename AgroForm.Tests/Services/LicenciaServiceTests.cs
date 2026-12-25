using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using AgroForm.Web.Models;
using Mapster;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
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

        private static PlanLicencia Plan(int id, string codigo, bool activo = true)
            => new()
            {
                Id = id,
                Codigo = codigo,
                Nombre = codigo,
                Activo = activo,
                PrecioMensual = codigo == PlanLicencia.CodigoGratuito ? 0 : 29900,
                PeriodicidadMeses = 1,
                DiasPrueba = 30
            };

        private static IUserContext CrearSuperAdmin()
        {
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);
            userContext.SetupGet(u => u.UserName).Returns("root");
            return userContext.Object;
        }

        [Fact]
        public async Task GetAllAsync_SuperAdmin_DebeRetornarTodasLasLicencias()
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

            var service = CrearServicioConContexto(CrearSuperAdmin(), TenantAccessor);

            // Act
            var result = await service.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(3, result.Data.Count); // SuperAdmin: todas las licencias
        }

        [Fact]
        public async Task GetAllAsync_UsuarioDeLicencia_SoloDevuelveLaPropia()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Propia", Activo = true });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Ajena", Activo = true });
            await AddTestDataAsync(new Licencia { Id = 3, RazonSocial = "Otra ajena", Activo = true });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            var service = CrearServicioConContexto(userContext.Object, TenantAccessor);

            var result = await service.GetAllAsync();

            Assert.True(result.Success);
            var licencia = Assert.Single(result.Data!);
            Assert.Equal(1, licencia.Id);
            Assert.Equal("Propia", licencia.RazonSocial);
        }

        [Fact]
        public async Task GetAllAsync_UsuarioDeLicenciaSinLicenciaEnContexto_DevuelveVacio()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Propia", Activo = true });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);
            var service = CrearServicioConContexto(userContext.Object, TenantAccessor);

            var result = await service.GetAllAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data!);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_UsuarioDeLicencia_SoloDevuelveLaPropia()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Propia", Activo = true });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Ajena", Activo = true });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            var service = CrearServicioConContexto(userContext.Object, TenantAccessor);

            var result = await service.GetAllWithDetailsAsync();

            Assert.True(result.Success);
            var licencia = Assert.Single(result.Data!);
            Assert.Equal(1, licencia.Id);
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
        public async Task GetAllWithDetailsAsync_SuperAdmin_DebeRetornarTodasLasLicencias()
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

            var service = CrearServicioConContexto(CrearSuperAdmin(), TenantAccessor);

            // Act
            var result = await service.GetAllWithDetailsAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count); // SuperAdmin: todas las licencias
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
        public async Task UpdateAsync_CambiaPlan_ValidaActivoAplicaPruebaYAudita()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoGratuito, activo: true));
            await AddTestDataAsync(Plan(2, PlanLicencia.CodigoPremium, activo: true));
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 3, Codigo = "Inactivo", Nombre = "Inactivo", Activo = false, PeriodicidadMeses = 1
            });
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia plan", Activo = true, EsPrueba = true,
                EsPlanGratuito = true, IdPlan = 1
            });

            var invalido = await _licenciaService.UpdateAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia plan", Activo = true, IdPlan = 3
            });
            Assert.False(invalido.Success);
            Assert.Equal("VALIDATION_ERROR", invalido.ErrorCode);

            var result = await _licenciaService.UpdateAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia plan editada", Activo = true, EsPrueba = true, IdPlan = 2
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.IdPlan);
            Assert.False(result.Data.EsPlanGratuito);
            Assert.NotNull(result.Data.FechaFinPrueba);
            DbContext.ChangeTracker.Clear();
            var guardada = await DbContext.Licencias.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal(2, guardada.IdPlan);
            Assert.Equal("Licencia plan editada", guardada.RazonSocial);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Plan de licencia cambiado", auditoria.Accion);
            Assert.Equal(1, auditoria.IdLicenciaAfectada);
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

        private LicenciaService CrearServicioConContexto(IUserContext userContext, ITenantScopeAccessor accessor)
            => new(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Licencia>>.Instance,
                userContext,
                accessor);

        [Fact]
        public async Task GetByIdAsync_NoSuperAdminOtraLicencia_DevuelveNotFoundSinConsultar()
        {
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Empresa Ajena", Activo = true });
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns(1);

            // Si intentara consultar la base, el wrapper lanzaría: el guard
            // debe responder NOT_FOUND sin consultar.
            var uow = new RepositorioLicenciaFallaUnitOfWork(GetService<IUnitOfWork>());
            var service = new LicenciaService(
                uow,
                NullLogger<ServiceBase<Licencia>>.Instance,
                userContext.Object,
                TenantAccessor);

            var result = await service.GetByIdAsync(2);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró la licencia", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_SinLicenciaEnContexto_DevuelveNotFoundSinConsultar()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Empresa Propia", Activo = true });
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns((int?)null);

            var uow = new RepositorioLicenciaFallaUnitOfWork(GetService<IUnitOfWork>());
            var service = new LicenciaService(
                uow,
                NullLogger<ServiceBase<Licencia>>.Instance,
                userContext.Object,
                TenantAccessor);

            var result = await service.GetByIdAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdAsync_SuperAdmin_LeeCualquierLicencia()
        {
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Empresa Ajena", Activo = true });
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(true);

            var service = CrearServicioConContexto(userContext.Object, TenantAccessor);
            var result = await service.GetByIdAsync(2);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Id);
            Assert.Equal("Empresa Ajena", result.Data.RazonSocial);
        }

        [Fact]
        public async Task ObtenerParaLoginAsync_ConScopeDeLaLicencia_DevuelveLaPropia()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Empresa Propia", Activo = true });
            var accessor = new TenantScopeAccessor();
            var service = CrearServicioConContexto(Mock.Of<IUserContext>(), accessor);

            using (accessor.BeginScope(new TenantScope(1, null, 1, "login", esSuperAdmin: false)))
            {
                var result = await service.ObtenerParaLoginAsync(1);

                Assert.True(result.Success, result.ErrorMessage);
                Assert.Equal(1, result.Data!.Id);
            }
        }

        [Fact]
        public async Task ObtenerParaLoginAsync_SinScope_DevuelveNotFound()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Empresa Propia", Activo = true });
            // Sin scope explícito: Current null y no debe consultar la base.
            var accessor = new Mock<ITenantScopeAccessor>();
            accessor.SetupGet(a => a.Current).Returns((ITenantScope?)null);
            var service = CrearServicioConContexto(Mock.Of<IUserContext>(), accessor.Object);

            var result = await service.ObtenerParaLoginAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ObtenerParaLoginAsync_ConScopeDeOtraLicencia_DevuelveNotFound()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Empresa 1", Activo = true });
            await AddTestDataAsync(new Licencia { Id = 2, RazonSocial = "Empresa 2", Activo = true });
            var accessor = new TenantScopeAccessor();
            var service = CrearServicioConContexto(Mock.Of<IUserContext>(), accessor);

            using (accessor.BeginScope(new TenantScope(2, null, 2, "login", esSuperAdmin: false)))
            {
                var result = await service.ObtenerParaLoginAsync(1);

                Assert.False(result.Success);
                Assert.Equal("NOT_FOUND", result.ErrorCode);
            }
        }

        [Fact]
        public async Task ObtenerParaLoginAsync_ConScopeDeSistema_DevuelveNotFound()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Empresa 1", Activo = true });
            var accessor = new TenantScopeAccessor();
            var service = CrearServicioConContexto(Mock.Of<IUserContext>(), accessor);

            using (accessor.BeginSystemScope("scope de sistema no válido para login"))
            {
                var result = await service.ObtenerParaLoginAsync(1);

                Assert.False(result.Success);
                Assert.Equal("NOT_FOUND", result.ErrorCode);
            }
        }

        [Fact]
        public async Task GetByIdAsync_UsuarioDeLicenciaSinScope_AbreScopePropioYDevuelveLaPropia()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Empresa Propia", Activo = true });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            userContext.SetupGet(u => u.IdUsuario).Returns(7);
            userContext.SetupGet(u => u.UserName).Returns("u7");

            ITenantScope? scopeAbierto = null;
            var accessor = new Mock<ITenantScopeAccessor>();
            accessor.SetupGet(a => a.Current).Returns((ITenantScope?)null);
            accessor.Setup(a => a.BeginScope(It.IsAny<ITenantScope>()))
                .Callback<ITenantScope>(s => scopeAbierto = s)
                .Returns(Mock.Of<IDisposable>());

            var service = CrearServicioConContexto(userContext.Object, accessor.Object);

            var result = await service.GetByIdAsync(1);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, result.Data!.Id);
            Assert.NotNull(scopeAbierto);
            Assert.Equal(1, scopeAbierto!.IdLicencia);
            Assert.False(scopeAbierto.EsSuperAdmin);
            Assert.False(scopeAbierto.EsScopeSistema);
        }

        [Fact]
        public async Task GetByIdAsync_UsuarioDeLicenciaConScopeAjeno_DevuelveNotFound()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Empresa Propia", Activo = true });

            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns(1);

            var accessor = new TenantScopeAccessor();
            var service = CrearServicioConContexto(userContext.Object, accessor);

            using (accessor.BeginScope(new TenantScope(2, null, 9, "ajeno", esSuperAdmin: false)))
            {
                var result = await service.GetByIdAsync(1);

                Assert.False(result.Success);
                Assert.Equal("NOT_FOUND", result.ErrorCode);
            }
        }

        private LicenciaService CrearServicioConUnitOfWork(IUnitOfWork unitOfWork)
            => new(
                unitOfWork,
                NullLogger<ServiceBase<Licencia>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor);

        [Fact]
        public async Task UpdateAsync_ErrorAlConsultarLicencia_DevuelveDatabaseError()
        {
            var uow = new RepositorioLicenciaFallaUnitOfWork(GetService<IUnitOfWork>());
            var service = CrearServicioConUnitOfWork(uow);

            var result = await service.UpdateAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia caída", Activo = true, IdPlan = 2
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_CambiaPlanConUsuarioVacio_UsaUsuarioSistema()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoGratuito, activo: true));
            await AddTestDataAsync(Plan(2, PlanLicencia.CodigoPremium, activo: true));
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Sin usuario", Activo = true, IdPlan = 1
            });
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(u => u.UserName).Returns(string.Empty);
            userContext.SetupGet(u => u.IsSuperAdmin).Returns(false);
            userContext.SetupGet(u => u.IdLicencia).Returns(1);
            var service = new LicenciaService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Licencia>>.Instance,
                userContext.Object,
                TenantAccessor);

            var result = await service.UpdateAsync(new Licencia
            {
                Id = 1, RazonSocial = "Sin usuario editada", Activo = true, IdPlan = 2
            });

            Assert.True(result.Success, result.ErrorMessage);
            var auditoria = await DbContext.AuditoriasAdmin.AsNoTracking().SingleAsync();
            Assert.Equal("Plan de licencia cambiado", auditoria.Accion);
            Assert.Equal("sistema", auditoria.Usuario);
        }

        [Fact]
        public async Task UpdateAsync_ErrorAlGuardarAuditoriaDeCambioDePlan_DevuelveDatabaseError()
        {
            await AddTestDataAsync(Plan(1, PlanLicencia.CodigoGratuito, activo: true));
            await AddTestDataAsync(Plan(2, PlanLicencia.CodigoPremium, activo: true));
            await AddTestDataAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia auditoría", Activo = true, IdPlan = 1
            });
            var uow = new SegundoSaveFallaUnitOfWork(GetService<IUnitOfWork>());
            var service = CrearServicioConUnitOfWork(uow);

            var result = await service.UpdateAsync(new Licencia
            {
                Id = 1, RazonSocial = "Licencia auditoría editada", Activo = true, IdPlan = 2
            });

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        private sealed class RepositorioLicenciaFallaUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private int _llamadasLicencia;
            public RepositorioLicenciaFallaUnitOfWork(IUnitOfWork inner) => _inner = inner;
            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class
            {
                if (typeof(T) == typeof(Licencia))
                {
                    _llamadasLicencia++;
                    // La primera llamada es la del constructor de ServiceBase;
                    // la segunda es la consulta dentro de UpdateAsync.
                    if (_llamadasLicencia >= 2)
                        throw new InvalidOperationException("Repositorio de licencias caído.");
                }
                return _inner.Repository<T>();
            }
            public Task<int> SaveAsync() => _inner.SaveAsync();
        }

        private sealed class SegundoSaveFallaUnitOfWork : IUnitOfWork
        {
            private readonly IUnitOfWork _inner;
            private int _saves;
            public SegundoSaveFallaUnitOfWork(IUnitOfWork inner) => _inner = inner;
            public DbContext Context => _inner.Context;
            public IGenericRepository<T> Repository<T>() where T : class => _inner.Repository<T>();
            public Task<int> SaveAsync()
            {
                _saves++;
                if (_saves >= 2)
                    throw new InvalidOperationException("Fallo al guardar auditoría.");
                return _inner.SaveAsync();
            }
        }
    }
}
