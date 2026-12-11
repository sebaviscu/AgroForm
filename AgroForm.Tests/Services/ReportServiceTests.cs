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
        public async Task GetReporteCampoIntegralAsync_DebeRetornarNotFound_CuandoCampoNoExiste()
        {
            // Act
            var result = await _reportService.GetReporteCampoIntegralAsync(999);

            // Assert
            Assert.False(result.Success);
            Assert.Equal("NOT_FOUND", result.ErrorCode);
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
