using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;
using AgroForm.Data; // Para AppDbContext

namespace AgroForm.Tests.Services
{
    public class LoteServiceTests : ServiceTestBase
    {
        private readonly ILoteService _loteService;

        public LoteServiceTests()
        {
            _loteService = GetService<ILoteService>();
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var lote1 = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Norte", 
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1, // Agregar campaña para que el filtrado funcione
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var lote2 = new Lote 
            { 
                Id = 2, 
                Nombre = "Lote Sur", 
                SuperficieHectareas = 150,
                IdLicencia = 1,
                IdCampania = 1, // Agregar campaña para que el filtrado funcione
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var loteOtraLicencia = new Lote 
            { 
                Id = 3, 
                Nombre = "Lote Otra Licencia", 
                SuperficieHectareas = 200,
                IdLicencia = 2,
                IdCampania = 1, // Agregar campaña para que el filtrado funcione
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            await AddTestDataAsync(lote1);
            await AddTestDataAsync(lote2);
            await AddTestDataAsync(loteOtraLicencia);

            // Act
            var result = await _loteService.GetAllAsync();

            // Assert
            if (!result.Success)
            {
                }
            Assert.True(result.Success, $"GetAllAsync error: {result.ErrorCode} - {result.ErrorMessage}");
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count); // Solo los de licencia 1
            Assert.All(result.Data, l => Assert.Equal(1, l.IdLicencia));
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarVacio_CuandoNoHayDatos()
        {
            // Act
            var result = await _loteService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange - Crear datos relacionados
            var campo = new Campo 
            { 
                Id = 1, 
                Nombre = "Campo Test", 
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            
            var lote1 = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Norte", 
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1, // Agregar campaña para que el filtrado funcione
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var loteOtraLicencia = new Lote 
            { 
                Id = 2, 
                Nombre = "Lote Otra Licencia", 
                SuperficieHectareas = 200,
                IdLicencia = 2,
                IdCampania = 1, // Agregar campaña para que el filtrado funcione
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote1);
            await AddTestDataAsync(loteOtraLicencia);

            // Act
            var result = await _loteService.GetAllWithDetailsAsync();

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
            var lote = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Test", 
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1, // Agregar campaña para que el filtrado funcione
                IdCampo = 1
            };
            await AddTestDataAsync(lote);

            // Act
            var result = await _loteService.GetByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal("Lote Test", result.Data.Nombre);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _loteService.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró el registro", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdDeOtraLicencia()
        {
            // Arrange
            var loteOtraLicencia = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Otra Licencia", 
                SuperficieHectareas = 200,
                IdLicencia = 2,
                IdCampo = 1
            };
            await AddTestDataAsync(loteOtraLicencia);

            // Act
            var result = await _loteService.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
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

            // Act
            var result = await _loteService.GetByIdWithDetailsAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task CreateAsync_DebeAsignarLicenciaYCampania()
        {
            // Arrange
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });

            var nuevoLote = new Lote
            {
                Nombre = "Nuevo Lote",
                SuperficieHectareas = 150,
                IdCampo = 1
                // No asignar IdLicencia ni IdCampania
            };

            // Act
            var result = await _loteService.CreateAsync(nuevoLote);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.IdLicencia); // Asignado automáticamente
            Assert.Equal(1, result.Data.IdCampania); // Asignado automáticamente
        }

        [Fact]
        public async Task UpdateAsync_DebePreservarDatosOriginales()
        {
            // Arrange
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });

