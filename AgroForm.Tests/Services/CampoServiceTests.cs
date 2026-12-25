using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class CampoServiceTests : ServiceTestBase
    {
        private readonly ICampoService _campoService;

        public CampoServiceTests()
        {
            _campoService = GetService<ICampoService>();
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var campo1 = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Norte", 
                Ubicacion = "Ubicación campo norte",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campo2 = new Campo 
            { 
                Id = 2, 
                Nombre = "Campo Sur", 
                Ubicacion = "Ubicación campo sur",
                SuperficieHectareas = 200,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campoOtraLicencia = new Campo 
            { 
                Id = 3, 
                Nombre = "Campo Otra Licencia", 
                Ubicacion = "Ubicación campo otra licencia",
                SuperficieHectareas = 300,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            await AddTestDataAsync(campo1);
            await AddTestDataAsync(campo2);
            await AddTestDataAsync(campoOtraLicencia);

            // Act
            var result = await _campoService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count); // Solo los de licencia 1
            Assert.All(result.Data, c => Assert.Equal(1, c.IdLicencia));
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarVacio_CuandoNoHayDatos()
        {
            // Act
            var result = await _campoService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var campo1 = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Norte", 
                Ubicacion = "Ubicación campo norte",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campoOtraLicencia = new Campo 
            { 
                Id = 2, 
                Nombre = "Campo Otra Licencia", 
                Ubicacion = "Ubicación campo otra licencia",
                SuperficieHectareas = 300,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            // Agregar lotes relacionados para que el filtro Lotes.Any() funcione
            var lote1 = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Test", 
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };

            await AddTestDataAsync(lote1);
            await AddTestDataAsync(campo1);
            await AddTestDataAsync(campoOtraLicencia);

            // Act
            var result = await _campoService.GetAllWithDetailsAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data); // Solo el de licencia 1
            Assert.Equal(1, result.Data[0].IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var campo = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Test", 
                IdLicencia = 1
            };
            await AddTestDataAsync(campo);

            // Act
            var result = await _campoService.GetByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal("Campo Test", result.Data.Nombre);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _campoService.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró el registro", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdDeOtraLicencia()
        {
            // Arrange
            var campoOtraLicencia = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Otra Licencia", 
                IdLicencia = 2
            };
            await AddTestDataAsync(campoOtraLicencia);

            // Act
            var result = await _campoService.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var campo = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Test", 
                IdLicencia = 1
            };
            await AddTestDataAsync(campo);

            // Act
            var result = await _campoService.GetByIdWithDetailsAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task CreateAsync_DebeAsignarLicenciaYAuditoria()
        {
            // Arrange
            var nuevoCampo = new Campo 
            { 
                Nombre = "Nuevo Campo", 
                // No asignar IdLicencia: la completa el write guard
            };

            // Act
            var result = await _campoService.CreateAsync(nuevoCampo);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(TestUserAuth.IdLicencia, result.Data.IdLicencia);
            Assert.Equal(TestUserAuth.UserName, result.Data.RegistrationUser);
            Assert.NotNull(result.Data.RegistrationDate);
        }

        [Fact]
        public async Task UpdateAsync_DebePreservarDatosOriginales()
        {
            // Arrange
            var campoOriginal = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Original", 
                IdLicencia = 1,
                RegistrationDate = DateTime.Now.AddDays(-1),
                RegistrationUser = "usuario_original"
            };
            await AddTestDataAsync(campoOriginal);

            var campoActualizado = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Actualizado", 
                IdLicencia = 1
            };

            // Act
            var result = await _campoService.UpdateAsync(campoActualizado);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Campo Actualizado", result.Data.Nombre);
            Assert.Equal("usuario_original", result.Data.RegistrationUser); // Preservado
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Arrange
            var campoInexistente = new Campo 
            { 
                Id = 999, 
                Nombre = "Campo Inexistente", 
                IdLicencia = 1,
            };

            // Act
            var result = await _campoService.UpdateAsync(campoInexistente);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_DeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Ajeno",
                IdLicencia = 2,
                RegistrationUser = "otro"
            });

            var payload = new Campo
            {
                Id = 1,
                Nombre = "Campo Hackeado",
                IdLicencia = 1
            };

            var result = await _campoService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardado = await DbContext.Campos.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campo Ajeno", guardado.Nombre);
            Assert.Equal(2, guardado.IdLicencia);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarSoloDeLicenciaActual()
        {
            // Arrange
            var campoMismaLicencia = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Misma Licencia", 
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campoOtraLicencia = new Campo 
            { 
                Id = 2, 
                Nombre = "Campo Otra Licencia", 
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };
            await AddTestDataAsync(campoMismaLicencia);
            await AddTestDataAsync(campoOtraLicencia);

            // Act
            var result = await _campoService.DeleteAsync(1);

            // Assert
            Assert.True(result.Success);
            
            // Verificar que solo se eliminó el de la licencia correcta
            // El campo de otra licencia todavía debe existir en la base de datos
            var campoRestante = await DbContext.Campos.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == 2);
            Assert.NotNull(campoRestante); // El de otra licencia todavía existe
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoEsDeOtraLicencia()
        {
            // Arrange
            var campoOtraLicencia = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Otra Licencia", 
                IdLicencia = 2
            };
            await AddTestDataAsync(campoOtraLicencia);

            // Act
            var result = await _campoService.DeleteAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.NotNull(await DbContext.Campos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1));
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoNoExiste()
        {
            // Act
            var result = await _campoService.DeleteAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarTrue_CuandoExiste()
        {
            // Arrange
            var campo = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Test", 
                IdLicencia = 1
            };
            await AddTestDataAsync(campo);

            // Act
            var exists = await _campoService.ExistsAsync(1);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarFalse_CuandoNoExiste()
        {
            // Act
            var exists = await _campoService.ExistsAsync(999);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        public async Task GetQuery_DebeRetornarQueryableConFiltros()
        {
            // Arrange
            var campo1 = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo 1", 
                IdLicencia = 1
            };
            var campo2 = new Campo 
            { 
                Id = 2, 
                Nombre = "Campo 2", 
                IdLicencia = 2
            };
            await AddTestDataAsync(campo1);
            await AddTestDataAsync(campo2);

            // Act
            var query = _campoService.GetQuery();

            // Assert
            Assert.NotNull(query);
            
            // Verificar que el query incluye solo los de la licencia actual
            var resultados = await query.ToListAsync();
            Assert.Single(resultados); // Solo el de licencia 1
            Assert.Equal(1, resultados[0].IdLicencia);
        }

        // --- Tests para GetHistorialByIdAsync ---

        [Fact]
        public async Task GetHistorialByIdAsync_DebeRetornarCampoConLotesYCiclos_CuandoExiste()
        {
            // Arrange
            var campo = new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);

            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña 2024",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campania);

            var cultivo = new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                Activo = true
            };
            await AddTestDataAsync(cultivo);

            var lote = new Lote
            {
                Id = 1,
                Nombre = "Lote Test",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(lote);

            var ciclo = new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCampania = 1,
                IdCultivo = 1,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                Epoca = EnumClass.EpocaSiembra.primera,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(ciclo);

            // Act
            var result = await _campoService.GetHistorialByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Single(result.Data.Lotes);
            Assert.Single(result.Data.Lotes.First().CicloCultivos);
        }

        [Fact]
        public async Task GetHistorialByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _campoService.GetHistorialByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        // ============================================================
        // Límites del Plan Gratuito
        // ============================================================

        private Task SembrarLicenciaAsync(bool esPlanGratuito = true)
            => AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });

        [Fact]
        public async Task CreateAsync_PlanGratuitoConCampoExistente_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo existente", IdLicencia = 1 });

            var result = await _campoService.CreateAsync(new Campo { Nombre = "Segundo campo" });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("1 campo", result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync(c => c.IdLicencia == 1));
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoSuperficieMayorA200_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();

            var result = await _campoService.CreateAsync(new Campo
            {
                Nombre = "Campo grande",
                SuperficieHectareas = 250
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanNoGratuito_PermiteVariosCampos()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo existente", IdLicencia = 1 });

            var result = await _campoService.CreateAsync(new Campo
            {
                Nombre = "Segundo campo",
                SuperficieHectareas = 500
            });

            Assert.True(result.Success);
            Assert.Equal(2, await DbContext.Campos.CountAsync(c => c.IdLicencia == 1));
        }

        [Fact]
        public async Task CreateRangeAsync_PlanGratuito_UnCampoPermite()
        {
            await SembrarLicenciaAsync();

            var result = await _campoService.CreateRangeAsync(new List<Campo>
            {
                new() { Nombre = "Campo único", SuperficieHectareas = 100 }
            });

            Assert.True(result.Success);
            Assert.Single(result.Data);
        }

        [Fact]
        public async Task CreateRangeAsync_PlanGratuito_DosCamposRechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();

            var result = await _campoService.CreateRangeAsync(new List<Campo>
            {
                new() { Nombre = "Campo 1" },
                new() { Nombre = "Campo 2" }
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task UpdateAsync_PlanGratuito_MismoCampoPermite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo original",
                SuperficieHectareas = 100,
                IdLicencia = 1
            });

            var result = await _campoService.UpdateAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo actualizado",
                SuperficieHectareas = 200
            });

            Assert.True(result.Success);
            Assert.Equal(200, result.Data!.SuperficieHectareas);
        }

        [Fact]
        public async Task UpdateAsync_PlanGratuitoSuperficieMayorA200_RechazaYNoModifica()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo original",
                SuperficieHectareas = 100,
                IdLicencia = 1
            });

            var result = await _campoService.UpdateAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo actualizado",
                SuperficieHectareas = 250
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            var guardado = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campo original", guardado.Nombre);
            Assert.Equal(100, guardado.SuperficieHectareas);
        }

        // ============================================================
        // Lotes anidados, superficies inválidas y rangos
        // ============================================================

        private Task SembrarCampaniaAsync(int id = 1, int idLicencia = 1)
            => AddTestDataAsync(new Campania
            {
                Id = id,
                Nombre = $"Campaña {id}",
                IdLicencia = idLicencia,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

        private static List<Lote> CrearLotes(int cantidad, decimal? superficie = null)
            => Enumerable.Range(1, cantidad)
                .Select(i => new Lote
                {
                    Nombre = $"Lote {i}",
                    SuperficieHectareas = superficie
                })
                .ToList();

        private CampoService CrearServicioConUsuario(int? idLicencia, int? idCampania)
        {
            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns(idLicencia);
            user.SetupGet(u => u.IdCampaña).Returns(idCampania);
            user.SetupGet(u => u.IdUsuario).Returns(1);
            user.SetupGet(u => u.UserName).Returns("testuser");
            user.SetupGet(u => u.IsSuperAdmin).Returns(false);

            return new CampoService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campo>>.Instance,
                user.Object,
                new PlanLicenciaService(GetService<IUnitOfWork>(), NullLogger<PlanLicenciaService>.Instance, user.Object));
        }

        [Fact]
        public async Task CreateAsync_ConLotesAnidadosDentroDelLimite_Permite()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo con lotes",
                SuperficieHectareas = 100,
                Lotes = CrearLotes(2, 50)
            };

            var result = await _campoService.CreateAsync(campo);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Lotes.Count);
            Assert.Equal(2, await DbContext.Lotes.CountAsync());
            var lotes = await DbContext.Lotes.AsNoTracking().ToListAsync();
            Assert.All(lotes, l =>
            {
                Assert.Equal(result.Data.Id, l.IdCampo);
                Assert.Equal(1, l.IdCampania);
                Assert.Equal(1, l.IdLicencia);
            });
        }

        [Fact]
        public async Task CreateAsync_ConLotesAnidadosExcedenCantidad_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo con 11 lotes",
                Lotes = CrearLotes(11)
            };

            var result = await _campoService.CreateAsync(campo);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("10 lotes", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLotesAnidadosExcedenSuperficie_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo con lotes grandes",
                Lotes = new List<Lote>
                {
                    new() { Nombre = "Lote 1", SuperficieHectareas = 150 },
                    new() { Nombre = "Lote 2", SuperficieHectareas = 60 }
                }
            };

            var result = await _campoService.CreateAsync(campo);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLotesAnidadosIdCampaniaAjena_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo con lote ajeno",
                Lotes = new List<Lote>
                {
                    new() { Nombre = "Lote ajeno", SuperficieHectareas = 10, IdCampania = 2 }
                }
            };

            var result = await _campoService.CreateAsync(campo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLotesAnidadosSinCampaniaActiva_Rechaza()
        {
            await SembrarLicenciaAsync();
            var service = CrearServicioConUsuario(1, null);
            var campo = new Campo
            {
                Nombre = "Campo sin campaña",
                Lotes = CrearLotes(1, 10)
            };

            var result = await service.CreateAsync(campo);

            Assert.False(result.Success);
            Assert.Equal("NO_CAMPAIGN", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLotesAnidadosCampaniaActivaAjena_Rechaza()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync(id: 2, idLicencia: 2);
            var service = CrearServicioConUsuario(1, 2);
            var campo = new Campo
            {
                Nombre = "Campo campaña ajena",
                Lotes = CrearLotes(1, 10)
            };

            var result = await service.CreateAsync(campo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLoteAnidadoSuperficieNegativa_Rechaza()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo con lote negativo",
                Lotes = CrearLotes(1, -5)
            };

            var result = await _campoService.CreateAsync(campo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_ConLotesAnidadosDentroDelLimite_Permite()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo rango",
                Lotes = CrearLotes(2, 50)
            };

            var result = await _campoService.CreateRangeAsync(new List<Campo> { campo });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_ConLotesAnidadosExcedidos_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo rango excedido",
                Lotes = CrearLotes(11)
            };

            var result = await _campoService.CreateRangeAsync(new List<Campo> { campo });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task UpdateRangeAsync_PlanGratuitoMismoCampo_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo original",
                SuperficieHectareas = 100,
                IdLicencia = 1
            });

            var result = await _campoService.UpdateRangeAsync(new List<Campo>
            {
                new() { Id = 1, Nombre = "Campo actualizado", SuperficieHectareas = 150 }
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campo actualizado", guardado.Nombre);
            Assert.Equal(150, guardado.SuperficieHectareas);
        }

        [Fact]
        public async Task UpdateRangeAsync_PlanGratuitoSuperficieMayorA200_RechazaYNoModifica()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo original",
                SuperficieHectareas = 100,
                IdLicencia = 1
            });

            var result = await _campoService.UpdateRangeAsync(new List<Campo>
            {
                new() { Id = 1, Nombre = "Campo actualizado", SuperficieHectareas = 250 }
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            var guardado = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campo original", guardado.Nombre);
        }

        [Fact]
        public async Task UpdateRangeAsync_SuperficieNegativa_Rechaza()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", SuperficieHectareas = 100, IdLicencia = 1 });

            var result = await _campoService.UpdateRangeAsync(new List<Campo>
            {
                new() { Id = 1, Nombre = "Campo", SuperficieHectareas = -1 }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-10)]
        public async Task CreateAsync_SuperficieCeroONegativa_Rechaza(decimal superficie)
        {
            await SembrarLicenciaAsync();

            var result = await _campoService.CreateAsync(new Campo
            {
                Nombre = "Campo inválido",
                SuperficieHectareas = superficie
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-10)]
        public async Task UpdateAsync_SuperficieCeroONegativa_Rechaza(decimal superficie)
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", SuperficieHectareas = 100, IdLicencia = 1 });

            var result = await _campoService.UpdateAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo",
                SuperficieHectareas = superficie
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_SuperficieCero_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();

            var result = await _campoService.CreateRangeAsync(new List<Campo>
            {
                new() { Nombre = "Campo inválido", SuperficieHectareas = 0 }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task ValidateAsync_SuperficieCeroONegativa_RechazaYPositivaONula_Permite()
        {
            var negativa = await _campoService.ValidateAsync(new Campo { SuperficieHectareas = -1 });
            var cero = await _campoService.ValidateAsync(new Campo { SuperficieHectareas = 0 });
            var positiva = await _campoService.ValidateAsync(new Campo { SuperficieHectareas = 10 });
            var nula = await _campoService.ValidateAsync(new Campo { SuperficieHectareas = null });

            Assert.False(negativa.Success);
            Assert.False(cero.Success);
            Assert.Equal("VALIDATION_ERROR", negativa.ErrorCode);
            Assert.True(positiva.Success);
            Assert.True(nula.Success);
        }

        [Fact]
        public async Task CreateAsync_ConLoteAnidadoCampoNavegacionNoCreaCampoExtra()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo real",
                SuperficieHectareas = 100,
                Lotes = new List<Lote>
                {
                    new()
                    {
                        Nombre = "Lote con campo falso",
                        SuperficieHectareas = 50,
                        Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
                    }
                }
            };

            var result = await _campoService.CreateAsync(campo);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            var campoReal = await DbContext.Campos.AsNoTracking().SingleAsync();
            Assert.Equal("Campo real", campoReal.Nombre);
            Assert.Equal(100, campoReal.SuperficieHectareas);
            var lote = await DbContext.Lotes.AsNoTracking().SingleAsync();
            Assert.Equal(result.Data!.Id, lote.IdCampo);
        }

        [Fact]
        public async Task CreateRangeAsync_ConLoteAnidadoCampoNavegacionNoCreaCampoExtra()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo real",
                Lotes = new List<Lote>
                {
                    new()
                    {
                        Nombre = "Lote",
                        SuperficieHectareas = 10,
                        Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
                    }
                }
            };

            var result = await _campoService.CreateRangeAsync(new List<Campo> { campo });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            Assert.Equal(1, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConNull_DevuelveValidationError()
        {
            var result = await _campoService.CreateAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateAsync_ConLoteNuloEnLotes_DevuelveValidationErrorYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await SembrarCampaniaAsync();
            var campo = new Campo
            {
                Nombre = "Campo con lote nulo",
                Lotes = new List<Lote> { null! }
            };

            var result = await _campoService.CreateAsync(campo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campos.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task OperacionesConNull_DevuelvenValidationError()
        {
            var createRangeNull = await _campoService.CreateRangeAsync(null!);
            var createRangeElementoNull = await _campoService.CreateRangeAsync(new List<Campo> { null! });
            var updateNull = await _campoService.UpdateAsync(null!);
            var updateRangeNull = await _campoService.UpdateRangeAsync(null!);
            var updateRangeElementoNull = await _campoService.UpdateRangeAsync(new List<Campo> { null! });
            var validateNull = await _campoService.ValidateAsync(null!);

            Assert.False(createRangeNull.Success);
            Assert.Equal("VALIDATION_ERROR", createRangeNull.ErrorCode);
            Assert.False(createRangeElementoNull.Success);
            Assert.Equal("VALIDATION_ERROR", createRangeElementoNull.ErrorCode);
            Assert.False(updateNull.Success);
            Assert.Equal("VALIDATION_ERROR", updateNull.ErrorCode);
            Assert.False(updateRangeNull.Success);
            Assert.Equal("VALIDATION_ERROR", updateRangeNull.ErrorCode);
            Assert.False(updateRangeElementoNull.Success);
            Assert.Equal("VALIDATION_ERROR", updateRangeElementoNull.ErrorCode);
            Assert.False(validateNull.Success);
            Assert.Equal("VALIDATION_ERROR", validateNull.ErrorCode);
        }
    }
}
