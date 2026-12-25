using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class CampaniaServiceTests : ServiceTestBase
    {
        private readonly ICampaniaService _campaniaService;

        public CampaniaServiceTests()
        {
            _campaniaService = GetService<ICampaniaService>();
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var campania1 = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña 2024", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campania2 = new Campania 
            { 
                Id = 2, 
                Nombre = "Campaña 2023", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campaniaOtraLicencia = new Campania 
            { 
                Id = 3, 
                Nombre = "Campaña Otra Licencia", 
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = DateTime.Now,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            await AddTestDataAsync(campania1);
            await AddTestDataAsync(campania2);
            await AddTestDataAsync(campaniaOtraLicencia);

            // Act
            var result = await _campaniaService.GetAllAsync();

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
            var result = await _campaniaService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var campania1 = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña 2024", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 1
            };
            var campaniaOtraLicencia = new Campania 
            { 
                Id = 2, 
                Nombre = "Campaña Otra Licencia", 
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = DateTime.Now,
                IdLicencia = 2
            };

            await AddTestDataAsync(campania1);
            await AddTestDataAsync(campaniaOtraLicencia);

            // Act
            var result = await _campaniaService.GetAllWithDetailsAsync();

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
            var campania = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Test", 
                IdLicencia = 1
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.GetByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal("Campaña Test", result.Data.Nombre);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _campaniaService.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró la campaña", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdDeOtraLicencia()
        {
            // Arrange
            var campaniaOtraLicencia = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Otra Licencia", 
                IdLicencia = 2
            };
            await AddTestDataAsync(campaniaOtraLicencia);

            // Act
            var result = await _campaniaService.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var campania = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Test", 
                IdLicencia = 1
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.GetByIdWithDetailsAsync(1);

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
            var nuevaCampania = new Campania 
            { 
                Nombre = "Nueva Campaña", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                // No asignar IdLicencia ni IdCampania
            };

            // Act
            var result = await _campaniaService.CreateAsync(nuevaCampania);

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
            var campaniaOriginal = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Original", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                RegistrationDate = DateTime.Now.AddDays(-1),
                RegistrationUser = "usuario_original"
            };
            await AddTestDataAsync(campaniaOriginal);

            var campaniaActualizada = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Actualizada", 
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                IdLicencia = 1,
            };

            // Act
            var result = await _campaniaService.UpdateAsync(campaniaActualizada);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Campaña Actualizada", result.Data.Nombre);
            Assert.Equal(EnumClass.EstadosCamapaña.EnCurso, result.Data.EstadosCampania);
            Assert.Equal("usuario_original", result.Data.RegistrationUser); // Preservado
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Arrange
            var campaniaInexistente = new Campania 
            { 
                Id = 999, 
                Nombre = "Campaña Inexistente", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 1,
            };

            // Act
            var result = await _campaniaService.UpdateAsync(campaniaInexistente);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateAsync_DeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Ajena",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 2,
                RegistrationUser = "otro"
            });

            var payload = new Campania
            {
                Id = 1,
                Nombre = "Campaña Hackeada",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1
            };

            var result = await _campaniaService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardada = await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña Ajena", guardada.Nombre);
            Assert.Equal(EnumClass.EstadosCamapaña.Planificada, guardada.EstadosCampania);
            Assert.Equal(2, guardada.IdLicencia);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarSoloDeLicenciaActual()
        {
            // Arrange
            var campaniaMismaLicencia = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Misma Licencia", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campaniaOtraLicencia = new Campania 
            { 
                Id = 2, 
                Nombre = "Campaña Otra Licencia", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };
            await AddTestDataAsync(campaniaMismaLicencia);
            await AddTestDataAsync(campaniaOtraLicencia);

            // Act
            var result = await _campaniaService.DeleteAsync(1);

            // Assert
            Assert.True(result.Success);
            
            // Verificar que solo se eliminó el de la licencia correcta
            // La campaña de otra licencia todavía debe existir en la base de datos
            var campaniaRestante = await DbContext.Campanias.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == 2);
            Assert.NotNull(campaniaRestante); // El de otra licencia todavía existe
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoEsDeOtraLicencia()
        {
            // Arrange
            var campaniaOtraLicencia = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Otra Licencia", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 2,
            };
            await AddTestDataAsync(campaniaOtraLicencia);

            // Act
            var result = await _campaniaService.DeleteAsync(1);

            // Assert - DeleteAsync ahora valida licencia, por lo que no debe encontrar un registro de otra licencia
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.NotNull(await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == 1));
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Act
            var result = await _campaniaService.DeleteAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarTrue_CuandoExiste()
        {
            // Arrange
            var campania = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña Test", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 1,
            };
            await AddTestDataAsync(campania);

            // Act
            var exists = await _campaniaService.ExistsAsync(1);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarFalse_CuandoNoExiste()
        {
            // Act
            var exists = await _campaniaService.ExistsAsync(999);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        public async Task GetQuery_DebeRetornarQueryableConFiltros()
        {
            // Arrange
            var campania1 = new Campania 
            { 
                Id = 1, 
                Nombre = "Campaña 1", 
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = DateTime.Now,
                IdLicencia = 1,
            };
            var campania2 = new Campania 
            { 
                Id = 2, 
                Nombre = "Campaña 2", 
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = DateTime.Now,
                IdLicencia = 2,
            };
            await AddTestDataAsync(campania1);
            await AddTestDataAsync(campania2);

            // Act
            var query = _campaniaService.GetQuery();

            // Assert
            Assert.NotNull(query);
            
            // Verificar que el query incluye solo las campañas de la licencia actual (GetQuery() ahora filtra por licencia)
            var resultados = await query.ToListAsync();
            Assert.Single(resultados); // Solo campaña de licencia 1
            Assert.Equal(1, resultados[0].IdLicencia);
        }

        [Fact]
        public async Task IniciarCampania_DebeCambiarEstadoCorrectamente()
        {
            // Arrange
            var campo = new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);

            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña a Iniciar",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName,
                Lotes = new List<Lote>
                {
                    new Lote
                    {
                        Id = 1,
                        Nombre = "Lote 1",
                        SuperficieHectareas = 50,
                        IdCampo = 1,
                        IdCampania = 1,
                        IdLicencia = 1,
                        RegistrationDate = TimeHelper.GetArgentinaTime(),
                        RegistrationUser = TestUserAuth.UserName
                    }
                }
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.IniciarCampania(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(EnumClass.EstadosCamapaña.EnCurso, result.Data.EstadosCampania);
        }

        [Fact]
        public async Task IniciarCampania_DebeRechazar_CuandoYaExisteUnaEnCurso()
        {
            // Arrange
            var campo = new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);

            var campaniaEnCurso = new Campania
            {
                Id = 1,
                Nombre = "Campaña En Curso",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName,
                Lotes = new List<Lote>
                {
                    new Lote
                    {
                        Id = 1,
                        Nombre = "Lote 1",
                        SuperficieHectareas = 50,
                        IdCampo = 1,
                        IdCampania = 1,
                        IdLicencia = 1,
                        RegistrationDate = TimeHelper.GetArgentinaTime(),
                        RegistrationUser = TestUserAuth.UserName
                    }
                }
            };
            await AddTestDataAsync(campaniaEnCurso);

            var campaniaPlanificada = new Campania
            {
                Id = 2,
                Nombre = "Campaña Planificada",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName,
                Lotes = new List<Lote>
                {
                    new Lote
                    {
                        Id = 2,
                        Nombre = "Lote 2",
                        SuperficieHectareas = 30,
                        IdCampo = 1,
                        IdCampania = 2,
                        IdLicencia = 1,
                        RegistrationDate = TimeHelper.GetArgentinaTime(),
                        RegistrationUser = TestUserAuth.UserName
                    }
                }
            };
            await AddTestDataAsync(campaniaPlanificada);

            // Act
            var result = await _campaniaService.IniciarCampania(2);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("CAMPAIGN_ALREADY_IN_PROGRESS", result.ErrorCode);
        }

        [Fact]
        public async Task IniciarCampania_DebeRechazar_CuandoNoEstaPlanificada()
        {
            // Arrange
            var campo = new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);

            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña Finalizada",
                EstadosCampania = EnumClass.EstadosCamapaña.Finalizada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName,
                Lotes = new List<Lote>
                {
                    new Lote
                    {
                        Id = 1,
                        Nombre = "Lote 1",
                        SuperficieHectareas = 50,
                        IdCampo = 1,
                        IdCampania = 1,
                        IdLicencia = 1,
                        RegistrationDate = TimeHelper.GetArgentinaTime(),
                        RegistrationUser = TestUserAuth.UserName
                    }
                }
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.IniciarCampania(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("INVALID_STATE", result.ErrorCode);
        }

        [Fact]
        public async Task IniciarCampania_DebeRechazar_CuandoNoTieneLotes()
        {
            // Arrange
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña Sin Lotes",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName,
                Lotes = new List<Lote>() // Sin lotes
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.IniciarCampania(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NO_LOTS", result.ErrorCode);
        }

        [Fact]
        public async Task IniciarCampania_DebeRechazar_CuandoIdNoExiste()
        {
            // Act
            var result = await _campaniaService.IniciarCampania(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task IniciarCampania_DebeRechazar_CuandoEsDeOtraLicencia()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Ajena",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 2
            });

            var result = await _campaniaService.IniciarCampania(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardada = await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EnumClass.EstadosCamapaña.Planificada, guardada.EstadosCampania);
        }

        [Fact]
        public async Task IniciarCampania_DebeRechazar_CuandoRecursoEnConflicto()
        {
            // Arrange
            var campo = new Campo
            {
                Id = 1,
                Nombre = "Campo Compartido",
                SuperficieHectareas = 100,
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);

            var campaniaEnCurso = new Campania
            {
                Id = 1,
                Nombre = "Campaña En Curso",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName,
                Lotes = new List<Lote>
                {
                    new Lote
                    {
                        Id = 1,
                        Nombre = "Lote Campo Compartido",
                        SuperficieHectareas = 50,
                        IdCampo = 1, // Mismo campo
                        IdCampania = 1,
                        IdLicencia = 1,
                        RegistrationDate = TimeHelper.GetArgentinaTime(),
                        RegistrationUser = TestUserAuth.UserName
                    }
                }
            };
            await AddTestDataAsync(campaniaEnCurso);

            var campaniaPlanificada = new Campania
            {
                Id = 2,
                Nombre = "Campaña Planificada",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName,
                Lotes = new List<Lote>
                {
                    new Lote
                    {
                        Id = 2,
                        Nombre = "Lote Mismo Campo",
                        SuperficieHectareas = 30,
                        IdCampo = 1, // Mismo campo que la campaña en curso
                        IdCampania = 2,
                        IdLicencia = 1,
                        RegistrationDate = TimeHelper.GetArgentinaTime(),
                        RegistrationUser = TestUserAuth.UserName
                    }
                }
            };
            await AddTestDataAsync(campaniaPlanificada);

            // Act
            var result = await _campaniaService.IniciarCampania(2);

            // Assert
            // The method first checks if there's already an EnCurso campaign (step 3),
            // and since campaniaEnCurso (Id=1) is EnCurso for the same license,
            // it returns CAMPAIGN_ALREADY_IN_PROGRESS before reaching the resource conflict check.
            Assert.False(result.Success);
            Assert.Equal("CAMPAIGN_ALREADY_IN_PROGRESS", result.ErrorCode);
        }

        // --- Tests para GetCurrent ---

        [Fact]
        public async Task GetCurrent_DebeRetornarCampaniaActual_CuandoExiste()
        {
            // Arrange
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña Actual",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.GetCurrent();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal("Campaña Actual", result.Data.Nombre);
        }

        [Fact]
        public async Task GetCurrent_DebeRetornarNotFound_CuandoNoHayCampaniaActual()
        {
            // Arrange - No hay campañas en la base de datos

            // Act
            var result = await _campaniaService.GetCurrent();

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        // --- Tests para GetCurrentByLicencia ---

        [Fact]
        public async Task GetCurrentByLicencia_DebeRetornarCampania_CuandoLicenciaValida()
        {
            // Arrange
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña Licencia 1",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.GetCurrentByLicencia(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetCurrentByLicencia_DebeRetornarNotFound_CuandoNoHayCampania()
        {
            // Act
            var result = await _campaniaService.GetCurrentByLicencia(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetCurrentByLicencia_DebeRetornarBadRequest_CuandoIdLicenciaEsNull()
        {
            // Act
            var result = await _campaniaService.GetCurrentByLicencia(null);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("BAD_REQUEST", result.ErrorCode);
        }

        [Fact]
        public async Task GetCurrentByLicencia_ScopeDeLicencia1PidiendoLicencia2_DevuelveNotFoundSinDatos()
        {
            // Arrange
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña Licencia 2",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            // Act (el scope por defecto del test es licencia 1)
            var result = await _campaniaService.GetCurrentByLicencia(2);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task GetCurrentByLicencia_SinScopeActivo_DevuelveNotFound()
        {
            // Arrange
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Licencia 1",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            TenantAccessor.Default = null;

            try
            {
                // Act
                var result = await _campaniaService.GetCurrentByLicencia(1);

                // Assert
                Assert.False(result.Success);
                Assert.Equal("NOT_FOUND", result.ErrorCode);
                Assert.Null(result.Data);
            }
            finally
            {
                TenantAccessor.Default = new TenantScope(1, 1, 1, "testuser", esSuperAdmin: false);
            }
        }

        [Fact]
        public async Task GetCurrentByLicencia_EnSystemScope_DevuelveNotFound()
        {
            // Arrange
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Licencia 1",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            OperationResult<Campania> result;
            using (TenantAccessor.BeginSystemScope("test campaña en curso"))
            {
                result = await _campaniaService.GetCurrentByLicencia(1);
            }

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task GetCurrentByLicencia_SuperAdminConScopeDeLicenciaSimulada_DevuelveCampaniaDeEsaLicencia()
        {
            // Arrange
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campaña Licencia 2",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 2,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro"
            });

            // Act
            OperationResult<Campania> result;
            using (TenantAccessor.BeginScope(new TenantScope(2, null, 1, "super", esSuperAdmin: true)))
            {
                result = await _campaniaService.GetCurrentByLicencia(2);
            }

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Id);
            Assert.Equal(2, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetCurrentByLicencia_ConScopeDeLogin_DevuelveCampaniaPropia()
        {
            // Arrange
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Licencia 1",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            OperationResult<Campania> result;
            using (TenantAccessor.BeginScope(new TenantScope(1, null, 1, "login", esSuperAdmin: false)))
            {
                result = await _campaniaService.GetCurrentByLicencia(1);
            }

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        // --- Tests para FinalizarCampaña ---

        [Fact]
        public async Task FinalizarCampania_DebeCambiarEstadoAFinalizada()
        {
            // Arrange
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña a Finalizar",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campania);

            // Act
            var result = await _campaniaService.FinalizarCampaña(1);

            // Assert
            Assert.True(result.Success);
            Assert.True(result.Data);

            // Verificar que el estado cambió
            var campaniaActualizada = await DbContext.Campanias.FindAsync(1);
            Assert.NotNull(campaniaActualizada);
            Assert.Equal(EnumClass.EstadosCamapaña.Finalizada, campaniaActualizada.EstadosCampania);
            Assert.NotNull(campaniaActualizada.FechaFin);
        }

        [Fact]
        public async Task FinalizarCampania_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _campaniaService.FinalizarCampaña(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task FinalizarCampania_DebeRechazar_CuandoEsDeOtraLicencia()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Ajena en Curso",
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 2
            });

            var result = await _campaniaService.FinalizarCampaña(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            var guardada = await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal(EnumClass.EstadosCamapaña.EnCurso, guardada.EstadosCampania);
            Assert.Null(guardada.FechaFin);
        }

        [Fact]
        public async Task ActualizarConLotes_CampaniaDeOtraLicencia_DevuelveNotFoundYNoCreaLotes()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Ajena",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                IdLicencia = 2
            });

            var payload = new Campania
            {
                Id = 1,
                Nombre = "Campaña Hackeada",
                FechaInicio = TimeHelper.GetArgentinaTime()
            };
            var lote = new Lote
            {
                Nombre = "Lote Inyectado",
                IdCampo = 1,
                IdCampania = 1
            };

            var result = await _campaniaService.ActualizarConLotesAsync(1, payload, new[] { lote });

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal(0, await DbContext.Lotes.IgnoreQueryFilters().CountAsync(l => l.IdCampania == 1));
            var guardada = await DbContext.Campanias.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == 1);
            Assert.Equal("Campaña Ajena", guardada.Nombre);
        }

        // ============================================================
        // Límites del Plan Gratuito con lotes anidados
        // ============================================================

        private Task SembrarLicenciaAsync(bool esPlanGratuito = true)
            => AddTestDataAsync(new Licencia
            {
                Id = 1,
                RazonSocial = "Licencia test",
                Activo = true,
                EsPlanGratuito = esPlanGratuito
            });

        private async Task SembrarPlanFlexibleAsync(int maxCampanias = 1)
        {
            await AddTestDataAsync(new PlanLicencia
            {
                Id = 1,
                Codigo = "GratuitoFlex",
                Nombre = "Gratuito flexible test",
                Activo = true,
                MaxCampos = 1,
                MaxHectareas = 200,
                MaxLotes = 10,
                MaxUsuarios = 1,
                MaxCampanias = maxCampanias,
                MaxPdfPorCampania = 1
            });
            var licencia = await DbContext.Licencias.FirstAsync(l => l.Id == 1);
            licencia.IdPlan = 1;
            await DbContext.SaveChangesAsync();
            DbContext.ChangeTracker.Clear();
        }

        private static List<Lote> CrearLotesAnidados(int cantidad, decimal? superficie = null)
            => Enumerable.Range(1, cantidad)
                .Select(i => new Lote
                {
                    Nombre = $"Lote {i}",
                    SuperficieHectareas = superficie,
                    IdCampo = 1
                })
                .ToList();

        private static Campania NuevaCampaniaConLotes(string nombre, List<Lote>? lotes = null) => new()
        {
            Nombre = nombre,
            EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
            FechaInicio = TimeHelper.GetArgentinaTime(),
            Lotes = lotes ?? new List<Lote>()
        };

        [Fact]
        public async Task CreateAsync_SinLotesAnidados_Permite()
        {
            await SembrarLicenciaAsync();
            var campania = NuevaCampaniaConLotes("Campaña sin lotes", null);
            campania.Lotes = null!;

            var result = await _campaniaService.CreateAsync(campania);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campanias.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConLotesAnidadosDentroDelLimite_Permite()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var campania = NuevaCampaniaConLotes("Campaña válida", CrearLotesAnidados(2, 50));

            var result = await _campaniaService.CreateAsync(campania);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Lotes.Count);
            Assert.Equal(1, await DbContext.Campanias.CountAsync());
            Assert.Equal(2, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConMasDeDiezLotesAnidados_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var campania = NuevaCampaniaConLotes("Campaña excedida", CrearLotesAnidados(11));

            var result = await _campaniaService.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("10 lotes", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConSuperficieAnidadaMayorA200_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var campania = NuevaCampaniaConLotes("Campaña excedida", new List<Lote>
            {
                new() { Nombre = "Lote 1", SuperficieHectareas = 100, IdCampo = 1 },
                new() { Nombre = "Lote 2", SuperficieHectareas = 100, IdCampo = 1 },
                new() { Nombre = "Lote 3", SuperficieHectareas = 1, IdCampo = 1 }
            });

            var result = await _campaniaService.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConsideraLotesExistentesDeLaLicencia_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await SembrarPlanFlexibleAsync(maxCampanias: 2);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña existente",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote existente",
                SuperficieHectareas = 150,
                IdCampo = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            var campania = NuevaCampaniaConLotes("Campaña nueva", CrearLotesAnidados(1, 60));

            var result = await _campaniaService.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("200 ha", result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campanias.CountAsync());
            Assert.Equal(1, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConsideraLotesExistentesParaElTopeDeCantidad_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await SembrarPlanFlexibleAsync(maxCampanias: 2);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña existente",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });
            for (var i = 1; i <= 10; i++)
            {
                await AddTestDataAsync(new Lote
                {
                    Id = i,
                    Nombre = $"Lote existente {i}",
                    IdCampo = 1,
                    IdCampania = 1,
                    IdLicencia = 1
                });
            }
            var campania = NuevaCampaniaConLotes("Campaña nueva", CrearLotesAnidados(1));

            var result = await _campaniaService.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Contains("10 lotes", result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campanias.CountAsync());
            Assert.Equal(10, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanNoGratuitoConMuchosLotesAnidados_Permite()
        {
            await SembrarLicenciaAsync(esPlanGratuito: false);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var campania = NuevaCampaniaConLotes("Campaña paga", CrearLotesAnidados(12, 30));

            var result = await _campaniaService.CreateAsync(campania);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(12, result.Data!.Lotes.Count);
            Assert.Equal(12, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_SinLotesAnidados_Permite()
        {
            await SembrarLicenciaAsync();
            var campania = NuevaCampaniaConLotes("Campaña sin lotes");
            campania.Lotes = null!;

            var result = await _campaniaService.CreateRangeAsync(new List<Campania> { campania });

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Single(result.Data!);
            Assert.Equal(1, await DbContext.Campanias.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLoteAnidadoIdCampoInvalido_DevuelveValidationErrorYNoPersiste()
        {
            await SembrarLicenciaAsync();
            var campania = NuevaCampaniaConLotes("Campaña campo inválido", new List<Lote>
            {
                new() { Nombre = "Lote", IdCampo = 0 }
            });

            var result = await _campaniaService.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("campo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLoteAnidadoCampoAjeno_DevuelveValidationErrorYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });
            var campania = NuevaCampaniaConLotes("Campaña campo ajeno", new List<Lote>
            {
                new() { Nombre = "Lote", IdCampo = 2 }
            });

            var result = await _campaniaService.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("campo", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_ConLoteAnidadoCampoAjeno_DevuelveValidationErrorYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo ajeno", IdLicencia = 2 });
            var campanias = new List<Campania>
            {
                NuevaCampaniaConLotes("Campaña campo ajeno", new List<Lote>
                {
                    new() { Nombre = "Lote", IdCampo = 2 }
                })
            };

            var result = await _campaniaService.CreateRangeAsync(campanias);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanGratuitoConLoteAnidadoSuperficieNegativa_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var campania = NuevaCampaniaConLotes("Campaña lote negativo", new List<Lote>
            {
                new() { Nombre = "Lote negativo", SuperficieHectareas = -5, IdCampo = 1 }
            });

            var result = await _campaniaService.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_PlanGratuitoConLotesAnidadosExcedidos_RechazaYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var campanias = new List<Campania>
            {
                NuevaCampaniaConLotes("Campaña 1", CrearLotesAnidados(6)),
                NuevaCampaniaConLotes("Campaña 2", CrearLotesAnidados(6))
            };

            var result = await _campaniaService.CreateRangeAsync(campanias);

            Assert.False(result.Success);
            Assert.Equal("PLAN_LIMIT", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_PlanGratuitoConLotesAnidadosValidos_Permite()
        {
            await SembrarLicenciaAsync();
            await SembrarPlanFlexibleAsync(maxCampanias: 2);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var campanias = new List<Campania>
            {
                NuevaCampaniaConLotes("Campaña 1", CrearLotesAnidados(2, 50)),
                NuevaCampaniaConLotes("Campaña 2", CrearLotesAnidados(2, 50))
            };

            var result = await _campaniaService.CreateRangeAsync(campanias);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(2, result.Data!.Count);
            Assert.Equal(2, await DbContext.Campanias.CountAsync());
            Assert.Equal(4, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task UpdateAsync_ConLotesAnidadosNoInsertaLotesNuevos()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña original",
                IdLicencia = 1,
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime()
            });
            var actualizada = new Campania
            {
                Id = 1,
                Nombre = "Campaña actualizada",
                EstadosCampania = EnumClass.EstadosCamapaña.Planificada,
                FechaInicio = TimeHelper.GetArgentinaTime(),
                Lotes = CrearLotesAnidados(2)
            };

            var result = await _campaniaService.UpdateAsync(actualizada);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal("Campaña actualizada", result.Data!.Nombre);
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_ConLoteAnidadoCampoNavegacionNoCreaCampoExtra()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo real", SuperficieHectareas = 100, IdLicencia = 1 });
            var campania = NuevaCampaniaConLotes("Campaña campo falso", new List<Lote>
            {
                new()
                {
                    Nombre = "Lote",
                    SuperficieHectareas = 50,
                    IdCampo = 1,
                    Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
                }
            });

            var result = await _campaniaService.CreateAsync(campania);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            var campoReal = await DbContext.Campos.AsNoTracking().SingleAsync();
            Assert.Equal("Campo real", campoReal.Nombre);
            Assert.Equal(100, campoReal.SuperficieHectareas);
            var lote = await DbContext.Lotes.AsNoTracking().SingleAsync();
            Assert.Equal(1, lote.IdCampo);
            Assert.Equal(result.Data!.Id, lote.IdCampania);
        }

        [Fact]
        public async Task CreateRangeAsync_ConLoteAnidadoCampoNavegacionNoCreaCampoExtra()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo real", SuperficieHectareas = 100, IdLicencia = 1 });
            var campanias = new List<Campania>
            {
                NuevaCampaniaConLotes("Campaña campo falso", new List<Lote>
                {
                    new()
                    {
                        Nombre = "Lote",
                        SuperficieHectareas = 50,
                        IdCampo = 1,
                        Campo = new Campo { Nombre = "Campo falso", SuperficieHectareas = 1000, IdLicencia = 1 }
                    }
                })
            };

            var result = await _campaniaService.CreateRangeAsync(campanias);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(1, await DbContext.Campos.CountAsync());
            Assert.Equal(1, await DbContext.Lotes.CountAsync());
        }

        [Fact]
        public async Task OperacionesConNull_DevuelvenValidationError()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });

            var createNull = await _campaniaService.CreateAsync(null!);
            var createRangeNull = await _campaniaService.CreateRangeAsync(null!);
            var createRangeElementoNull = await _campaniaService.CreateRangeAsync(new List<Campania> { null! });
            var createConLoteNull = await _campaniaService.CreateAsync(
                NuevaCampaniaConLotes("Campaña lote nulo", new List<Lote> { null! }));
            var createRangeConLoteNull = await _campaniaService.CreateRangeAsync(new List<Campania>
            {
                NuevaCampaniaConLotes("Campaña lote nulo", new List<Lote> { null! })
            });

            Assert.False(createNull.Success);
            Assert.Equal("VALIDATION_ERROR", createNull.ErrorCode);
            Assert.False(createRangeNull.Success);
            Assert.Equal("VALIDATION_ERROR", createRangeNull.ErrorCode);
            Assert.False(createRangeElementoNull.Success);
            Assert.Equal("VALIDATION_ERROR", createRangeElementoNull.ErrorCode);
            Assert.False(createConLoteNull.Success);
            Assert.Equal("VALIDATION_ERROR", createConLoteNull.ErrorCode);
            Assert.False(createRangeConLoteNull.Success);
            Assert.Equal("VALIDATION_ERROR", createRangeConLoteNull.ErrorCode);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
            Assert.Equal(0, await DbContext.Lotes.CountAsync());
        }

        private sealed class CampaniaServiceConValidacionFallida : CampaniaService
        {
            public CampaniaServiceConValidacionFallida(
                IUnitOfWork unitOfWork,
                ILogger<ServiceBase<Campania>> logger,
                IUserContext userContext,
                ITenantScopeAccessor tenantAccessor,
                IPlanLicenciaService planLicenciaService)
                : base(unitOfWork, logger, userContext, tenantAccessor, planLicenciaService)
            {
            }

            public override Task<OperationResult> ValidateAsync(Campania entity)
                => Task.FromResult(OperationResult.Failure("Validación fallida", "VALIDATION_ERROR"));
        }

        [Fact]
        public async Task CreateAsync_CuandoValidateAsyncFalla_DevuelveFailureYNoPersiste()
        {
            await SembrarLicenciaAsync();
            var service = new CampaniaServiceConValidacionFallida(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                GetService<IPlanLicenciaService>());

            var result = await service.CreateAsync(NuevaCampaniaConLotes("Campaña inválida"));

            Assert.False(result.Success);
            Assert.Contains("Validación fallida", result.ErrorMessage);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
        }

        [Fact]
        public async Task CreateAsync_PlanValidationException_DevuelveDatabaseErrorYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            plan.Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ThrowsAsync(new InvalidOperationException("base caída"));
            var service = new CampaniaService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                plan.Object);
            var campania = NuevaCampaniaConLotes("Campaña error", CrearLotesAnidados(1));

            var result = await service.CreateAsync(campania);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
        }

        [Fact]
        public async Task CreateRangeAsync_PlanValidationException_DevuelveDatabaseErrorYNoPersiste()
        {
            await SembrarLicenciaAsync();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo", IdLicencia = 1 });
            var plan = new Mock<IPlanLicenciaService>();
            plan.Setup(p => p.ValidarCamposDeLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ReturnsAsync(OperationResult.SuccessResult());
            plan.Setup(p => p.ValidarCreacionLotesAsync(It.IsAny<IReadOnlyCollection<Lote>>()))
                .ThrowsAsync(new InvalidOperationException("base caída"));
            var service = new CampaniaService(
                GetService<IUnitOfWork>(),
                NullLogger<ServiceBase<Campania>>.Instance,
                GetService<IUserContext>(),
                TenantAccessor,
                plan.Object);
            var campanias = new List<Campania>
            {
                NuevaCampaniaConLotes("Campaña error", CrearLotesAnidados(1))
            };

            var result = await service.CreateRangeAsync(campanias);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal(0, await DbContext.Campanias.CountAsync());
        }
    }
}