            var loteOriginal = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Original", 
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                RegistrationDate = DateTime.Now.AddDays(-1),
                RegistrationUser = "usuario_original"
            };
            await AddTestDataAsync(loteOriginal);

            var loteActualizado = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Actualizado", 
                SuperficieHectareas = 200,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1
            };

            // Act
            var result = await _loteService.UpdateAsync(loteActualizado);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Lote Actualizado", result.Data.Nombre);
            Assert.Equal(200, result.Data.SuperficieHectareas);
            Assert.Equal(1, result.Data.IdLicencia); // Preservado
            Assert.Equal(1, result.Data.IdCampania); // Preservado
            Assert.Equal(1, result.Data.IdCampo); // Preservado
            Assert.Equal("usuario_original", result.Data.RegistrationUser); // Preservado
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Arrange
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });

            var loteInexistente = new Lote 
            { 
                Id = 999, 
                Nombre = "Lote Inexistente", 
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1
            };

            // Act
            var result = await _loteService.UpdateAsync(loteInexistente);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_DeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Propio", IdLicencia = 1 });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote Ajeno",
                SuperficieHectareas = 50,
                IdLicencia = 2,
                IdCampania = 1,
                IdCampo = 1,
                RegistrationUser = "otro"
            });

            var payload = new Lote
            {
                Id = 1,
                Nombre = "Lote Hackeado",
                SuperficieHectareas = 99,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1
            };

            var result = await _loteService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardado = await DbContext.Lotes.IgnoreQueryFilters().AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal("Lote Ajeno", guardado.Nombre);
            Assert.Equal(50m, guardado.SuperficieHectareas);
            Assert.Equal(2, guardado.IdLicencia);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarSoloDeLicenciaActual()
        {
            // Arrange
            var loteMismaLicencia = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Misma Licencia", 
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var loteOtraLicencia = new Lote 
            { 
                Id = 3, 
                Nombre = "Lote Otra Licencia", 
                SuperficieHectareas = 300,
                IdLicencia = 2,
                IdCampania = 1,
                IdCampo = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };
            await AddTestDataAsync(loteMismaLicencia);
            await AddTestDataAsync(loteOtraLicencia);

            // Act
            var result = await _loteService.DeleteAsync(1);

            // Assert
            Assert.True(result.Success);
            
            // Verificar que solo se eliminó el de la licencia correcta
            // El lote de otra licencia todavía debe existir en la base de datos
            var loteRestante = await DbContext.Lotes.IgnoreQueryFilters().FirstOrDefaultAsync(l => l.Id == 3);
            Assert.NotNull(loteRestante); // El de otra licencia todavía existe
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoEsDeOtraLicencia()
        {
            // Arrange
            var loteOtraLicencia = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote Otra Licencia", 
                SuperficieHectareas = 100,
                IdLicencia = 2,
                IdCampania = 1,
                IdCampo = 1
            };
            await AddTestDataAsync(loteOtraLicencia);

            // Act
            var result = await _loteService.DeleteAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.NotNull(await DbContext.Lotes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(l => l.Id == 1));
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoNoExiste()
        {
            // Act
            var result = await _loteService.DeleteAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarTrue_CuandoExiste()
        {
            // Arrange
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

            // Act
            var exists = await _loteService.ExistsAsync(1);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarFalse_CuandoNoExiste()
        {
            // Act
            var exists = await _loteService.ExistsAsync(999);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        public async Task GetQuery_DebeRetornarQueryableConFiltros()
        {
            // Arrange
            var lote1 = new Lote 
            { 
                Id = 1, 
                Nombre = "Lote 1", 
                SuperficieHectareas = 100,
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1
            };
            var lote2 = new Lote 
            { 
                Id = 2, 
                Nombre = "Lote 2", 
                SuperficieHectareas = 200,
                IdLicencia = 2,
                IdCampania = 1,
                IdCampo = 1
            };
            await AddTestDataAsync(lote1);
            await AddTestDataAsync(lote2);

            // Act
            var query = _loteService.GetQuery();

            // Assert
            Assert.NotNull(query);
            
            // Verificar que el query incluye solo los de la licencia actual
            var resultados = await query.ToListAsync();
            Assert.Single(resultados); // Solo el de licencia 1
            Assert.Equal(1, resultados[0].IdLicencia);
        }

        [Fact]
        public async Task CreateAsync_ConCampoDeOtraLicencia_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });

            var lote = new Lote
            {
                Nombre = "Lote inválido",
                IdCampo = 2
            };

            var result = await _loteService.CreateAsync(lote);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdCampoAsync_DebeFiltrarPorCampoYCampaniaActual()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo 2", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1, IdCampo = 1 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote 2", IdLicencia = 1, IdCampania = 2, IdCampo = 1 });
            await AddTestDataAsync(new Lote { Id = 3, Nombre = "Lote 3", IdLicencia = 1, IdCampania = 1, IdCampo = 2 });

            var result = await _loteService.GetByIdCampoAsync(1);

            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(1, result.Data[0].Id);
        }

        [Fact]
        public async Task GetByIds_DebeFiltrarPorCampaniaActual()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo 1", IdLicencia = 1 });
            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote 1", IdLicencia = 1, IdCampania = 1, IdCampo = 1 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote 2", IdLicencia = 1, IdCampania = 2, IdCampo = 1 });
            await AddTestDataAsync(new Lote { Id = 3, Nombre = "Lote 3", IdLicencia = 1, IdCampania = 1, IdCampo = 1 });

            var result = await _loteService.GetByIds(new List<int> { 1, 2, 3 });

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.Count);
            Assert.DoesNotContain(result.Data, l => l.Id == 2);
        }

        // ============================================================
        // Límites del Plan Gratuito
        // ============================================================

        private async Task SembrarLicenciaYCampoAsync(bool esPlanGratuito = true)
        {
            await AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoSuperficieExcedida_RechazaYNoPersiste()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote existente",
                SuperficieHectareas = 150,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });

            var result = await _loteService.CreateAsync(new Lote
            {
                Nombre = "Lote nuevo",
                SuperficieHectareas = 60,
                IdCampo = 1
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
            Assert.Equal(1, await DbContext.Lotes.CountAsync(l => l.IdLicencia == 1));
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConDiezLotes_RechazaElOnceavoYNoPersiste()
        {
            await SembrarLicenciaYCampoAsync();
            for (var i = 1; i <= 10; i++)
            {
                await AddTestDataAsync(new Lote
                {
                    Id = i,
                    Nombre = $"Lote {i}",
                    IdCampo = 1,
                    IdCampania = 1,
                    IdLicencia = 1
                });
            }

            var result = await _loteService.CreateAsync(new Lote
            {
                Nombre = "Lote 11",
                IdCampo = 1
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("10 lotes", result.ErrorMessage);
            Assert.Equal(10, await DbContext.Lotes.CountAsync(l => l.IdLicencia == 1));
        }

        [Fact]
        public async Task CreateRangeAsync_PlanGratuitoExcedeLotes_RechazaYNoPersiste()
        {
            await SembrarLicenciaYCampoAsync();
            var lotes = Enumerable.Range(1, 11)
                .Select(i => new Lote
                {
                    Nombre = $"Lote {i}",
                    IdCampo = 1,
                    IdCampania = 0
                })
                .ToList();

            var result = await _loteService.CreateRangeAsync(lotes);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_PlanGratuitoValido_Permite()
        {
            await SembrarLicenciaYCampoAsync();

            var result = await _loteService.CreateRangeAsync(new List<Lote>
            {
                new() { Nombre = "Lote 1", SuperficieHectareas = 50, IdCampo = 1, IdCampania = 0 },
                new() { Nombre = "Lote 2", SuperficieHectareas = 50, IdCampo = 1, IdCampania = 0 }
            });

            Assert.True(result.Success);
            Assert.Equal(2, result.Data!.Count);
        }

        [Fact]
        public async Task UpdateAsync_ConCampoDeOtraLicencia_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });

            var result = await _loteService.UpdateAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote inválido",
                IdCampo = 2
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_ConCampoDeOtraLicencia_DevuelveValidationErrorYNoPersiste()
        {
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });

            var result = await _loteService.CreateRangeAsync(new List<Lote>
            {
                new()
                {
                    Nombre = "Lote inválido",
                    IdCampo = 2,
                    IdCampania = 0
                }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task UpdateAsync_PlanGratuitoMismoLote_Permite()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote original",
                SuperficieHectareas = 100,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });

            var result = await _loteService.UpdateAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote actualizado",
                SuperficieHectareas = 200,
                IdCampo = 1
            });

            Assert.True(result.Success);
            Assert.Equal(200, result.Data!.SuperficieHectareas);
        }

        [Fact]
        public async Task UpdateAsync_PlanGratuitoSuperficieExcedida_RechazaYNoModifica()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote original",
                SuperficieHectareas = 100,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote 2",
                SuperficieHectareas = 100,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });

            var result = await _loteService.UpdateAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote actualizado",
                SuperficieHectareas = 150,
                IdCampo = 1
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            var guardado = await DbContext.Lotes.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal("Lote original", guardado.Nombre);
            Assert.Equal(100, guardado.SuperficieHectareas);
        }

        // ============================================================
        // Referencias, superficies inválidas y rangos
        // ============================================================

        [Fact]
        public async Task CreateAsync_ConCampaniaDeOtraLicencia_DevuelveValidationError()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña ajena",
                IdLicencia = 2,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });

            var result = await _loteService.CreateAsync(new Lote
            {
                Nombre = "Lote con campaña ajena",
                IdCampo = 1,
                IdCampania = 2
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("campaña", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public async Task CreateAsync_SuperficieCeroONegativa_Rechaza(decimal superficie)
        {
            await SembrarLicenciaYCampoAsync();

            var result = await _loteService.CreateAsync(new Lote
            {
                Nombre = "Lote inválido",
                SuperficieHectareas = superficie,
                IdCampo = 1
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public async Task UpdateAsync_SuperficieCeroONegativa_Rechaza(decimal superficie)
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote original",
                SuperficieHectareas = 100,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });

            var result = await _loteService.UpdateAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote actualizado",
                SuperficieHectareas = superficie,
                IdCampo = 1
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeAsync_SuperficieNegativa_RechazaYNoPersiste()
        {
            await SembrarLicenciaYCampoAsync();

            var result = await _loteService.CreateRangeAsync(new List<Lote>
            {
                new() { Nombre = "Lote inválido", SuperficieHectareas = -5, IdCampo = 1, IdCampania = 0 }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task UpdateRangeAsync_PlanGratuitoMismoLote_Permite()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote original",
                SuperficieHectareas = 100,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });

            var result = await _loteService.UpdateRangeAsync(new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote actualizado", SuperficieHectareas = 200, IdCampo = 1 }
            });

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Lotes.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal("Lote actualizado", guardado.Nombre);
            Assert.Equal(200, guardado.SuperficieHectareas);
        }

        [Fact]
        public async Task UpdateRangeAsync_PlanGratuitoSuperficieExcedida_RechazaYNoModifica()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote 1", SuperficieHectareas = 100,
                IdCampo = 1, IdCampania = 1, IdLicencia = 1
            });
            await AddTestDataAsync(new Lote
            {
                Id = 2, Nombre = "Lote 2", SuperficieHectareas = 100,
                IdCampo = 1, IdCampania = 1, IdLicencia = 1
            });

            var result = await _loteService.UpdateRangeAsync(new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote 1 actualizado", SuperficieHectareas = 150, IdCampo = 1 }
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            var guardado = await DbContext.Lotes.AsNoTracking().SingleAsync(l => l.Id == 1);
            Assert.Equal("Lote 1", guardado.Nombre);
            Assert.Equal(100, guardado.SuperficieHectareas);
        }

        [Fact]
        public async Task UpdateRangeAsync_PlanGratuitoLegacyMasDeDiezLotes_Rechaza()
        {
            await SembrarLicenciaYCampoAsync();
            for (var i = 1; i <= 11; i++)
            {
                await AddTestDataAsync(new Lote
                {
                    Id = i, Nombre = $"Lote {i}", IdCampo = 1, IdCampania = 1, IdLicencia = 1
                });
            }

            var result = await _loteService.UpdateRangeAsync(new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote 1 actualizado", IdCampo = 1 }
            });

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateRangeAsync_ConCampoAjeno_DevuelveValidationError()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });

            var result = await _loteService.UpdateRangeAsync(new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote", IdCampo = 2 }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateRangeAsync_SuperficieNegativa_Rechaza()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote", SuperficieHectareas = 100,
                IdCampo = 1, IdCampania = 1, IdLicencia = 1
            });

            var result = await _loteService.UpdateRangeAsync(new List<Lote>
            {
                new() { Id = 1, Nombre = "Lote", SuperficieHectareas = -1, IdCampo = 1 }
            });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateRangeAsync_LoteInexistente_DevuelveNotFound()
        {
            await SembrarLicenciaYCampoAsync();

            var result = await _loteService.UpdateRangeAsync(new List<Lote>
            {
                new() { Id = 999, Nombre = "Lote inexistente", IdCampo = 1 }
            });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ValidateAsync_SuperficieCeroONegativa_RechazaYPositivaONula_Permite()
        {
            var negativa = await _loteService.ValidateAsync(new Lote { SuperficieHectareas = -1 });
            var cero = await _loteService.ValidateAsync(new Lote { SuperficieHectareas = 0 });
            var positiva = await _loteService.ValidateAsync(new Lote { SuperficieHectareas = 10 });
            var nula = await _loteService.ValidateAsync(new Lote { SuperficieHectareas = null });

            Assert.False(negativa.Success);
            Assert.False(cero.Success);
            Assert.Equal("VALIDATION_ERROR", negativa.ErrorCode);
            Assert.True(positiva.Success);
            Assert.True(nula.Success);
        }

        [Fact]
        public async Task CreateAsync_ConCampoAnidadoNoCreaCampoExtra()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Gratis", Activo = true, EsPlanGratuito = true });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo real", SuperficieHectareas = 100, IdLicencia = 1 });
            var lote = new Lote
            {
                Nombre = "Lote con campo falso",
                SuperficieHectareas = 50,
                IdCampo = 1,
                Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
            };

            var result = await _loteService.CreateAsync(lote);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            var guardado = await DbContext.Lotes.AsNoTracking().SingleAsync();
            Assert.Equal(1, guardado.IdCampo);
            var campoReal = await DbContext.Campos.AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campo real", campoReal.Nombre);
            Assert.Equal(100, campoReal.SuperficieHectareas);
        }

        [Fact]
        public async Task CreateRangeAsync_ConCampoAnidadoNoCreaCampoExtra()
        {
            await AddTestDataAsync(new Licencia { Id = 1, RazonSocial = "Gratis", Activo = true, EsPlanGratuito = true });
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo real", SuperficieHectareas = 100, IdLicencia = 1 });
            var lote = new Lote
            {
                Nombre = "Lote con campo falso",
                SuperficieHectareas = 50,
                IdCampo = 1,
                Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
            };

            var result = await _loteService.CreateRangeAsync(new List<Lote> { lote });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            Assert.Equal(1, (await DbContext.Lotes.AsNoTracking().SingleAsync()).IdCampo);
        }

        [Fact]
        public async Task UpdateAsync_ConCampoAnidadoNoCreaCampoExtra()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote", SuperficieHectareas = 50,
                IdCampo = 1, IdCampania = 1, IdLicencia = 1
            });

            var result = await _loteService.UpdateAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote editado",
                SuperficieHectareas = 60,
                IdCampo = 1,
                Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            Assert.Equal(1, (await DbContext.Lotes.AsNoTracking().SingleAsync(l => l.Id == 1)).IdCampo);
        }

        [Fact]
        public async Task UpdateRangeAsync_ConCampoAnidadoNoCreaCampoExtra()
        {
            await SembrarLicenciaYCampoAsync();
            await AddTestDataAsync(new Lote
            {
                Id = 1, Nombre = "Lote", SuperficieHectareas = 50,
                IdCampo = 1, IdCampania = 1, IdLicencia = 1
            });

            var result = await _loteService.UpdateRangeAsync(new List<Lote>
            {
                new()
                {
                    Id = 1,
                    Nombre = "Lote editado",
                    SuperficieHectareas = 60,
                    IdCampo = 1,
                    Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
                }
            });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_AsignaCampaniaDestinoYNoLaActiva()
        {
            await SembrarLicenciaYCampoAsync(esPlanGratuito: false);
            await AddTestDataAsync(new Campania
            {
                Id = 1, Nombre = "Activa", IdLicencia = 1, EstadosCampania = EstadosCamapaña.EnCurso
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2, Nombre = "Editada", IdLicencia = 1, EstadosCampania = EstadosCamapaña.Planificada
            });

            var result = await _loteService.CreateRangeForCampaniaAsync(new List<Lote>
            {
                new()
                {
                    Nombre = "Lote nuevo",
                    SuperficieHectareas = 10,
                    IdCampo = 1,
                    IdCampania = 1,
                    Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
                }
            }, 2);

            Assert.True(result.Success, result.ErrorMessage);
            var guardado = await DbContext.Lotes.AsNoTracking().SingleAsync();
            Assert.Equal(2, guardado.IdCampania);
            Assert.Equal(1, guardado.IdLicencia);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_CampaniaDeOtraLicencia_DevuelveValidationErrorYNoPersiste()
        {
            await SembrarLicenciaYCampoAsync(esPlanGratuito: false);
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.Planificada
            });

            var result = await _loteService.CreateRangeForCampaniaAsync(new List<Lote>
            {
                new() { Nombre = "Lote inyectado", IdCampo = 1, IdCampania = 2 }
            }, 2);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.IgnoreQueryFilters().CountAsync());
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_ValidacionesBasicas_DevuelvenValidationError()
        {
            await SembrarLicenciaYCampoAsync(esPlanGratuito: false);
            await AddTestDataAsync(new Campania { Id = 2, Nombre = "Editada", IdLicencia = 1 });

            var nulo = await _loteService.CreateRangeForCampaniaAsync(null!, 2);
            var elementoNulo = await _loteService.CreateRangeForCampaniaAsync(new List<Lote> { null! }, 2);
            var campaniaCero = await _loteService.CreateRangeForCampaniaAsync(
                new List<Lote> { new() { Nombre = "Lote", IdCampo = 1 } }, 0);
            var campaniaInexistente = await _loteService.CreateRangeForCampaniaAsync(
                new List<Lote> { new() { Nombre = "Lote", IdCampo = 1 } }, 999);
            var campoInexistente = await _loteService.CreateRangeForCampaniaAsync(
                new List<Lote> { new() { Nombre = "Lote", IdCampo = 999 } }, 2);

            Assert.False(nulo.Success);
            Assert.Equal("VALIDATION_ERROR", nulo.ErrorCode);
            Assert.False(elementoNulo.Success);
            Assert.Equal("VALIDATION_ERROR", elementoNulo.ErrorCode);
            Assert.False(campaniaCero.Success);
            Assert.Equal("VALIDATION_ERROR", campaniaCero.ErrorCode);
            Assert.False(campaniaInexistente.Success);
            Assert.Equal("VALIDATION_ERROR", campaniaInexistente.ErrorCode);
            Assert.False(campoInexistente.Success);
            Assert.Equal("VALIDATION_ERROR", campoInexistente.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_PlanGratuitoExcedido_RechazaYNoPersiste()
        {
            await SembrarLicenciaYCampoAsync(esPlanGratuito: true);
            await AddTestDataAsync(new Campania { Id = 2, Nombre = "Editada", IdLicencia = 1 });
            for (var i = 1; i <= 10; i++)
            {
                await AddTestDataAsync(new Lote
                {
                    Id = i, Nombre = $"Lote {i}", IdCampo = 1, IdCampania = 1, IdLicencia = 1
                });
            }

            var result = await _loteService.CreateRangeForCampaniaAsync(new List<Lote>
            {
                new() { Nombre = "Lote 11", IdCampo = 1, IdCampania = 2 }
            }, 2);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal(10, await DbContext.Lotes.CountAsync());
        }

        private LoteService CrearLoteServiceConMock(
            out Mock<IGenericRepository<Lote>> loteRepo,
            bool planSuccess = true,
            int saveResult = 1,
            bool saveThrows = false)
        {
            loteRepo = new Mock<IGenericRepository<Lote>>();
            loteRepo.Setup(r => r.AddRangeAsync(It.IsAny<IEnumerable<Lote>>())).Returns(Task.CompletedTask);

            var campaniaRepo = new Mock<IGenericRepository<Campania>>();
            campaniaRepo
                .Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Campania, bool>>>()))
                .ReturnsAsync(new Campania { Id = 2, IdLicencia = 1 });

            var campoRepo = new Mock<IGenericRepository<Campo>>();
            campoRepo
                .Setup(r => r.GetAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Campo, bool>>>()))
                .ReturnsAsync(new Campo { Id = 1, IdLicencia = 1 });

            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.Repository<Lote>()).Returns(loteRepo.Object);
            unitOfWork.Setup(u => u.Repository<Campania>()).Returns(campaniaRepo.Object);
            unitOfWork.Setup(u => u.Repository<Campo>()).Returns(campoRepo.Object);
            if (saveThrows)
                unitOfWork.Setup(u => u.SaveAsync()).ThrowsAsync(new InvalidOperationException("db"));
            else
                unitOfWork.Setup(u => u.SaveAsync()).ReturnsAsync(saveResult);

            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(planSuccess
                    ? OperationResult.SuccessResult()
                    : OperationResult.Failure("Límite de plan", "PLAN_LIMIT"));

            var user = new Mock<IUserContext>();
            user.SetupGet(u => u.IdLicencia).Returns(1);
            user.SetupGet(u => u.IdCampaña).Returns(1);
            user.SetupGet(u => u.IdUsuario).Returns(1);
            user.SetupGet(u => u.UserName).Returns("testuser");

            return new LoteService(unitOfWork.Object, Mock.Of<ILogger<LoteService>>(), user.Object, plan.Object);
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_PlanRechaza_DevuelveErrorDelPlan()
        {
            var service = CrearLoteServiceConMock(out var loteRepo, planSuccess: false);

            var result = await service.CreateRangeForCampaniaAsync(new List<Lote>
            {
                new() { Nombre = "Lote", IdCampo = 1, IdCampania = 2 }
            }, 2);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            loteRepo.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<Lote>>()), Times.Never);
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_ValidateAsyncFalla_DevuelveValidationError()
        {
            var service = CrearLoteServiceConMock(out var loteRepo);

            var result = await service.CreateRangeForCampaniaAsync(new List<Lote>
            {
                new() { Nombre = "Lote inválido", IdCampo = 1, SuperficieHectareas = -1 }
            }, 2);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            loteRepo.Verify(r => r.AddRangeAsync(It.IsAny<IEnumerable<Lote>>()), Times.Never);
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_CuandoSaveDevuelveCero_DevuelveSaveFailed()
        {
            var service = CrearLoteServiceConMock(out _, saveResult: 0);

            var result = await service.CreateRangeForCampaniaAsync(new List<Lote>
            {
                new() { Nombre = "Lote", IdCampo = 1, IdCampania = 2 }
            }, 2);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
        }

        [Fact]
        public async Task CreateRangeForCampaniaAsync_CuandoSaveLanza_DevuelveDatabaseError()
        {
            var service = CrearLoteServiceConMock(out _, saveThrows: true);

            var result = await service.CreateRangeForCampaniaAsync(new List<Lote>
            {
                new() { Nombre = "Lote", IdCampo = 1, IdCampania = 2 }
            }, 2);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task OperacionesConNull_DevuelvenValidationError()
        {
            var createNull = await _loteService.CreateAsync(null!);
            var updateNull = await _loteService.UpdateAsync(null!);
            var validateNull = await _loteService.ValidateAsync(null!);
            var createRangeNull = await _loteService.CreateRangeAsync(null!);
            var createRangeElementoNull = await _loteService.CreateRangeAsync(new List<Lote> { null! });
            var updateRangeNull = await _loteService.UpdateRangeAsync(null!);
            var updateRangeElementoNull = await _loteService.UpdateRangeAsync(new List<Lote> { null! });

            Assert.False(createNull.Success);
            Assert.Equal("VALIDATION_ERROR", createNull.ErrorCode);
            Assert.False(updateNull.Success);
            Assert.Equal("VALIDATION_ERROR", updateNull.ErrorCode);
            Assert.False(validateNull.Success);
            Assert.Equal("VALIDATION_ERROR", validateNull.ErrorCode);
            Assert.False(createRangeNull.Success);
            Assert.Equal("VALIDATION_ERROR", createRangeNull.ErrorCode);
            Assert.False(createRangeElementoNull.Success);
            Assert.Equal("VALIDATION_ERROR", createRangeElementoNull.ErrorCode);
            Assert.False(updateRangeNull.Success);
            Assert.Equal("VALIDATION_ERROR", updateRangeNull.ErrorCode);
            Assert.False(updateRangeElementoNull.Success);
            Assert.Equal("VALIDATION_ERROR", updateRangeElementoNull.ErrorCode);
        }
    }
}
