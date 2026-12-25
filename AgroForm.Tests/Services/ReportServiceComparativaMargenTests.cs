using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ReportServiceComparativaMargenTests : ServiceTestBase
    {
        private readonly IReportService _reportService;

        public ReportServiceComparativaMargenTests()
        {
            _reportService = GetService<IReportService>();
        }

        private async Task SembrarBaseAsync()
        {
            var ahora = TimeHelper.GetArgentinaTime();

            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo 1",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 2,
                Nombre = "Campo 2",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campo
            {
                Id = 3,
                Nombre = "Campo Ajeno",
                IdLicencia = 2,
                RegistrationDate = ahora,
                RegistrationUser = "otro"
            });

            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campania 2025/26",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora,
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campania 2024/25",
                EstadosCampania = EstadosCamapaña.Finalizada,
                FechaInicio = ahora.AddYears(-1),
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            await AddTestDataAsync(new Cultivo
            {
                Id = 1,
                Nombre = "Soja",
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cultivo
            {
                Id = 2,
                Nombre = "Maiz",
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private async Task AgregarLoteAsync(
            int idLote,
            int idCampo,
            int idCampania,
            int idCiclo,
            int idCultivo,
            int idSiembra,
            int? idCosecha,
            decimal? superficieLote,
            decimal? rendimiento,
            decimal? superficieSiembra = null,
            decimal? costoSiembraArs = 0m,
            decimal? costoSiembraUsd = 0m,
            decimal? costoCosechaArs = 0m,
            decimal? costoCosechaUsd = 0m,
            bool crearSiembra = true,
            int idLicencia = 1)
        {
            var ahora = TimeHelper.GetArgentinaTime();

            await AddTestDataAsync(new Lote
            {
                Id = idLote,
                Nombre = $"Lote {idLote}",
                IdCampo = idCampo,
                IdCampania = idCampania,
                IdLicencia = idLicencia,
                SuperficieHectareas = superficieLote,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new CicloCultivo
            {
                Id = idCiclo,
                IdLote = idLote,
                IdCultivo = idCultivo,
                IdCampania = idCampania,
                IdLicencia = idLicencia,
                FechaInicio = ahora.AddDays(-90),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });

            if (crearSiembra)
            {
                await AddTestDataAsync(new Siembra
                {
                    Id = idSiembra,
                    IdCicloCultivo = idCiclo,
                    IdCultivo = idCultivo,
                    IdLote = idLote,
                    IdCampania = idCampania,
                    IdLicencia = idLicencia,
                    IdTipoActividad = (int)TipoActividadEnum.Siembra,
                    IdMoneda = (int)Monedas.Peso,
                    Fecha = ahora.AddDays(-90),
                    Superficie = superficieSiembra,
                    CostoARS = costoSiembraArs,
                    CostoUSD = costoSiembraUsd,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
            }

            if (idCosecha.HasValue)
            {
                await AddTestDataAsync(new Cosecha
                {
                    Id = idCosecha.Value,
                    IdCicloCultivo = idCiclo,
                    IdCultivo = idCultivo,
                    IdLote = idLote,
                    IdCampania = idCampania,
                    IdLicencia = idLicencia,
                    IdTipoActividad = (int)TipoActividadEnum.Cosecha,
                    IdMoneda = (int)Monedas.Peso,
                    Fecha = ahora.AddDays(-1),
                    Rendimiento = rendimiento,
                    CostoARS = costoCosechaArs,
                    CostoUSD = costoCosechaUsd,
                    RegistrationDate = ahora,
                    RegistrationUser = TestUserAuth.UserName
                });
            }
        }

        private async Task AgregarPrecioAsync(
            int idCampania,
            int idCultivo,
            decimal ars,
            decimal usd,
            int id = 1,
            int idLicencia = 1)
        {
            var ahora = TimeHelper.GetArgentinaTime();

            await AddTestDataAsync(new PrecioGrano
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                IdCultivo = idCultivo,
                IdMoneda = (int)Monedas.Peso,
                PrecioTonelada = ars,
                PrecioToneladaARS = ars,
                PrecioToneladaUSD = usd,
                FechaVigencia = DateOnly.FromDateTime(ahora),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
        }

        [Fact]
        public async Task GetComparativaCamposAsync_ConPrecioConfigurado_CalculaMargenARSYUSD()
        {
            // Arrange
            await SembrarBaseAsync();
            await AgregarLoteAsync(
                idLote: 1, idCampo: 1, idCampania: 1, idCiclo: 1, idCultivo: 1, idSiembra: 1, idCosecha: 1,
                superficieLote: 10m, rendimiento: 5m,
                costoSiembraArs: 1000m, costoSiembraUsd: 100m,
                costoCosechaArs: 500m, costoCosechaUsd: 50m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 280000m, usd: 280m);

            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            var fila = Assert.Single(result.Data!);
            Assert.Equal(1, fila.IdLote);
            Assert.Equal(50m, fila.RendimientoTotalTon);
            // Costos una sola vez: siembra + cosecha = 1500 ARS / 150 USD
            Assert.Equal(1500m, fila.CostoTotalARS);
            Assert.Equal(150m, fila.CostoTotalUSD);
            Assert.True(fila.MargenDisponible);
            Assert.Null(fila.MensajeMargen);
            Assert.Equal(14000000m, fila.IngresoEstimadoARS);
            Assert.Equal(14000m, fila.IngresoEstimadoUSD);
            Assert.Equal(14000000m - 1500m, fila.MargenBrutoARS);
            Assert.Equal(14000m - 150m, fila.MargenBrutoUSD);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_ConDecimales_RedondeaImportesADosDecimales()
        {
            // Arrange
            await SembrarBaseAsync();
            await AgregarLoteAsync(
                idLote: 1, idCampo: 1, idCampania: 1, idCiclo: 1, idCultivo: 1, idSiembra: 1, idCosecha: 1,
                superficieLote: 3m, rendimiento: 5.555m,
                costoSiembraArs: 1000.111m, costoSiembraUsd: 100.333m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 123456.78m, usd: 123.456m);

            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            var fila = Assert.Single(result.Data!);
            var ingresoArs = 3m * 5.555m * 123456.78m;
            var ingresoUsd = 3m * 5.555m * 123.456m;
            Assert.True(fila.MargenDisponible);
            Assert.Equal(Math.Round(ingresoArs, 2), fila.IngresoEstimadoARS);
            Assert.Equal(Math.Round(ingresoUsd, 2), fila.IngresoEstimadoUSD);
            Assert.Equal(Math.Round(ingresoArs - 1000.111m, 2), fila.MargenBrutoARS);
            Assert.Equal(Math.Round(ingresoUsd - 100.333m, 2), fila.MargenBrutoUSD);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_SinPrecioConfigurado_MargenNullYExponeMensaje()
        {
            // Arrange
            await SembrarBaseAsync();
            await AgregarLoteAsync(
                idLote: 1, idCampo: 1, idCampania: 1, idCiclo: 1, idCultivo: 1, idSiembra: 1, idCosecha: 1,
                superficieLote: 10m, rendimiento: 5m,
                costoSiembraArs: 1000m, costoSiembraUsd: 100m);

            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            var fila = Assert.Single(result.Data!);
            Assert.False(fila.MargenDisponible);
            Assert.Null(fila.MargenBrutoARS);
            Assert.Null(fila.MargenBrutoUSD);
            Assert.Null(fila.IngresoEstimadoARS);
            Assert.Null(fila.IngresoEstimadoUSD);
            Assert.Contains("Falta configurar el precio de grano", fila.MensajeMargen);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_SinCosechaConRendimiento_MargenNullYExponeMensaje()
        {
            // Arrange: lote sin cosecha, cosecha sin rendimiento y lote sin superficie
            await SembrarBaseAsync();
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 280000m, usd: 280m);
            await AgregarLoteAsync(
                idLote: 1, idCampo: 1, idCampania: 1, idCiclo: 1, idCultivo: 1, idSiembra: 1, idCosecha: null,
                superficieLote: 10m, rendimiento: null, costoSiembraArs: 1000m, costoSiembraUsd: 100m);
            await AgregarLoteAsync(
                idLote: 2, idCampo: 1, idCampania: 1, idCiclo: 2, idCultivo: 1, idSiembra: 2, idCosecha: 2,
                superficieLote: 10m, rendimiento: null, costoSiembraArs: 1000m, costoSiembraUsd: 100m);
            await AgregarLoteAsync(
                idLote: 3, idCampo: 1, idCampania: 1, idCiclo: 3, idCultivo: 1, idSiembra: 3, idCosecha: 3,
                superficieLote: null, rendimiento: 5m, superficieSiembra: null,
                costoSiembraArs: 1000m, costoSiembraUsd: 100m);

            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(3, result.Data!.Count);
            foreach (var fila in result.Data)
            {
                Assert.Null(fila.RendimientoTotalTon);
                Assert.False(fila.MargenDisponible);
                Assert.Null(fila.MargenBrutoARS);
                Assert.Null(fila.MargenBrutoUSD);
                Assert.Null(fila.IngresoEstimadoARS);
                Assert.Null(fila.IngresoEstimadoUSD);
                Assert.Equal("Sin cosecha con rendimiento para calcular el margen.", fila.MensajeMargen);
            }
        }

        [Fact]
        public async Task GetComparativaCamposAsync_SinCultivo_NoCalculaMargenYExponeMensaje()
        {
            // Arrange: hay cosecha con rendimiento y superficie, pero no siembra/cultivo
            await SembrarBaseAsync();
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 280000m, usd: 280m);
            await AgregarLoteAsync(
                idLote: 1, idCampo: 1, idCampania: 1, idCiclo: 1, idCultivo: 1, idSiembra: 1, idCosecha: 1,
                superficieLote: 10m, rendimiento: 5m,
                costoCosechaArs: 1000m, costoCosechaUsd: 100m, crearSiembra: false);

            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            var fila = Assert.Single(result.Data!);
            Assert.Null(fila.IdCultivo);
            Assert.Equal(50m, fila.RendimientoTotalTon);
            Assert.False(fila.MargenDisponible);
            Assert.Null(fila.MargenBrutoARS);
            Assert.Null(fila.MargenBrutoUSD);
            Assert.Null(fila.IngresoEstimadoARS);
            Assert.Contains("Falta configurar el precio de grano", fila.MensajeMargen);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_ConVariosLotesYFiltros_UsaPrecioDeSuCampaniaYCultivo()
        {
            // Arrange
            await SembrarBaseAsync();
            await AgregarLoteAsync(
                idLote: 1, idCampo: 1, idCampania: 1, idCiclo: 1, idCultivo: 1, idSiembra: 1, idCosecha: 1,
                superficieLote: 10m, rendimiento: 5m, costoSiembraArs: 1000m, costoSiembraUsd: 100m);
            await AgregarLoteAsync(
                idLote: 2, idCampo: 2, idCampania: 2, idCiclo: 2, idCultivo: 1, idSiembra: 2, idCosecha: 2,
                superficieLote: 5m, rendimiento: 4m, costoSiembraArs: 500m, costoSiembraUsd: 50m);
            await AgregarLoteAsync(
                idLote: 3, idCampo: 1, idCampania: 1, idCiclo: 3, idCultivo: 2, idSiembra: 3, idCosecha: 3,
                superficieLote: 10m, rendimiento: 3m, costoSiembraArs: 200m, costoSiembraUsd: 20m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m, id: 1);
            await AgregarPrecioAsync(idCampania: 2, idCultivo: 1, ars: 200000m, usd: 200m, id: 2);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 2, ars: 150000m, usd: 150m, id: 3);

            // Act: campaña 1 con dos cultivos (dos precios distintos)
            var campania1 = await _reportService.GetComparativaCamposAsync(idCampania: 1);

            // Assert
            Assert.True(campania1.Success, campania1.ErrorMessage);
            Assert.Equal(2, campania1.Data!.Count);
            var lote1 = Assert.Single(campania1.Data, r => r.IdLote == 1);
            Assert.True(lote1.MargenDisponible);
            Assert.Equal(50m * 100000m, lote1.IngresoEstimadoARS);
            Assert.Equal(50m * 100m, lote1.IngresoEstimadoUSD);
            Assert.Equal(50m * 100000m - 1000m, lote1.MargenBrutoARS);
            Assert.Equal(50m * 100m - 100m, lote1.MargenBrutoUSD);
            var lote3 = Assert.Single(campania1.Data, r => r.IdLote == 3);
            Assert.True(lote3.MargenDisponible);
            Assert.Equal(30m * 150000m, lote3.IngresoEstimadoARS);
            Assert.Equal(30m * 150m, lote3.IngresoEstimadoUSD);
            Assert.Equal(30m * 150000m - 200m, lote3.MargenBrutoARS);
            Assert.Equal(30m * 150m - 20m, lote3.MargenBrutoUSD);

            // Act: filtro por campaña y cultivo
            var campania1Soja = await _reportService.GetComparativaCamposAsync(idCampania: 1, idCultivo: 1);

            // Assert
            Assert.True(campania1Soja.Success, campania1Soja.ErrorMessage);
            var filaFiltrada = Assert.Single(campania1Soja.Data!);
            Assert.Equal(1, filaFiltrada.IdLote);
            Assert.Equal(50m * 100000m - 1000m, filaFiltrada.MargenBrutoARS);

            // Act: campaña 2 usa su propio precio (no el de la campaña activa)
            var campania2 = await _reportService.GetComparativaCamposAsync(idCampania: 2);

            // Assert
            Assert.True(campania2.Success, campania2.ErrorMessage);
            var lote2 = Assert.Single(campania2.Data!);
            Assert.Equal(2, lote2.IdLote);
            Assert.True(lote2.MargenDisponible);
            Assert.Equal(20m * 200000m, lote2.IngresoEstimadoARS);
            Assert.Equal(20m * 200m, lote2.IngresoEstimadoUSD);
            Assert.Equal(20m * 200000m - 500m, lote2.MargenBrutoARS);
            Assert.Equal(20m * 200m - 50m, lote2.MargenBrutoUSD);

            // Act: filtros por campo y lote
            var campo1 = await _reportService.GetComparativaCamposAsync(idCampo: 1);
            var campo2Campania2 = await _reportService.GetComparativaCamposAsync(idCampania: 2, idCampo: 2);
            var soloLote3 = await _reportService.GetComparativaCamposAsync(idLote: 3);

            // Assert
            Assert.True(campo1.Success, campo1.ErrorMessage);
            Assert.Equal(2, campo1.Data!.Count);
            Assert.Contains(campo1.Data, r => r.IdLote == 1);
            Assert.Contains(campo1.Data, r => r.IdLote == 3);
            Assert.True(campo2Campania2.Success, campo2Campania2.ErrorMessage);
            Assert.Equal(2, Assert.Single(campo2Campania2.Data!).IdLote);
            Assert.True(soloLote3.Success, soloLote3.ErrorMessage);
            Assert.Equal(3, Assert.Single(soloLote3.Data!).IdLote);
        }

        [Fact]
        public async Task GetComparativaCamposAsync_PrecioDeOtraLicencia_NoSeUsaYNoExponeLotesAjenos()
        {
            // Arrange: lote propio y lote/precio de la licencia 2 con la misma campaña/cultivo
            await SembrarBaseAsync();
            await AgregarLoteAsync(
                idLote: 1, idCampo: 1, idCampania: 1, idCiclo: 1, idCultivo: 1, idSiembra: 1, idCosecha: 1,
                superficieLote: 10m, rendimiento: 5m, costoSiembraArs: 1000m, costoSiembraUsd: 100m,
                idLicencia: 1);
            await AgregarLoteAsync(
                idLote: 2, idCampo: 3, idCampania: 1, idCiclo: 2, idCultivo: 1, idSiembra: 2, idCosecha: 2,
                superficieLote: 10m, rendimiento: 5m, costoSiembraArs: 1000m, costoSiembraUsd: 100m,
                idLicencia: 2);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 280000m, usd: 280m, id: 1, idLicencia: 2);

            // Act
            var result = await _reportService.GetComparativaCamposAsync();

            // Assert
            Assert.True(result.Success, result.ErrorMessage);
            var fila = Assert.Single(result.Data!);
            Assert.Equal(1, fila.IdLote);
            Assert.False(fila.MargenDisponible);
            Assert.Null(fila.MargenBrutoARS);
            Assert.Null(fila.MargenBrutoUSD);
            Assert.Null(fila.IngresoEstimadoARS);
            Assert.Null(fila.IngresoEstimadoUSD);
            Assert.Contains("Falta configurar el precio de grano", fila.MensajeMargen);
        }
    }
}
