using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ReportServiceTests : ServiceTestBase
    {
        private readonly IReportService _reportService;

        public ReportServiceTests()
        {
            _reportService = GetService<IReportService>();
        }

        [Fact]
        public async Task GetComparativaCamposAsync_DebeRetornarResultados_CuandoExistenDatos()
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
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña 2024/25",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var cultivo = new Cultivo
            {
                Id = 1,
                Nombre = "Maíz",
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var lote = new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 50,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);
            await AddTestDataAsync(campania);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(lote);

            var ciclo = new CicloCultivo
            {
                Id = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCampania = 1,
                IdLicencia = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = TimeHelper.GetArgentinaTime().AddDays(-60),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(ciclo);

            var siembra = new Siembra
            {
                Id = 1,
                IdCicloCultivo = 1,
                IdCultivo = 1,
                IdLote = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime().AddDays(-60),
                Superficie = 50,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(siembra);

            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.NotEmpty(result.Data);
            Assert.Contains(result.Data, r => r.IdLote == 1);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_DebeRetornarVacio_CuandoNoHayDatos()
        {
            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_DebeFiltrarPorCampania_CuandoSeEspecifica()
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
            var campania1 = new Campania
            {
                Id = 1,
                Nombre = "Campaña 2024/25",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campania2 = new Campania
            {
                Id = 2,
                Nombre = "Campaña 2023/24",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var cultivo = new Cultivo
            {
                Id = 1,
                Nombre = "Maíz",
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var lote1 = new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 50,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var lote2 = new Lote
            {
                Id = 2,
                Nombre = "Lote 2",
                IdLicencia = 1,
                IdCampania = 2,
                IdCampo = 1,
                SuperficieHectareas = 30,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);
            await AddTestDataAsync(campania1);
            await AddTestDataAsync(campania2);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(lote1);
            await AddTestDataAsync(lote2);

            // Act
            var result = await _reportService.GetComparativaCamposAsync(idCampania: 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Single(result.Data);
            Assert.Equal(1, result.Data[0].IdLote);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_DebeRetornarReporte_CuandoCampoExiste()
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
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña 2024/25",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var cultivo = new Cultivo
            {
                Id = 1,
                Nombre = "Maíz",
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var lote = new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 50,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo);
            await AddTestDataAsync(campania);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(lote);

            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.NotNull(result.Data.ResumenEjecutivo);
            Assert.NotNull(result.Data.Timeline);
            Assert.NotNull(result.Data.EvolucionCultivo);
            Assert.NotNull(result.Data.AnalisisClimatico);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_IncluyeLluviaAutomaticaSinCampaniaYGranizo()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = hoy,
                Milimetros = 12.4m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{hoy:yyyy-MM-dd}",
                Confirmado = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = hoy,
                Milimetros = 0m,
                TipoClima = TipoClima.Granizo,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                Observaciones = "Granizo confirmado desde aviso de lluvia automática",
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Hoy", result.Data.ResumenEjecutivo.UltimaLluvia);
            Assert.NotNull(result.Data.AnalisisClimatico);
            Assert.Equal(12.4m, result.Data.AnalisisClimatico.LluviaAcumulada);
            Assert.Equal(1, result.Data.AnalisisClimatico.CantidadHeladas);
            Assert.Contains(
                result.Data.AnalisisClimatico.Registros,
                r => r.TipoClima == "Lluvia" && r.Precipitacion == 12.4m);
            Assert.Contains(
                result.Data.AnalisisClimatico.Registros,
                r => r.TipoClima == "Granizo");
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CampaniaHistorica_IncluyeAutomaticaSinCampaniaEnRangoEIgnoraLluviasPosteriores()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var fechaInicio = hoy.AddMonths(-6);
            var fechaFin = hoy.AddDays(-30);

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Histórica",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Lluvia manual dentro de la campaña
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Fecha = fechaFin.AddDays(-20),
                Milimetros = 10m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Lluvia automática sin campaña dentro del rango (última lluvia de la campaña)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = fechaFin.AddDays(-10),
                Milimetros = 15m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{fechaFin.AddDays(-10):yyyy-MM-dd}",
                Confirmado = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Lluvia anterior al inicio de la campaña (debe ignorarse)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 3,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = fechaInicio.AddDays(-5),
                Milimetros = 100m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Automatico,
                Confirmado = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Lluvia posterior al cierre (antes producía "Hoy" y días negativos)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 4,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = hoy,
                Milimetros = 50m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{hoy:yyyy-MM-dd}",
                Confirmado = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Hace 10 días (15mm)", result.Data.ResumenEjecutivo.UltimaLluvia);

            var clima = result.Data.AnalisisClimatico;
            Assert.NotNull(clima);
            Assert.True(clima.EsHistorico);
            Assert.Equal(25m, clima.LluviaAcumulada);
            Assert.Equal(25m, clima.LluviaTotalCampania);
            Assert.Equal(10, clima.DiasSinLluvia);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CampaniaHistoricaSinLluviaEnRango_MuestraSinRegistrosYDias999()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var fechaInicio = hoy.AddMonths(-6);
            var fechaFin = hoy.AddDays(-30);

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Histórica",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Única lluvia: posterior al cierre y automática sin campaña (fuera del rango)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = hoy,
                Milimetros = 50m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Automatico,
                Fuente = "Open-Meteo",
                ClaveExterna = $"openmeteo:1:{hoy:yyyy-MM-dd}",
                Confirmado = false,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Sin registros", result.Data.ResumenEjecutivo.UltimaLluvia);

            var clima = result.Data.AnalisisClimatico;
            Assert.NotNull(clima);
            Assert.True(clima.EsHistorico);
            Assert.Equal(0m, clima.LluviaAcumulada);
            Assert.Equal(0m, clima.LluviaTotalCampania);
            Assert.Equal(999, clima.DiasSinLluvia);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CampaniaActiva_UltimaLluviaHoy()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Activa",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = hoy.AddMonths(-3),
                FechaFin = null,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Fecha = hoy,
                Milimetros = 8m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Hoy", result.Data.ResumenEjecutivo.UltimaLluvia);
            Assert.False(result.Data.AnalisisClimatico.EsHistorico);
            Assert.Equal(8m, result.Data.AnalisisClimatico.LluviaAcumulada);
            Assert.Equal(0, result.Data.AnalisisClimatico.DiasSinLluvia);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CampaniaHistorica_UltimaLluviaMismoDiaFechaFin_MuestraHoy()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var fechaInicio = hoy.AddMonths(-6);
            var fechaFin = hoy.AddDays(-30);

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Histórica",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Fecha = fechaFin,
                Milimetros = 10m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal("Hoy", result.Data.ResumenEjecutivo.UltimaLluvia);
            Assert.True(result.Data.AnalisisClimatico.EsHistorico);
            Assert.Equal(10m, result.Data.AnalisisClimatico.LluviaAcumulada);
            Assert.Equal(0, result.Data.AnalisisClimatico.DiasSinLluvia);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CampaniaHistorica_GranizoDentroYFueraDeRango()
        {
            // Arrange
            var hoy = TimeHelper.GetArgentinaTime().Date;
            var fechaInicio = hoy.AddMonths(-6);
            var fechaFin = hoy.AddDays(-30);

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña Histórica",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Lluvia dentro de campaña (no es granizo)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 1,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Fecha = fechaFin.AddDays(-10),
                Milimetros = 5m,
                TipoClima = TipoClima.Lluvia,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Granizo dentro de campaña (debe contarse)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 2,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = 1,
                Fecha = fechaFin.AddDays(-5),
                Milimetros = 0m,
                TipoClima = TipoClima.Granizo,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Granizo antes del inicio de campaña (no debe contarse)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 3,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = fechaInicio.AddDays(-1),
                Milimetros = 0m,
                TipoClima = TipoClima.Granizo,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Granizo después del cierre de campaña (no debe contarse)
            await AddTestDataAsync(new RegistroClima
            {
                Id = 4,
                IdLicencia = 1,
                IdCampo = 1,
                IdCampania = null,
                Fecha = fechaFin.AddDays(1),
                Milimetros = 0m,
                TipoClima = TipoClima.Granizo,
                Origen = OrigenRegistroClima.Manual,
                Confirmado = true,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });

            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(5m, result.Data.AnalisisClimatico.LluviaAcumulada);
            Assert.Equal(1, result.Data.AnalisisClimatico.CantidadHeladas);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_DebeRetornarNotFound_CuandoCampoNoExiste()
        {
            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CampoDeOtraLicencia_DevuelveNotFoundSinDatos()
        {
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Ajeno",
                IdLicencia = 2
            });

            var result = await _reportService.GetReporteCampoIntegralAsync(1);

            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
            Assert.Null(result.Data);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_ExcluyeLotesDeOtraLicencia()
        {
            await AddTestDataAsync(new Campania { Id = 2, Nombre = "Campaña Ajena", IdLicencia = 2 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Ajeno", IdLicencia = 2 });
            await AddTestDataAsync(new Lote
            {
                Id = 2,
                Nombre = "Lote Ajeno",
                IdLicencia = 2,
                IdCampania = 2,
                IdCampo = 2,
                SuperficieHectareas = 10m
            });

            var result = await _reportService.GetComparativaCamposAsync(idCampania: 2);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Empty(result.Data!);
        }

        [Fact]
        public async Task GetComparativaCamposIntegralAsync_CampoDeOtraLicencia_NoSeExpone()
        {
            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Propio", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Ajeno", IdLicencia = 2 });

            var principalAjeno = await _reportService.GetComparativaCamposIntegralAsync(2, null);
            Assert.False(principalAjeno.Success);
            Assert.Equal("NOT_FOUND", principalAjeno.ErrorCode);

            var comparativa = await _reportService.GetComparativaCamposIntegralAsync(1, 2);
            Assert.True(comparativa.Success, comparativa.ErrorMessage);
            Assert.NotNull(comparativa.Data!.CampoPrincipal);
            Assert.Equal(1, comparativa.Data.CampoPrincipal!.IdCampo);
            Assert.Null(comparativa.Data.CampoSecundario);
        }

        [Fact]
        public async Task GetComparativaCamposIntegralAsync_DebeRetornarComparativa_CuandoCamposExisten()
        {
            // Arrange
            var campo1 = new Campo
            {
                Id = 1,
                Nombre = "Campo Principal",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campo2 = new Campo
            {
                Id = 2,
                Nombre = "Campo Secundario",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var campania = new Campania
            {
                Id = 1,
                Nombre = "Campaña 2024/25",
                IdLicencia = 1,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var cultivo = new Cultivo
            {
                Id = 1,
                Nombre = "Maíz",
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var lote1 = new Lote
            {
                Id = 1,
                Nombre = "Lote 1",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 50,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            var lote2 = new Lote
            {
                Id = 2,
                Nombre = "Lote 2",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 2,
                SuperficieHectareas = 30,
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            };
            await AddTestDataAsync(campo1);
            await AddTestDataAsync(campo2);
            await AddTestDataAsync(campania);
            await AddTestDataAsync(cultivo);
            await AddTestDataAsync(lote1);
            await AddTestDataAsync(lote2);

            // Act
            var result = await _reportService.GetComparativaCamposIntegralAsync(1, 2);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.NotNull(result.Data.CampoPrincipal);
            Assert.NotNull(result.Data.CampoSecundario);
            Assert.Equal("Campo Principal", result.Data.CampoPrincipal.Nombre);
            Assert.Equal("Campo Secundario", result.Data.CampoSecundario!.Nombre);
        }

        [Fact]
        public async Task GetComparativaCamposIntegralAsync_DebeRetornarNotFound_CuandoCampoPrincipalNoExiste()
        {
            // Act
            var result = await _reportService.GetComparativaCamposIntegralAsync(999, null);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
        }

        [Fact]
        public async Task GetAplicacionesAsync_SinDatos_DebeRetornarReporteVacio()
        {
            var result = await _reportService.GetAplicacionesAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_SinDatos_DebeRetornarReporteVacio()
        {
            var result = await _reportService.GetRendimientoCosechaAsync();

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
        }

        [Fact]
        public async Task GetAplicacionesAsync_ExcluyeAplicacionesDeOtraLicencia()
        {
            await SeedReporteBaseAsync();
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 1,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 3,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                CostoARS = 999m
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 1,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 4,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                CostoARS = 999m
            });

            var result = await _reportService.GetAplicacionesAsync(idCampania: 1);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.Kpis.TotalAplicaciones);
            Assert.Empty(result.Data.DatosAplicaciones);
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_ExcluyeCosechasDeOtraLicencia()
        {
            await SeedReporteBaseAsync();
            await AddTestDataAsync(new Cosecha
            {
                Id = 1,
                IdLicencia = 2,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 7,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Rendimiento = 99m,
                SuperficieCosechada = 100m
            });

            var result = await _reportService.GetRendimientoCosechaAsync(idCampania: 1);

            Assert.True(result.Success);
            Assert.Equal(0, result.Data!.Kpis.TotalLotes);
            Assert.Empty(result.Data.DatosLotes);
        }

        [Fact]
        public async Task GetRendimientoCosechaAsync_ConDatos_DebeCalcularKpis()
        {
            await SeedReporteBaseAsync();
            await AddTestDataAsync(new Cosecha
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 1,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Rendimiento = 5m,
                SuperficieCosechada = 10m,
                HumedadGrano = 14m,
                Costo = 1000m,
                CostoARS = 1000m
            });

            var result = await _reportService.GetRendimientoCosechaAsync(idCampania: 1);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(5m, result.Data.Kpis.RendimientoPromedioTonHa);
            Assert.Equal(50m, result.Data.Kpis.ProduccionTotalTon);
            Assert.Equal(10m, result.Data.Kpis.SuperficieTotalCosechadaHa);
            Assert.Single(result.Data.DatosLotes);
            Assert.Single(result.Data.RankingLotes);
        }

        [Fact]
        public async Task GetAplicacionesAsync_ConDatos_DebeCalcularKpis()
        {
            await SeedReporteBaseAsync();
            await AddTestDataAsync(new Catalogo
            {
                Id = 1,
                Nombre = "Glifosato",
                Tipo = TipoCatalogoEnum.ProductoAgroquimico,
                Activo = true
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 3,
                IdProductoAgroquimico = 1,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Volumen = 2m,
                Dosis = 1m,
                CostoARS = 100m,
                Costo = 100m
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCicloCultivo = 1,
                IdTipoActividad = 4,
                IdMoneda = 1,
                Fecha = TimeHelper.GetArgentinaTime(),
                Cantidad = 5m,
                Dosis = 5m,
                CostoARS = 200m,
                Costo = 200m
            });

            var result = await _reportService.GetAplicacionesAsync(idCampania: 1);

            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.Equal(2, result.Data.Kpis.TotalAplicaciones);
            Assert.Equal(1, result.Data.Kpis.TotalPulverizaciones);
            Assert.Equal(1, result.Data.Kpis.TotalFertilizaciones);
            Assert.Equal(20m, result.Data.Kpis.TotalLitrosAplicados);
            Assert.Equal(50m, result.Data.Kpis.TotalKgAplicados);
            Assert.Equal(2, result.Data.DatosAplicaciones.Count);
        }

        private async Task SeedReporteBaseAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campaña 2025/26",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6)
            });
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Lote
            {
                Id = 1,
                Nombre = "Lote Test",
                IdLicencia = 1,
                IdCampania = 1,
                IdCampo = 1,
                SuperficieHectareas = 10m
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                IdLicencia = 1
            });
            await AddTestDataAsync(new Moneda
            {
                Id = 1,
                Nombre = "Peso Argentino",
                Codigo = "ARS"
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = 1,
                IdLicencia = 1,
                IdCampania = 1,
                IdLote = 1,
                IdCultivo = 1,
                Epoca = EpocaSiembra.primera,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-3)
            });
        }
    }
}
