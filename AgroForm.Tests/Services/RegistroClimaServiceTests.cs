using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using System.Linq.Expressions;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class RegistroClimaServiceTests : ServiceTestBase
    {
        private readonly IRegistroClimaService _registroClimaService;

        public RegistroClimaServiceTests()
        {
            _registroClimaService = GetService<IRegistroClimaService>();
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarSoloLicenciaActual()
        {
            // Arrange
            var registro1 = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now.AddDays(-2),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro seco",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var registro2 = new RegistroClima 
            { 
                Id = 2, 
                Fecha = DateTime.Now.AddDays(-1),
                Milimetros = 5,
                TipoClima = EnumClass.TipoClima.Granizo,
                Observaciones = "Registro lluvioso",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var registroOtraLicencia = new RegistroClima 
            { 
                Id = 3, 
                Fecha = DateTime.Now,
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro de otra licencia",
                IdCampo = 1,
                IdLicencia = 2,
                IdCampania = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "otro_usuario"
            };

            await AddTestDataAsync(registro1);
            await AddTestDataAsync(registro2);
            await AddTestDataAsync(registroOtraLicencia);

            // Act
            var result = await _registroClimaService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count); // Solo los de licencia 1 (GetAllAsync ahora filtra por licencia)
            Assert.All(result.Data, r => Assert.Equal(1, r.IdLicencia));
        }

        [Fact]
        public async Task GetAllAsync_DebeRetornarVacio_CuandoNoHayDatos()
        {
            // Act
            var result = await _registroClimaService.GetAllAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetAllWithDetailsAsync_DebeRetornarSoloLicenciaActual()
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
            var registro1 = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now.AddDays(-2),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro seco",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };
            var registroOtraLicencia = new RegistroClima 
            { 
                Id = 2, 
                Fecha = DateTime.Now,
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro de otra licencia",
                IdCampo = 1,
                IdLicencia = 2,
                IdCampania = 1
            };

            await AddTestDataAsync(campo);
            await AddTestDataAsync(registro1);
            await AddTestDataAsync(registroOtraLicencia);

            // Act
            var result = await _registroClimaService.GetAllWithDetailsAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data); // Solo el de licencia 1 (GetAllWithDetailsAsync ahora filtra por licencia)
            Assert.Equal(1, result.Data[0].IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var registro = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now.AddDays(-1),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro test",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };
            await AddTestDataAsync(registro);

            // Act
            var result = await _registroClimaService.GetByIdAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(1, result.Data.Id);
            Assert.Equal(0, result.Data.Milimetros);
            Assert.Equal(1, result.Data.IdLicencia);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdInvalido()
        {
            // Act
            var result = await _registroClimaService.GetByIdAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("No se encontró el registro", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByIdAsync_DebeRetornarNotFound_CuandoIdDeOtraLicencia()
        {
            // Arrange
            var registroOtraLicencia = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now,
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro de otra licencia",
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(registroOtraLicencia);

            // Act
            var result = await _registroClimaService.GetByIdAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetByIdWithDetailsAsync_DebeRetornarCorrecto_CuandoIdValido()
        {
            // Arrange
            var registro = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now.AddDays(-1),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro test",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };
            await AddTestDataAsync(registro);

            // Act
            var result = await _registroClimaService.GetByIdWithDetailsAsync(1);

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
            var nuevoRegistro = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime(),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
                // No asignar IdLicencia ni IdCampania
            };

            // Act
            var result = await _registroClimaService.CreateAsync(nuevoRegistro);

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

            var registroOriginal = new RegistroClima
            {
                Id = 1, 
                Fecha = DateTime.Now.AddDays(-1),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro test",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                RegistrationDate = DateTime.Now.AddDays(-1),
                RegistrationUser = "usuario_original"
            };
            await AddTestDataAsync(registroOriginal);

            var registroActualizado = new RegistroClima
            {
                Id = 1,
                Fecha = DateTime.Now,
                Milimetros = 5,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro actualizado",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };

            // Act
            var result = await _registroClimaService.UpdateAsync(registroActualizado);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(registroActualizado.Fecha.Date, result.Data.Fecha.Date);
            Assert.Equal(1, result.Data.IdLicencia); // Preservado
            Assert.Equal(1, result.Data.IdCampania); // Preservado
            Assert.Equal("usuario_original", result.Data.RegistrationUser); // Preservado
        }

        [Fact]
        public async Task UpdateAsync_DebeRetornarNotFound_CuandoNoExiste()
        {
            // Arrange
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });

            var registroInexistente = new RegistroClima
            {
                Id = 999,
                Fecha = DateTime.Now,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro test",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };

            // Act
            var result = await _registroClimaService.UpdateAsync(registroInexistente);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_DebeEliminarSoloDeLicenciaActual()
        {
            // Arrange
            var registroMismaLicencia = new RegistroClima
            {
                Id = 1,
                Fecha = DateTime.Now.AddDays(-1),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro test",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };
            var registroOtraLicencia = new RegistroClima
            {
                Id = 2,
                Fecha = DateTime.Now,
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro de otra licencia",
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(registroMismaLicencia);
            await AddTestDataAsync(registroOtraLicencia);

            // Clear change tracker to avoid EF tracking conflict when DeleteAsync does get + remove
            DbContext.ChangeTracker.Clear();

            // Act
            var result = await _registroClimaService.DeleteAsync(1);

            // Assert
            Assert.True(result.Success);
            
            // Verificar que solo se eliminó el de la licencia correcta (consultando directo en BD porque GetByIdAsync filtra por licencia)
            var registroRestante = await DbContext.Set<RegistroClima>().IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == 2);
            Assert.NotNull(registroRestante); // El de otra licencia todavía existe
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoEsDeOtraLicencia()
        {
            // Arrange
            var registroOtraLicencia = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now,
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro de otra licencia",
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(registroOtraLicencia);

            // Act
            var result = await _registroClimaService.DeleteAsync(1);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_DebeRetornarError_CuandoNoExiste()
        {
            // Act
            var result = await _registroClimaService.DeleteAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarTrue_CuandoExiste()
        {
            // Arrange
            var registro = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now.AddDays(-1),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro test",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };
            await AddTestDataAsync(registro);

            // Act
            var exists = await _registroClimaService.ExistsAsync(1);

            // Assert
            Assert.True(exists);
        }

        [Fact]
        public async Task ExistsAsync_DebeRetornarFalse_CuandoNoExiste()
        {
            // Act
            var exists = await _registroClimaService.ExistsAsync(999);

            // Assert
            Assert.False(exists);
        }

        [Fact]
        public async Task GetQuery_DebeRetornarQueryableConFiltros()
        {
            // Arrange
            var registro1 = new RegistroClima 
            { 
                Id = 1, 
                Fecha = DateTime.Now.AddDays(-2),
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro test",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            };
            var registro2 = new RegistroClima 
            { 
                Id = 2, 
                Fecha = DateTime.Now,
                Milimetros = 0,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Registro de otra licencia",
                IdLicencia = 2,
                IdCampania = 1
            };
            await AddTestDataAsync(registro1);
            await AddTestDataAsync(registro2);

            // Act
            var query = _registroClimaService.GetQuery();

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

            var registro = new RegistroClima
            {
                Fecha = DateTime.Now,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 2
            };

            var result = await _registroClimaService.CreateAsync(registro);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El campo no existe o no pertenece a su licencia.", result.ErrorMessage);
        }

        [Fact]
        public async Task GetByCampaniaAsync_DebeIncluirCampaniaIndicadaYRegistrosSinCampania()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1, IdLicencia = 1, IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2, Fecha = ahora.AddMonths(-8), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1, IdLicencia = 1, IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 3, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 2, IdLicencia = 1, IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 4, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = null, IdLicencia = 1, IdCampo = 1
            });

            // Act
            var result = await _registroClimaService.GetByCampaniaAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(3, result.Data.Count);
            Assert.DoesNotContain(result.Data, r => r.Id == 3); // otra campaña
            Assert.Contains(result.Data, r => r.Id == 4 && r.IdCampania == null);
        }

        [Fact]
        public async Task GetRegistroClimasAsync_DebeFiltrarFechaTipoYCampoIncluyendoSinCampania()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Otro Campo", IdLicencia = 1 });

            await AddTestDataAsync(new RegistroClima
            {
                Id = 1, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1, IdLicencia = 1, IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2, Fecha = ahora.AddMonths(-8), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1, IdLicencia = 1, IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 3, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 2, IdLicencia = 1, IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 4, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Granizo,
                IdCampania = 1, IdLicencia = 1, IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 5, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1, IdLicencia = 1, IdCampo = 2
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 6, Fecha = ahora.AddMonths(-1), TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = null, IdLicencia = 1, IdCampo = 1
            });

            // Act
            var todos = await _registroClimaService.GetRegistroClimasAsync(6);
            var soloCampo1 = await _registroClimaService.GetRegistroClimasAsync(6, 1);

            // Assert
            Assert.True(todos.Success);
            Assert.Equal(5, todos.Data.Count);
            Assert.DoesNotContain(todos.Data, r => r.Id == 2); // fuera de la ventana
            Assert.Contains(todos.Data, r => r.Id == 3); // otra campaña se incluye
            Assert.Contains(todos.Data, r => r.Id == 6 && r.IdCampania == null); // sin campaña se incluye

            Assert.True(soloCampo1.Success);
            Assert.Equal(4, soloCampo1.Data.Count);
            Assert.All(soloCampo1.Data, r => Assert.Equal(1, r.IdCampo));
            Assert.Contains(soloCampo1.Data, r => r.Id == 6);
        }

        [Fact]
        public async Task GetRegistroClimasHistoricoAsync_DebeRetornarMismoPeriodoDelAnioAnteriorIncluyendoSinCampania()
        {
            // Arrange
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                Fecha = ahora.AddYears(-1).AddMonths(-1),
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1,
                IdLicencia = 1,
                IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2,
                Fecha = ahora.AddMonths(-1),
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1,
                IdLicencia = 1,
                IdCampo = 1
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 3,
                Fecha = ahora.AddYears(-1).AddMonths(-1),
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = null,
                IdLicencia = 1,
                IdCampo = 1
            });

            // Act
            var result = await _registroClimaService.GetRegistroClimasHistoricoAsync(6);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(2, result.Data.Count);
            Assert.Contains(result.Data, r => r.Id == 1);
            Assert.Contains(result.Data, r => r.Id == 3 && r.IdCampania == null);
            Assert.DoesNotContain(result.Data, r => r.Id == 2);
        }

        [Fact]
        public async Task CreateAsync_AltaManual_FuerzaCamposDeServidorEIgnoraPayload()
        {
            // Arrange
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            var registro = new RegistroClima
            {
                Fecha = fecha,
                Milimetros = 7.5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Manual",
                IdCampo = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = "clave-forjada",
                Confirmado = false,
                IdCampania = 99
            };

            // Act
            var result = await _registroClimaService.CreateAsync(registro);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, result.Data.Origen);
            Assert.Null(result.Data.Fuente);
            Assert.Null(result.Data.ClaveExterna);
            Assert.True(result.Data.Confirmado);
            Assert.Equal(1, result.Data.IdCampania);
            Assert.Equal(1, result.Data.IdLicencia);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.Null(guardado.Fuente);
            Assert.Null(guardado.ClaveExterna);
            Assert.True(guardado.Confirmado);
            Assert.Equal(1, guardado.IdCampania);
        }

        [Fact]
        public async Task CreateAsync_LluviaSobreAutomaticoMismoCampoYFecha_ConvierteElRegistroAManual()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha.AddHours(6),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 7,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fecha:yyyy-MM-dd}",
                Confirmado = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fecha,
                Mensaje = "Aviso",
                Leida = false
            });

            var nuevo = new RegistroClima
            {
                Fecha = fecha,
                Milimetros = 12.5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Corrección manual",
                IdCampo = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = "forjada",
                Confirmado = false,
                IdCampania = 99
            };

            // Act
            var result = await _registroClimaService.CreateAsync(nuevo);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(10, result.Data.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, result.Data.Origen);
            Assert.Null(result.Data.Fuente);
            Assert.Null(result.Data.ClaveExterna);
            Assert.True(result.Data.Confirmado);
            Assert.Equal(12.5m, result.Data.Milimetros);
            Assert.Equal("Corrección manual", result.Data.Observaciones);
            Assert.Equal(1, result.Data.IdCampania);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(10, guardado.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.Null(guardado.Fuente);
            Assert.Null(guardado.ClaveExterna);
            Assert.True(guardado.Confirmado);

            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.True(notificacion.Leida);
        }

        [Fact]
        public async Task CreateAsync_GranizoMismoCampoYFecha_NoConvierteLluviaAutomatica()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fecha:yyyy-MM-dd}",
                Confirmado = false
            });

            var granizo = new RegistroClima
            {
                Fecha = fecha,
                Milimetros = 0m,
                TipoClima = EnumClass.TipoClima.Granizo,
                Observaciones = "Granizo manual",
                IdCampo = 1
            };

            // Act
            var result = await _registroClimaService.CreateAsync(granizo);

            // Assert
            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            var registros = await DbContext.RegistrosClima.AsNoTracking().ToListAsync();
            Assert.Equal(2, registros.Count);
            Assert.Contains(registros, r =>
                r.Id == 10
                && r.Origen == EnumClass.OrigenRegistroClima.Automatico
                && r.TipoClima == EnumClass.TipoClima.Lluvia
                && r.Milimetros == 5m);
            Assert.Contains(registros, r =>
                r.Id != 10
                && r.TipoClima == EnumClass.TipoClima.Granizo
                && r.Origen == EnumClass.OrigenRegistroClima.Manual
                && r.Confirmado);
        }

        [Fact]
        public async Task UpdateAsync_AutomaticoAManual_ConservaCampaniaYLimpiaFuenteYClaveExterna()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Automático",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 7,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fecha:yyyy-MM-dd}",
                Confirmado = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fecha,
                Mensaje = "Aviso",
                Leida = false
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 8.5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Editado",
                IdCampo = 1,
                IdLicencia = 99,
                IdCampania = 99,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Fuente forjada",
                ClaveExterna = "clave forjada",
                Confirmado = false
            };

            // Act
            var result = await _registroClimaService.UpdateAsync(payload);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(10, result.Data.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, result.Data.Origen);
            Assert.Null(result.Data.Fuente);
            Assert.Null(result.Data.ClaveExterna);
            Assert.True(result.Data.Confirmado);
            Assert.Equal(7, result.Data.IdCampania);
            Assert.Equal(1, result.Data.IdLicencia);
            Assert.Equal(8.5m, result.Data.Milimetros);
            Assert.Equal("Editado", result.Data.Observaciones);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.Null(guardado.Fuente);
            Assert.Null(guardado.ClaveExterna);
            Assert.True(guardado.Confirmado);
            Assert.Equal(7, guardado.IdCampania);
            Assert.Equal(1, guardado.IdLicencia);

            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.True(notificacion.Leida);
        }

        [Fact]
        public async Task UpdateAsync_Manual_SigueManualYNoMueveCampaniaNiAceptaPayload()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Original",
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Fuente = null,
                ClaveExterna = null,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = "testuser"
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 6m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Nuevo",
                IdCampo = 1,
                IdCampania = 99,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = "clave-forjada",
                Confirmado = false
            };

            // Act
            var result = await _registroClimaService.UpdateAsync(payload);

            // Assert
            Assert.True(result.Success);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, result.Data.Origen);
            Assert.Null(result.Data.Fuente);
            Assert.Null(result.Data.ClaveExterna);
            Assert.True(result.Data.Confirmado);
            Assert.Equal(5, result.Data.IdCampania);
            Assert.Equal(6m, result.Data.Milimetros);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.Null(guardado.Fuente);
            Assert.Null(guardado.ClaveExterna);
            Assert.True(guardado.Confirmado);
            Assert.Equal(5, guardado.IdCampania);
        }

        [Fact]
        public async Task DeleteAsync_SincronizaAvisosYMarcaLeidaLaNotificacionPendiente()
        {
            // Arrange
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fecha:yyyy-MM-dd}",
                Confirmado = false
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fecha,
                Mensaje = "Aviso",
                Leida = false
            });

            // Act
            var result = await _registroClimaService.DeleteAsync(10);

            // Assert
            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            Assert.False(await DbContext.RegistrosClima.AsNoTracking().AnyAsync());
            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.True(notificacion.Leida);
            Assert.NotNull(notificacion.FechaLeida);
        }

        // ============================================================
        // Validaciones y cobertura adicional
        // ============================================================

        private RegistroClimaService CrearServiceConUnitOfWork(
            IUnitOfWork unitOfWork,
            IUserContext? userContext = null,
            INotificacionService? notificacionService = null)
        {
            return new RegistroClimaService(
                unitOfWork,
                Mock.Of<ILogger<ServiceBase<RegistroClima>>>(),
                userContext ?? GetService<IUserContext>(),
                notificacionService ?? Mock.Of<INotificacionService>());
        }

        private Mock<IUnitOfWork> CrearUnitOfWorkMock(int saveResult)
        {
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Campo>()).Returns(new GenericRepository<Campo>(DbContext));
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(new GenericRepository<RegistroClima>(DbContext));
            uow.Setup(u => u.Repository<Campania>()).Returns(new GenericRepository<Campania>(DbContext));
            uow.Setup(u => u.SaveAsync()).ReturnsAsync(saveResult);
            return uow;
        }

        private static Mock<IGenericRepository<Campo>> CrearRepoCampoMock(int idCampo = 1)
        {
            var repo = new Mock<IGenericRepository<Campo>>();
            repo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<Campo, bool>>>()))
                .ReturnsAsync(new Campo { Id = idCampo, Nombre = "Campo", IdLicencia = 1 });
            return repo;
        }

        private static Mock<INotificacionService> CrearNotificacionMock()
        {
            var notificacion = new Mock<INotificacionService>();
            notificacion.Setup(s => s.SincronizarAvisosLluviaAsync(
                    It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            return notificacion;
        }

        [Fact]
        public async Task ValidateAsync_CampoInexistenteOIdCero_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });

            foreach (var idCampo in new[] { 0, 999 })
            {
                var registro = new RegistroClima
                {
                    Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                    Milimetros = 5m,
                    TipoClima = EnumClass.TipoClima.Lluvia,
                    IdCampo = idCampo
                };

                var result = await _registroClimaService.ValidateAsync(registro);

                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
                Assert.Equal("El campo no existe o no pertenece a su licencia.", result.ErrorMessage);
            }
        }

        [Fact]
        public async Task ValidateAsync_LluviaFueraDeRango_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });

            foreach (var mm in new[] { 0m, 0.09m, 1000m })
            {
                var registro = new RegistroClima
                {
                    Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                    Milimetros = mm,
                    TipoClima = EnumClass.TipoClima.Lluvia,
                    IdCampo = 1
                };

                var result = await _registroClimaService.ValidateAsync(registro);

                Assert.False(result.Success);
                Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
                Assert.Equal("Los milímetros de lluvia deben estar entre 0,1 y 999,9.", result.ErrorMessage);
            }
        }

        [Fact]
        public async Task ValidateAsync_LluviaEnRangoYGranizoCero_DevuelveSuccess()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });

            foreach (var mm in new[] { 0.1m, 10m, 999.9m })
            {
                var lluvia = new RegistroClima
                {
                    Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                    Milimetros = mm,
                    TipoClima = EnumClass.TipoClima.Lluvia,
                    IdCampo = 1
                };

                var result = await _registroClimaService.ValidateAsync(lluvia);

                Assert.True(result.Success);
            }

            var granizo = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 0m,
                TipoClima = EnumClass.TipoClima.Granizo,
                IdCampo = 1
            };

            var granizoResult = await _registroClimaService.ValidateAsync(granizo);
            Assert.True(granizoResult.Success);
        }

        [Fact]
        public async Task ValidateAsync_GranizoConMilimetros_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            var granizo = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Granizo,
                IdCampo = 1
            };

            var result = await _registroClimaService.ValidateAsync(granizo);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El granizo no debe informar milímetros.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_ConCampoIdCero_DevuelveValidationError()
        {
            var registro = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 0
            };

            var result = await _registroClimaService.CreateAsync(registro);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El campo no existe o no pertenece a su licencia.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_LluviaConMilimetrosInvalidos_NoModificaAutomaticoExistente()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fecha:yyyy-MM-dd}",
                Confirmado = false
            });

            var payload = new RegistroClima
            {
                Fecha = fecha,
                Milimetros = 0.05m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await _registroClimaService.CreateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("Los milímetros de lluvia deben estar entre 0,1 y 999,9.", result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(10, guardado.Id);
            Assert.Equal(5m, guardado.Milimetros);
            Assert.Equal(EnumClass.OrigenRegistroClima.Automatico, guardado.Origen);
            Assert.False(guardado.Confirmado);
        }

        [Fact]
        public async Task CreateAsync_GranizoConMilimetros_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            var payload = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 0.5m,
                TipoClima = EnumClass.TipoClima.Granizo,
                IdCampo = 1
            };

            var result = await _registroClimaService.CreateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El granizo no debe informar milímetros.", result.ErrorMessage);
        }

        [Fact]
        public async Task UpdateAsync_ConMilimetrosInvalidos_DevuelveValidationErrorYNoModifica()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 1000m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(4m, guardado.Milimetros);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.True(guardado.Confirmado);
            Assert.Equal(5, guardado.IdCampania);
        }

        [Fact]
        public async Task UpdateAsync_ConIdDeOtraLicencia_DevuelveNotFoundSinTocarElRegistro()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 20,
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 8m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 2,
                IdCampania = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = "openmeteo:1:otra",
                Confirmado = false
            });

            var payload = new RegistroClima
            {
                Id = 20,
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 9m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                Observaciones = "Intento",
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Equal("El registro que intenta actualizar no existe.", result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            using (TenantAccessor.BeginSystemScope("assert registro ajeno"))
            {
                var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync(r => r.Id == 20);
                Assert.Equal(8m, guardado.Milimetros);
                Assert.Equal(EnumClass.OrigenRegistroClima.Automatico, guardado.Origen);
                Assert.Null(guardado.Observaciones);
            }
        }

        [Fact]
        public async Task UpdateAsync_CuandoCambiaFecha_SincronizaAvisosDeAmbasFechas()
        {
            var fechaOriginal = TimeHelper.GetArgentinaTime().Date.AddDays(-2);
            var fechaNueva = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fechaOriginal,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fechaOriginal,
                Mensaje = "Aviso original",
                Leida = false
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 2,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fechaNueva,
                Mensaje = "Aviso nuevo",
                Leida = false
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fechaNueva,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            var notificaciones = await DbContext.Notificaciones.AsNoTracking().ToListAsync();
            Assert.Equal(2, notificaciones.Count);
            Assert.All(notificaciones, n => Assert.True(n.Leida));
        }

        [Fact]
        public async Task UpdateAsync_CuandoSaveDevuelveCero_DevuelveSaveFailed()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });

            var service = CrearServiceConUnitOfWork(CrearUnitOfWorkMock(0).Object);
            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await service.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            Assert.Equal("No se pudo actualizar el registro.", result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task UpdateAsync_CuandoRepositorioLanza_DevuelveDatabaseError()
        {
            var campoRepo = CrearRepoCampoMock();
            var registroRepo = new Mock<IGenericRepository<RegistroClima>>();
            registroRepo.Setup(r => r.Query()).Throws(new InvalidOperationException("boom"));

            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Campo>()).Returns(campoRepo.Object);
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(registroRepo.Object);
            var service = CrearServiceConUnitOfWork(uow.Object);

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await service.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo actualizar el registro.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_ConversionCuandoSaveDevuelveCero_DevuelveSaveFailed()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fecha:yyyy-MM-dd}",
                Confirmado = false
            });

            var service = CrearServiceConUnitOfWork(CrearUnitOfWorkMock(0).Object);
            var payload = new RegistroClima
            {
                Fecha = fecha,
                Milimetros = 6m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await service.CreateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            Assert.Equal("No se pudo insertar el registro.", result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task CreateAsync_InsercionCuandoSaveDevuelveCero_DevuelveSaveFailed()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            var service = CrearServiceConUnitOfWork(CrearUnitOfWorkMock(0).Object);
            var payload = new RegistroClima
            {
                Fecha = fecha,
                Milimetros = 6m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await service.CreateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task CreateAsync_CuandoRepositorioLanza_DevuelveDatabaseError()
        {
            var campoRepo = CrearRepoCampoMock();
            var registroRepo = new Mock<IGenericRepository<RegistroClima>>();
            registroRepo.Setup(r => r.Query()).Throws(new InvalidOperationException("boom"));

            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<Campo>()).Returns(campoRepo.Object);
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(registroRepo.Object);
            var service = CrearServiceConUnitOfWork(uow.Object);

            var payload = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await service.CreateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo insertar el registro.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_ConLicenciaCero_NoSincronizaAvisos()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            var userContext = new Mock<IUserContext>();
            userContext.SetupGet(c => c.IdCampaña).Returns((int?)null);
            userContext.SetupGet(c => c.IdLicencia).Returns((int?)null);
            var notificacion = CrearNotificacionMock();
            var service = CrearServiceConUnitOfWork(
                CrearUnitOfWorkMock(1).Object,
                userContext.Object,
                notificacion.Object);

            var payload = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await service.CreateAsync(payload);

            Assert.True(result.Success);
            notificacion.Verify(s => s.SincronizarAvisosLluviaAsync(
                It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
            DbContext.ChangeTracker.Clear();
        }

        [Fact]
        public async Task CreateAsync_CuandoSincronizarAvisosLanza_NoFallaLaOperacion()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            var notificacion = CrearNotificacionMock();
            notificacion.Setup(s => s.SincronizarAvisosLluviaAsync(
                    It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("fallo avisos"));
            var service = CrearServiceConUnitOfWork(GetService<IUnitOfWork>(), notificacionService: notificacion.Object);

            var payload = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await service.CreateAsync(payload);

            Assert.True(result.Success);
            notificacion.Verify(s => s.SincronizarAvisosLluviaAsync(
                1, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetRegistroClimasAsync_CuandoRepositorioLanza_DevuelveDatabaseError()
        {
            var registroRepo = new Mock<IGenericRepository<RegistroClima>>();
            registroRepo.Setup(r => r.Query()).Throws(new InvalidOperationException("boom"));
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(registroRepo.Object);
            var service = CrearServiceConUnitOfWork(uow.Object);

            var result = await service.GetRegistroClimasAsync(6, 1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetRegistroClimasHistoricoAsync_CuandoRepositorioLanza_DevuelveDatabaseError()
        {
            var registroRepo = new Mock<IGenericRepository<RegistroClima>>();
            registroRepo.Setup(r => r.Query()).Throws(new InvalidOperationException("boom"));
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(registroRepo.Object);
            var service = CrearServiceConUnitOfWork(uow.Object);

            var result = await service.GetRegistroClimasHistoricoAsync(6, 1);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task GetRegistroClimasHistoricoAsync_ConIdCampo_FiltraPorCampo()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Dos", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                Fecha = ahora.AddYears(-1).AddMonths(-1),
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1,
                IdLicencia = 1,
                IdCampo = 1,
                Milimetros = 5m
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2,
                Fecha = ahora.AddYears(-1).AddMonths(-1),
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampania = 1,
                IdLicencia = 1,
                IdCampo = 2,
                Milimetros = 7m
            });

            var result = await _registroClimaService.GetRegistroClimasHistoricoAsync(6, 1);

            Assert.True(result.Success);
            var registro = Assert.Single(result.Data);
            Assert.Equal(1, registro.IdCampo);
        }

        [Fact]
        public async Task UpdateAsync_ConEntidadNull_DevuelveDatabaseError()
        {
            var result = await _registroClimaService.UpdateAsync(null!);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
            Assert.Equal("No se pudo actualizar el registro.", result.ErrorMessage);
        }

        [Fact]
        public async Task DeleteAsync_CuandoPreQueryLanza_YBaseFalla_DevuelveErrorControlado()
        {
            var registroRepo = new Mock<IGenericRepository<RegistroClima>>();
            registroRepo.Setup(r => r.Query()).Throws(new InvalidOperationException("boom"));
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(registroRepo.Object);
            var service = CrearServiceConUnitOfWork(uow.Object);

            var result = await service.DeleteAsync(10);

            Assert.False(result.Success);
            Assert.Equal("DATABASE_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task DeleteAsync_CuandoOriginalNullPeroBaseElimina_DevuelveSuccess()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            });
            var registroRepo = new Mock<IGenericRepository<RegistroClima>>();
            registroRepo.SetupSequence(r => r.Query())
                .Returns(DbContext.RegistrosClima.Where(r => r.Id != 10))
                .Returns(DbContext.RegistrosClima.Where(r => r.Id == 10));
            registroRepo.Setup(r => r.DeleteAsync(It.IsAny<RegistroClima>())).ReturnsAsync(true);
            var uow = new Mock<IUnitOfWork>();
            uow.Setup(u => u.Repository<RegistroClima>()).Returns(registroRepo.Object);
            uow.Setup(u => u.SaveAsync()).ReturnsAsync(1);
            var service = CrearServiceConUnitOfWork(uow.Object);

            var result = await service.DeleteAsync(10);

            Assert.True(result.Success);
        }

        [Fact]
        public async Task DeleteAsync_CuandoSaveDevuelveCero_DevuelveSaveFailed()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1
            });
            var service = CrearServiceConUnitOfWork(CrearUnitOfWorkMock(0).Object);

            var result = await service.DeleteAsync(10);

            Assert.False(result.Success);
            Assert.Equal("SAVE_FAILED", result.ErrorCode);
            DbContext.ChangeTracker.Clear();
        }

        // ============================================================
        // Validación de enum TipoClima y conflictos al actualizar
        // ============================================================

        [Fact]
        public async Task ValidateAsync_TipoClimaInvalido_DevuelveValidationError()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            var registro = new RegistroClima
            {
                Fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1),
                Milimetros = 5m,
                TipoClima = (EnumClass.TipoClima)99,
                IdCampo = 1
            };

            var result = await _registroClimaService.ValidateAsync(registro);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El tipo de clima no es válido.", result.ErrorMessage);
        }

        [Fact]
        public async Task CreateAsync_TipoClimaInvalido_NoConvierteAutomaticoNiGuarda()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 1,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fecha:yyyy-MM-dd}",
                Confirmado = false
            });

            var payload = new RegistroClima
            {
                Fecha = fecha,
                Milimetros = 8m,
                TipoClima = (EnumClass.TipoClima)99,
                IdCampo = 1
            };

            var result = await _registroClimaService.CreateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El tipo de clima no es válido.", result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(10, guardado.Id);
            Assert.Equal(5m, guardado.Milimetros);
            Assert.Equal(EnumClass.OrigenRegistroClima.Automatico, guardado.Origen);
            Assert.Equal("Open-Meteo", guardado.Fuente);
        }

        [Fact]
        public async Task UpdateAsync_TipoClimaInvalido_DevuelveValidationErrorYNoModifica()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 8m,
                TipoClima = (EnumClass.TipoClima)99,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("El tipo de clima no es válido.", result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(4m, guardado.Milimetros);
            Assert.Equal(EnumClass.TipoClima.Lluvia, guardado.TipoClima);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
        }

        [Fact]
        public async Task UpdateAsync_AFechaConManualExistente_DevuelveValidationErrorSinCambiosNiBorradosNiSync()
        {
            var fechaOriginal = TimeHelper.GetArgentinaTime().Date.AddDays(-2);
            var fechaDestino = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fechaOriginal,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 20,
                Fecha = fechaDestino,
                Milimetros = 7m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 21,
                Fecha = fechaDestino,
                Milimetros = 2m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = "openmeteo:1:destino",
                Confirmado = false
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fechaDestino,
                Mensaje = "Aviso destino",
                Leida = false
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fechaDestino,
                Milimetros = 9m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Equal("Ya existe un registro manual de lluvia para ese campo y fecha.", result.ErrorMessage);

            DbContext.ChangeTracker.Clear();
            var registros = await DbContext.RegistrosClima.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
            Assert.Equal(3, registros.Count);
            Assert.Equal(fechaOriginal, registros[0].Fecha);
            Assert.Equal(4m, registros[0].Milimetros);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, registros[0].Origen);
            Assert.Equal(5, registros[0].IdCampania);
            Assert.Equal(7m, registros[1].Milimetros);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, registros[1].Origen);
            Assert.Equal(EnumClass.OrigenRegistroClima.Automatico, registros[2].Origen);
            Assert.Equal(2m, registros[2].Milimetros);

            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.False(notificacion.Leida);
        }

        [Fact]
        public async Task UpdateAsync_ManualAFechaConAutomatico_EliminaAutomaticoYSincronizaAvisos()
        {
            var fechaOriginal = TimeHelper.GetArgentinaTime().Date.AddDays(-2);
            var fechaDestino = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fechaOriginal,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 20,
                Fecha = fechaDestino,
                Milimetros = 6m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fechaDestino:yyyy-MM-dd}",
                Confirmado = true
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fechaOriginal,
                Mensaje = "Aviso original",
                Leida = false
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 2,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fechaDestino,
                Mensaje = "Aviso destino",
                Leida = false
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fechaDestino,
                Milimetros = 9m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.True(result.Success);
            Assert.Equal(10, result.Data.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, result.Data.Origen);
            Assert.Null(result.Data.Fuente);
            Assert.Null(result.Data.ClaveExterna);
            Assert.True(result.Data.Confirmado);
            Assert.Equal(5, result.Data.IdCampania);
            Assert.Equal(fechaDestino, result.Data.Fecha);
            Assert.Equal(9m, result.Data.Milimetros);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(10, guardado.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.Equal(fechaDestino, guardado.Fecha);
            Assert.Equal(9m, guardado.Milimetros);

            var notificaciones = await DbContext.Notificaciones.AsNoTracking().ToListAsync();
            Assert.Equal(2, notificaciones.Count);
            Assert.All(notificaciones, n => Assert.True(n.Leida));
        }

        [Fact]
        public async Task UpdateAsync_CambioDeCampoMismoDiaConAutomatico_EliminaAutomaticoYSincronizaAviso()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Uno", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Dos", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 20,
                Fecha = fecha,
                Milimetros = 6m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 2,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:2:{fecha:yyyy-MM-dd}",
                Confirmado = false
            });
            await AddTestDataAsync(new Notificacion
            {
                Id = 1,
                IdLicencia = 1,
                IdUsuario = 1,
                Tipo = EnumClass.TipoNotificacion.LluviaAutomatica,
                FechaReferencia = fecha,
                Mensaje = "Aviso dia",
                Leida = false
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 8m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 2
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.IdCampo);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(10, guardado.Id);
            Assert.Equal(2, guardado.IdCampo);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.Equal(8m, guardado.Milimetros);

            var notificacion = await DbContext.Notificaciones.AsNoTracking().SingleAsync();
            Assert.True(notificacion.Leida);
        }

        [Fact]
        public async Task UpdateAsync_AutomaticoAFechaConOtroAutomatico_EliminaOtroYConvierteOriginal()
        {
            var fechaOriginal = TimeHelper.GetArgentinaTime().Date.AddDays(-2);
            var fechaDestino = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fechaOriginal,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 7,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fechaOriginal:yyyy-MM-dd}",
                Confirmado = false
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 20,
                Fecha = fechaDestino,
                Milimetros = 6m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 7,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fechaDestino:yyyy-MM-dd}",
                Confirmado = false
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fechaDestino,
                Milimetros = 8m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.True(result.Success);
            Assert.Equal(10, result.Data.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, result.Data.Origen);
            Assert.Null(result.Data.Fuente);
            Assert.Null(result.Data.ClaveExterna);
            Assert.True(result.Data.Confirmado);
            Assert.Equal(7, result.Data.IdCampania);

            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(10, guardado.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
            Assert.Equal(fechaDestino, guardado.Fecha);
            Assert.Equal(8m, guardado.Milimetros);
        }

        [Fact]
        public async Task UpdateAsync_ConVariosAutomaticosEnDestino_EliminaTodos()
        {
            var fechaOriginal = TimeHelper.GetArgentinaTime().Date.AddDays(-2);
            var fechaDestino = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fechaOriginal,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 20,
                Fecha = fechaDestino,
                Milimetros = 5m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                ClaveExterna = "openmeteo:1:a",
                Confirmado = false
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 21,
                Fecha = fechaDestino,
                Milimetros = 6m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Automatico,
                ClaveExterna = "openmeteo:1:b",
                Confirmado = false
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fechaDestino,
                Milimetros = 8m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.True(result.Success);
            DbContext.ChangeTracker.Clear();
            var guardado = await DbContext.RegistrosClima.AsNoTracking().SingleAsync();
            Assert.Equal(10, guardado.Id);
            Assert.Equal(EnumClass.OrigenRegistroClima.Manual, guardado.Origen);
        }

        [Fact]
        public async Task UpdateAsync_GranizoValido_NoBuscaConflictosDeLluvia()
        {
            var fecha = TimeHelper.GetArgentinaTime().Date.AddDays(-1);
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 4m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 20,
                Fecha = fecha,
                Milimetros = 7m,
                TipoClima = EnumClass.TipoClima.Lluvia,
                IdCampo = 1,
                IdLicencia = 1,
                IdCampania = 5,
                Origen = EnumClass.OrigenRegistroClima.Manual,
                Confirmado = true
            });

            var payload = new RegistroClima
            {
                Id = 10,
                Fecha = fecha,
                Milimetros = 0m,
                TipoClima = EnumClass.TipoClima.Granizo,
                IdCampo = 1
            };

            var result = await _registroClimaService.UpdateAsync(payload);

            Assert.True(result.Success);
            Assert.Equal(EnumClass.TipoClima.Granizo, result.Data.TipoClima);
            DbContext.ChangeTracker.Clear();
            var registros = await DbContext.RegistrosClima.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
            Assert.Equal(2, registros.Count);
            Assert.Equal(EnumClass.TipoClima.Granizo, registros[0].TipoClima);
            Assert.Equal(0m, registros[0].Milimetros);
            Assert.Equal(EnumClass.TipoClima.Lluvia, registros[1].TipoClima);
            Assert.Equal(7m, registros[1].Milimetros);
        }
    }
}
