using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Configuracion;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ActividadServiceTests : ServiceTestBase
    {
        private ActividadService _actividadService;

        public ActividadServiceTests()
        {
            _actividadService = (ActividadService)GetService<IActividadService>();
        }

        [Fact]
        public async Task GetLaboresByAsyncLegacy_DebeRetornarListaVacia_CuandoNoHayActividades()
        {
            // Act
            var result = await _actividadService.GetLaboresByAsyncLegacy();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetLaboresByAsyncLegacy_DebeRetornarSiembras_CuandoExistenSiembras()
        {
            // Arrange
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, Campo = campo };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            var siembra = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            await AddTestDataAsync(siembra);

            // Act
            var result = await _actividadService.GetLaboresByAsyncLegacy();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data);
            
            var labor = result.Data.First();
            Assert.Equal("Siembra", labor.TipoActividad);
            Assert.Contains("Soja", labor.Detalle);
            Assert.Equal("Lote Test", labor.Lote);
            Assert.Equal("Campo Test", labor.Campo);
        }

        [Fact]
        public async Task SaveActividadAsync_DebeGuardarSiembra_CuandoDatosSonValidos()
        {
            // Arrange
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, Campo = campo, IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            var siembra = new Siembra
            {
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            var actividades = new List<ILabor> { siembra };

            // Act
            var result = await _actividadService.SaveActividadAsync(actividades);

            // Assert
            Assert.True(result.Success);
            Assert.True(result.Data);

            // Verificar que se guardó en la base de datos
            var siembrasGuardadas = await DbContext.Set<Siembra>().ToListAsync();
            Assert.Single(siembrasGuardadas);
            Assert.Equal(100, siembrasGuardadas.First().Superficie);
        }

        [Fact]
        public async Task GetSiembrasAsync_DebeRetornarListaSiembras_CuandoExistenSiembras()
        {
            // Arrange
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(cultivo);

            var siembra = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                IdLicencia = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Cultivo = cultivo,
                Campania = campania,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            await AddTestDataAsync(siembra);

            // Act
            var result = await _actividadService.GetSiembrasAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data);
            Assert.Equal("Soja", result.Data.First().Cultivo.Nombre);
        }

        [Fact]
        public async Task GetLaboresByAsyncLegacy_DebeFiltrarPorCampania_CuandoSeEspecificaIdCampania()
        {
            // Arrange
            var campania1 = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campania2 = new Campania { Id = 2, Nombre = "Campaña 2025", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, Campo = campo };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania1);
            await AddTestDataAsync(campania2);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            var siembraCampania1 = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Cultivo = cultivo,
                Campania = campania1,
                Lote = lote,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            var siembraCampania2 = new Siembra
            {
                Id = 2,
                IdCampania = 2,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 200,
                Cultivo = cultivo,
                Campania = campania2,
                Lote = lote,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            await AddTestDataAsync(siembraCampania1);
            await AddTestDataAsync(siembraCampania2);

            // Act
            var result = await _actividadService.GetLaboresByAsyncLegacy(idCampania: 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data);
            Assert.Equal("Campaña 2024", result.Data.First().Campania);
        }

        [Fact]
        public async Task GetLaboresByAsyncLegacy_DebeFiltrarPorLote_CuandoSeEspecificaIdLote()
        {
            // Arrange
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote1 = new Lote { Id = 1, Nombre = "Lote 1", IdCampo = 1, Campo = campo };
            var lote2 = new Lote { Id = 2, Nombre = "Lote 2", IdCampo = 1, Campo = campo };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote1);
            await AddTestDataAsync(lote2);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            var siembraLote1 = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote1,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            var siembraLote2 = new Siembra
            {
                Id = 2,
                IdCampania = 1,
                IdLote = 2,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 200,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote2,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            await AddTestDataAsync(siembraLote1);
            await AddTestDataAsync(siembraLote2);

            // Act
            var result = await _actividadService.GetLaboresByAsyncLegacy(idLote: 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data);
            Assert.Equal("Lote 1", result.Data.First().Lote);
        }

        [Fact]
        public async Task GetLaboresByAsyncLegacy_DebeFiltrarPorMultiplesLotes_CuandoSeEspecificanIdsLotes()
        {
            // Arrange
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote1 = new Lote { Id = 1, Nombre = "Lote 1", IdCampo = 1, Campo = campo };
            var lote2 = new Lote { Id = 2, Nombre = "Lote 2", IdCampo = 1, Campo = campo };
            var lote3 = new Lote { Id = 3, Nombre = "Lote 3", IdCampo = 1, Campo = campo };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote1);
            await AddTestDataAsync(lote2);
            await AddTestDataAsync(lote3);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            var siembra1 = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote1,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            var siembra2 = new Siembra
            {
                Id = 2,
                IdCampania = 1,
                IdLote = 2,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 200,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote2,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            var siembra3 = new Siembra
            {
                Id = 3,
                IdCampania = 1,
                IdLote = 3,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 300,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote3,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            await AddTestDataAsync(siembra1);
            await AddTestDataAsync(siembra2);
            await AddTestDataAsync(siembra3);

            // Act
            var result = await _actividadService.GetLaboresByAsyncLegacy(idsLotes: new List<int> { 1, 3 });

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Count);
            Assert.Contains(result.Data, l => l.Lote == "Lote 1");
            Assert.Contains(result.Data, l => l.Lote == "Lote 3");
        }

        [Fact]
        public async Task UpdateActividadAsync_DebeActualizarActividad_CuandoExiste()
        {
            // Arrange
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, Campo = campo, IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            var siembra = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };
            await AddTestDataAsync(siembra);

            var siembraActualizada = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 150, // Valor actualizado
                Densidad = 90, // Valor actualizado
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };

            // Act
            var result = await _actividadService.UpdateActividadAsync(siembraActualizada);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            var siembraResult = result.Data as Siembra;
            Assert.NotNull(siembraResult);
            Assert.Equal(150, siembraResult.Superficie);
            Assert.Equal(90, siembraResult.Densidad);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public async Task UpdateActividadAsync_SiembraSinCicloPositivo_PreservaCicloOriginal(int idCicloEntrante)
        {
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra" };
            var ciclo = new CicloCultivo
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1
            };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);
            await AddTestDataAsync(ciclo);
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 100,
                IdLicencia = 1
            });

            var cambios = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = idCicloEntrante,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 150
            };

            var result = await _actividadService.UpdateActividadAsync(cambios);

            Assert.True(result.Success, result.ErrorMessage);
            var actualizada = Assert.IsType<Siembra>(result.Data);
            Assert.Equal(10, actualizada.IdCicloCultivo);
            Assert.Equal(150, actualizada.Superficie);
            DbContext.ChangeTracker.Clear();
            var persistida = await DbContext.Siembras.AsNoTracking().SingleAsync(s => s.Id == 1);
            Assert.Equal(10, persistida.IdCicloCultivo);
        }

        [Fact]
        public async Task UpdateActividadAsync_SiembraConCicloPositivoValido_ActualizaCiclo()
        {
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra" };
            var ciclo10 = new CicloCultivo
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1
            };
            var ciclo20 = new CicloCultivo
            {
                Id = 20,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1
            };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);
            await AddTestDataAsync(ciclo10);
            await AddTestDataAsync(ciclo20);
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 100,
                IdLicencia = 1
            });

            var cambios = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 20,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 100
            };

            var result = await _actividadService.UpdateActividadAsync(cambios);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(20, Assert.IsType<Siembra>(result.Data).IdCicloCultivo);
        }

        [Fact]
        public async Task UpdateActividadAsync_SiembraConCicloPositivoAjeno_DevuelveValidationError()
        {
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra" };
            var cicloPropio = new CicloCultivo
            {
                Id = 10,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1
            };
            var cicloAjeno = new CicloCultivo
            {
                Id = 99,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1
            };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);
            await AddTestDataAsync(cicloPropio);
            await AddTestDataAsync(cicloAjeno);
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 10,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 100,
                IdLicencia = 1
            });

            var cambios = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 99,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 100
            };

            var result = await _actividadService.UpdateActividadAsync(cambios);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
            Assert.Contains("ciclo de cultivo", result.ErrorMessage);
            DbContext.ChangeTracker.Clear();
            var persistida = await DbContext.Siembras.AsNoTracking().SingleAsync(s => s.Id == 1);
            Assert.Equal(10, persistida.IdCicloCultivo);
        }

        [Fact]
        public async Task DeteleActividadAsync_DebeEliminarActividad_CuandoExiste()
        {
            // Arrange
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, Campo = campo };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            var siembra = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Cultivo = cultivo,
                Campania = campania,
                Lote = lote,
                TipoActividad = tipoActividad,
                RegistrationUser = TestUserAuth.UserName,
                RegistrationDate = TimeHelper.GetArgentinaTime()
            };
            await AddTestDataAsync(siembra);

            // Act
            await _actividadService.DeteleActividadAsync(1, TipoActividadEnum.Siembra);

            // Assert
            var siembrasRestantes = await DbContext.Set<Siembra>().ToListAsync();
            Assert.Empty(siembrasRestantes);
        }

        [Fact]
        public async Task SaveActividadAsync_ConLoteDeOtraLicencia_DevuelveValidationError()
        {
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var loteAjeno = new Lote { Id = 2, Nombre = "Lote ajeno", IdCampo = 1, IdLicencia = 2 };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(loteAjeno);
            await AddTestDataAsync(tipoActividad);

            var siembra = new Siembra
            {
                IdCampania = 1,
                IdLote = 2,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80
            };

            var result = await _actividadService.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SaveActividadAsync_ConCicloDeOtraLicencia_DevuelveValidationError()
        {
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };
            var cicloAjeno = new CicloCultivo
            {
                Id = 2,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1
            };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);
            await AddTestDataAsync(cicloAjeno);

            var siembra = new Siembra
            {
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 2,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80
            };

            var result = await _actividadService.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SaveActividadAsync_ConCampaniaDeOtraLicencia_DevuelveValidationError()
        {
            var campaniaAjena = new Campania { Id = 2, Nombre = "Campaña ajena", IdLicencia = 2 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdLicencia = 1 };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seeding", ColorIcono = "green" };

            await AddTestDataAsync(campaniaAjena);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(tipoActividad);

            var siembra = new Siembra
            {
                IdCampania = 2,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80
            };

            var result = await _actividadService.SaveActividadAsync(new List<ILabor> { siembra });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task SaveActividadAsync_RiegoConCatalogoDeOtraLicencia_DevuelveValidationError()
        {
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdLicencia = 1 };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Riego", Icono = "water", ColorIcono = "blue" };
            var metodoAjeno = new Catalogo
            {
                Id = 2,
                Tipo = EnumClass.TipoCatalogoEnum.MetodoRiego,
                Nombre = "Método ajeno",
                IdLicencia = 2
            };

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(tipoActividad);
            await AddTestDataAsync(metodoAjeno);

            var riego = new Riego
            {
                IdCampania = 1,
                IdLote = 1,
                IdTipoActividad = (int)TipoActividadEnum.Riego,
                IdMetodoRiego = 2,
                Fecha = TimeHelper.GetArgentinaTime()
            };

            var result = await _actividadService.SaveActividadAsync(new List<ILabor> { riego });

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateActividadAsync_ConLoteDeOtraLicencia_DevuelveValidationError()
        {
            var loteAjeno = new Lote { Id = 2, Nombre = "Lote ajeno", IdCampo = 1, IdLicencia = 2 };
            var lotePropio = new Lote { Id = 1, Nombre = "Lote propio", IdCampo = 1, IdLicencia = 1 };
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            await AddTestDataAsync(loteAjeno);
            await AddTestDataAsync(lotePropio);
            await AddTestDataAsync(campania);
            await AddTestDataAsync(cultivo);

            var existente = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80
            };
            await AddTestDataAsync(existente);

            var siembra = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 2,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80
            };

            var result = await _actividadService.UpdateActividadAsync(siembra);

            Assert.False(result.Success);
            Assert.Equal("VALIDATION_ERROR", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateActividadAsync_DeOtraLicencia_DevuelveNotFoundYNoModifica()
        {
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Labor ajena",
                RegistrationUser = "otro"
            });

            var payload = new Siembra
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Observacion = "Labor hackeada"
            };

            var result = await _actividadService.UpdateActividadAsync(payload);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            using (TenantAccessor.BeginSystemScope("verificar labor ajena"))
            {
                var guardada = await DbContext.Siembras.AsNoTracking().SingleAsync(s => s.Id == 1);
                Assert.Equal("Labor ajena", guardada.Observacion);
                Assert.Equal(2, guardada.IdLicencia);
            }
        }

        [Fact]
        public async Task GetLaboresByAsync_DeOtraLicencia_DevuelveNull()
        {
            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime()
            });

            var resultado = await _actividadService.GetLaboresByAsync(1, TipoActividadEnum.Siembra);

            Assert.Null(resultado);
        }

        [Fact]
        public async Task GetLaboresByAsyncLegacy_NoIncluyeLaboresDeOtraLicencia()
        {
            var campaniaPropia = new Campania { Id = 1, Nombre = "Campaña Propia", IdLicencia = 1 };
            var campoPropio = new Campo { Id = 1, Nombre = "Campo Propio", IdLicencia = 1 };
            var lotePropio = new Lote { Id = 1, Nombre = "Lote Propio", IdCampo = 1, Campo = campoPropio, IdLicencia = 1 };
            var campaniaAjena = new Campania { Id = 2, Nombre = "Campaña Ajena", IdLicencia = 2 };
            var campoAjeno = new Campo { Id = 2, Nombre = "Campo Ajeno", IdLicencia = 2 };
            var loteAjeno = new Lote { Id = 2, Nombre = "Lote Ajeno", IdCampo = 2, Campo = campoAjeno, IdLicencia = 2 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var tipoActividad = new TipoActividad { Id = 1, Nombre = "Siembra", Icono = "seed", ColorIcono = "#0f0" };

            await AddTestDataAsync(campaniaPropia);
            await AddTestDataAsync(campoPropio);
            await AddTestDataAsync(lotePropio);
            await AddTestDataAsync(campaniaAjena);
            await AddTestDataAsync(campoAjeno);
            await AddTestDataAsync(loteAjeno);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(tipoActividad);

            await AddTestDataAsync(new Siembra
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 10,
                Cultivo = cultivo,
                Campania = campaniaPropia,
                Lote = lotePropio,
                TipoActividad = tipoActividad,
                RegistrationUser = "testuser",
                RegistrationDate = TimeHelper.GetArgentinaTime()
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 2,
                IdLicencia = 2,
                IdCampania = 2,
                IdLote = 2,
                IdCultivo = 1,
                IdTipoActividad = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Superficie = 99,
                Cultivo = cultivo,
                Campania = campaniaAjena,
                Lote = loteAjeno,
                TipoActividad = tipoActividad,
                RegistrationUser = "otro",
                RegistrationDate = TimeHelper.GetArgentinaTime()
            });

            var result = await _actividadService.GetLaboresByAsyncLegacy();

            Assert.True(result.Success);
            var labor = Assert.Single(result.Data);
            Assert.Equal("Lote Propio", labor.Lote);
        }

        [Fact]
        public async Task UpdateActividadAsync_ConIdInexistente_DevuelveNotFound()
        {
            var siembra = new Siembra
            {
                Id = 999,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = DateTime.Now,
                Superficie = 100,
                Densidad = 80
            };

            var result = await _actividadService.UpdateActividadAsync(siembra);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task UpdateActividadAsync_PreservaAuditoriaLicenciaYCampania()
        {
            var campania = new Campania { Id = 1, Nombre = "Campaña 2024", IdLicencia = 1 };
            var campo = new Campo { Id = 1, Nombre = "Campo Test", IdLicencia = 1 };
            var lote = new Lote { Id = 1, Nombre = "Lote Test", IdCampo = 1, IdLicencia = 1 };
            var cultivo = new Cultivo { Id = 1, Nombre = "Soja" };
            var fechaOriginal = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);

            await AddTestDataAsync(campania);
            await AddTestDataAsync(campo);
            await AddTestDataAsync(lote);
            await AddTestDataAsync(cultivo);

            var existente = new Siembra
            {
                Id = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = fechaOriginal,
                Superficie = 100,
                Densidad = 80,
                IdLicencia = 1,
                RegistrationDate = fechaOriginal,
                RegistrationUser = "usuario-original"
            };
            await AddTestDataAsync(existente);

            var cambios = new Siembra
            {
                Id = 1,
                IdCampania = 2,
                IdLote = 1,
                IdCultivo = 1,
                IdTipoActividad = (int)TipoActividadEnum.Siembra,
                Fecha = DateTime.Now,
                Superficie = 150,
                Densidad = 90,
                IdLicencia = 2,
                RegistrationDate = DateTime.Now,
                RegistrationUser = "atacante"
            };

            var result = await _actividadService.UpdateActividadAsync(cambios);

            Assert.True(result.Success);
            var actualizada = Assert.IsType<Siembra>(result.Data);
            Assert.Equal(150, actualizada.Superficie);
            Assert.Equal(90, actualizada.Densidad);
            Assert.Equal(1, actualizada.IdCampania);
            Assert.Equal(1, actualizada.IdLicencia);
            Assert.Equal(fechaOriginal, actualizada.RegistrationDate);
            Assert.Equal("usuario-original", actualizada.RegistrationUser);
        }

        [Fact]
        public async Task UpdateAsync_NoMueveElGastoACampaniaActiva()
        {
            var gasto = new Gasto
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 2,
                TipoGasto = EnumClass.TipoGastoEnum.Otros,
                Observacion = "Histórico",
                Costo = 100,
                Fecha = DateOnly.FromDateTime(DateTime.Now)
            };
            await AddTestDataAsync(gasto);

            var actualizado = new Gasto
            {
                Id = 1,
                IdCampania = 1,
                Observacion = "Editado",
                Costo = 150
            };

            var gastoService = GetService<IGastoService>();
            var result = await gastoService.UpdateAsync(actualizado);

            Assert.True(result.Success);
            Assert.Equal(2, result.Data.IdCampania);
            Assert.Equal("Editado", result.Data.Observacion);
        }

        [Fact]
        public async Task GetAcopiosAsync_DebeRetornarSoloLaCampaniaActiva()
        {
            // Arrange
            await AddTestDataAsync(new Campania { Id = 1, Nombre = "Campaña 1", IdLicencia = 1 });
            await AddTestDataAsync(new Campania { Id = 2, Nombre = "Campaña 2", IdLicencia = 1 });
            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja" });
            await AddTestDataAsync(new Moneda { Id = 1, Nombre = "Peso", Codigo = "ARS" });
            await AddTestDataAsync(new TipoActividad { Id = 1, Nombre = "Acopio" });

            await AddTestDataAsync(new Acopio
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdCultivo = 1,
                IdLote = 1,
                IdTipoActividad = 1,
                IdMoneda = 1,
                IdCicloCultivo = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                CantidadActualTn = 100,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Acopio
            {
                Id = 2,
                IdLicencia = 1,
                IdCampania = 2,
                IdCultivo = 1,
                IdLote = 1,
                IdTipoActividad = 1,
                IdMoneda = 1,
                IdCicloCultivo = 2,
                Fecha = TimeHelper.GetArgentinaTime(),
                CantidadActualTn = 200,
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _actividadService.GetAcopiosAsync();

            // Assert
            Assert.True(result.Success);
            Assert.Single(result.Data);
            Assert.Equal(1, result.Data[0].Id);
            Assert.Equal("Soja", result.Data[0].Cultivo.Nombre);
        }
    }
}
