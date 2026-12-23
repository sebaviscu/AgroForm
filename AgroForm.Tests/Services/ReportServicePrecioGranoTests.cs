using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class ReportServicePrecioGranoTests : ServiceTestBase
    {
        private readonly IReportService _reportService;
        private readonly IPrecioGranoService _precioGranoService;

        public ReportServicePrecioGranoTests()
        {
            _reportService = GetService<IReportService>();
            _precioGranoService = GetService<IPrecioGranoService>();
        }

        private async Task SembrarBaseAsync()
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Campo
            {
                Id = 1,
                Nombre = "Campo Test",
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "Campana 2025/26",
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = ahora,
                IdLicencia = 1,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Campana 2024/25",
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

        private async Task AgregarLoteConCosechaAsync(
            int idLote,
            decimal? superficieLote,
            int idCiclo,
            int idCultivo,
            int idCosecha,
            decimal? rendimiento,
            decimal? superficieCosechada,
            decimal costoArs,
            decimal costoUsd,
            int idCampania = 1)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            await AddTestDataAsync(new Lote
            {
                Id = idLote,
                Nombre = $"Lote {idLote}",
                IdCampo = 1,
                IdCampania = idCampania,
                IdLicencia = 1,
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
                IdLicencia = 1,
                FechaInicio = ahora.AddDays(-90),
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = idCosecha,
                IdLicencia = 1,
                IdCampania = idCampania,
                IdLote = idLote,
                IdCultivo = idCultivo,
                IdCicloCultivo = idCiclo,
                IdTipoActividad = (int)TipoActividadEnum.Cosecha,
                IdMoneda = (int)Monedas.Peso,
                Fecha = ahora.AddDays(-1),
                Rendimiento = rendimiento,
                SuperficieCosechada = superficieCosechada,
                CostoARS = costoArs,
                CostoUSD = costoUsd,
                RegistrationDate = ahora,
                RegistrationUser = TestUserAuth.UserName
            });
        }

        private async Task AgregarPrecioAsync(
            int idCampania,
            int idCultivo,
            decimal ars,
            decimal usd,
            int idLicencia = 1,
            int id = 1)
        {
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
                FechaVigencia = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                RegistrationDate = TimeHelper.GetArgentinaTime(),
                RegistrationUser = TestUserAuth.UserName
            });
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConPrecioConfigurado_CalculaMargenYRentabilidadReales()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 280000m, usd: 280m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.Equal(1000m, costos.CostoTotalARS);
            Assert.Equal(100m, costos.CostoTotalUSD);
            Assert.True(costos.PrecioConfigurado);
            Assert.True(costos.MargenDisponible);
            Assert.Null(costos.MensajeMargen);
            // Produccion = 5 t/ha * 10 ha = 50 t; ingreso ARS = 50 * 280.000 = 14.000.000
            Assert.Equal(14000000m - 1000m, costos.MargenEstimadoARS);
            Assert.Equal(14000m - 100m, costos.MargenEstimadoUSD);
            Assert.Equal(1399900.0m, costos.RentabilidadProyectada);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_SinPrecioConfigurado_NoInventaMargenYExponeMensaje()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.False(costos.PrecioConfigurado);
            Assert.False(costos.MargenDisponible);
            Assert.Null(costos.MargenEstimadoARS);
            Assert.Null(costos.MargenEstimadoUSD);
            Assert.Null(costos.RentabilidadProyectada);
            Assert.Contains("Falta configurar", costos.MensajeMargen);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConVariosCultivosConPrecio_SumaProduccionYUsaSuperficieDelLote()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: null, costoArs: 1000m, costoUsd: 100m);
            await AgregarLoteConCosechaAsync(
                idLote: 2, superficieLote: 5m, idCiclo: 2, idCultivo: 2, idCosecha: 2,
                rendimiento: 4m, superficieCosechada: 3m, costoArs: 500m, costoUsd: 50m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m, id: 1);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 2, ars: 200000m, usd: 200m, id: 2);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.True(costos.PrecioConfigurado);
            Assert.True(costos.MargenDisponible);
            // Lote 1: 5 t/ha * 10 ha = 50 t a 100.000 = 5.000.000
            // Lote 2: 4 t/ha * 3 ha = 12 t a 200.000 = 2.400.000
            Assert.Equal(1500m, costos.CostoTotalARS);
            Assert.Equal(150m, costos.CostoTotalUSD);
            Assert.Equal(7400000m - 1500m, costos.MargenEstimadoARS);
            Assert.Equal(7400m - 150m, costos.MargenEstimadoUSD);
            Assert.Equal(493233.3m, costos.RentabilidadProyectada);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConVariosCultivosYUnPrecioFaltante_NoCalculaMargen()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarLoteConCosechaAsync(
                idLote: 2, superficieLote: 5m, idCiclo: 2, idCultivo: 2, idCosecha: 2,
                rendimiento: 4m, superficieCosechada: 5m, costoArs: 500m, costoUsd: 50m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.False(costos.PrecioConfigurado);
            Assert.False(costos.MargenDisponible);
            Assert.Null(costos.MargenEstimadoARS);
            Assert.Null(costos.MargenEstimadoUSD);
            Assert.Null(costos.RentabilidadProyectada);
            Assert.Contains("Falta configurar", costos.MensajeMargen);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_SinCosechasConRendimiento_NoCalculaMargen()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: null, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarLoteConCosechaAsync(
                idLote: 2, superficieLote: 5m, idCiclo: 2, idCultivo: 1, idCosecha: 2,
                rendimiento: 5m, superficieCosechada: 0m, costoArs: 500m, costoUsd: 50m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.False(costos.MargenDisponible);
            Assert.Null(costos.MargenEstimadoARS);
            Assert.Null(costos.RentabilidadProyectada);
            Assert.Contains("Sin cosechas", costos.MensajeMargen);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_LoteYCosechaSinSuperficie_NoCalculaMargen()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: null, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: null, costoArs: 1000m, costoUsd: 100m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.False(costos.MargenDisponible);
            Assert.Null(costos.MargenEstimadoARS);
            Assert.Contains("Sin cosechas", costos.MensajeMargen);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConCostoCero_PrecioConfiguradoSinRentabilidad()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 2m, superficieCosechada: 10m, costoArs: 0m, costoUsd: 0m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.True(costos.PrecioConfigurado);
            Assert.True(costos.MargenDisponible);
            Assert.Equal(2000000m, costos.MargenEstimadoARS);
            Assert.Equal(2000m, costos.MargenEstimadoUSD);
            Assert.Null(costos.RentabilidadProyectada);
            Assert.Null(costos.MensajeMargen);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_PrecioDeOtraCampania_NoSeUsa()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarPrecioAsync(idCampania: 2, idCultivo: 1, ars: 280000m, usd: 280m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.False(costos.MargenDisponible);
            Assert.Null(costos.MargenEstimadoARS);
            Assert.Contains("Falta configurar", costos.MensajeMargen);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_PrecioDeOtraLicencia_NoSeUsa()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 280000m, usd: 280m, idLicencia: 2);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.False(costos.PrecioConfigurado);
            Assert.False(costos.MargenDisponible);
            Assert.Null(costos.MargenEstimadoARS);
            Assert.Contains("Falta configurar", costos.MensajeMargen);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_AlActualizarPrecio_RecalculaMargenYRentabilidad()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            var vigencia = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime());
            var creado = await _precioGranoService.CreateAsync(new PrecioGrano
            {
                IdCultivo = 1,
                IdMoneda = (int)Monedas.Peso,
                PrecioTonelada = 100000m,
                PrecioToneladaARS = 100000m,
                PrecioToneladaUSD = 100m,
                FechaVigencia = vigencia
            });
            Assert.True(creado.Success, creado.ErrorMessage);

            var antes = await _reportService.GetReporteCampoIntegralAsync(1, 1);
            Assert.True(antes.Success, antes.ErrorMessage);
            var costosAntes = antes.Data.CostosRentabilidad;
            Assert.True(costosAntes.MargenDisponible);
            Assert.Equal(50m * 100000m - 1000m, costosAntes.MargenEstimadoARS);
            Assert.Equal(50m * 100m - 100m, costosAntes.MargenEstimadoUSD);
            Assert.Equal(499900.0m, costosAntes.RentabilidadProyectada);

            var actualizado = await _precioGranoService.UpdateAsync(new PrecioGrano
            {
                Id = creado.Data.Id,
                IdCultivo = 1,
                IdMoneda = (int)Monedas.Peso,
                PrecioTonelada = 200000m,
                PrecioToneladaARS = 200000m,
                PrecioToneladaUSD = 200m,
                FechaVigencia = vigencia
            });
            Assert.True(actualizado.Success, actualizado.ErrorMessage);

            var despues = await _reportService.GetReporteCampoIntegralAsync(1, 1);
            Assert.True(despues.Success, despues.ErrorMessage);
            var costosDespues = despues.Data.CostosRentabilidad;
            Assert.True(costosDespues.MargenDisponible);
            Assert.Equal(50m * 200000m - 1000m, costosDespues.MargenEstimadoARS);
            Assert.Equal(50m * 200m - 100m, costosDespues.MargenEstimadoUSD);
            Assert.Equal(999900.0m, costosDespues.RentabilidadProyectada);
            Assert.NotEqual(costosAntes.MargenEstimadoARS, costosDespues.MargenEstimadoARS);
            Assert.NotEqual(costosAntes.RentabilidadProyectada, costosDespues.RentabilidadProyectada);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_DosCosechasDelMismoCultivo_SumanProduccion()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 4m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarLoteConCosechaAsync(
                idLote: 2, superficieLote: 5m, idCiclo: 2, idCultivo: 1, idCosecha: 2,
                rendimiento: 6m, superficieCosechada: 5m, costoArs: 500m, costoUsd: 50m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.True(costos.PrecioConfigurado);
            Assert.True(costos.MargenDisponible);
            // Produccion = 4 * 10 + 6 * 5 = 70 t
            Assert.Equal(1500m, costos.CostoTotalARS);
            Assert.Equal(150m, costos.CostoTotalUSD);
            Assert.Equal(70m * 100000m - 1500m, costos.MargenEstimadoARS);
            Assert.Equal(70m * 100m - 150m, costos.MargenEstimadoUSD);
            Assert.Equal(466566.7m, costos.RentabilidadProyectada);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CosechaSinRendimientoJuntoAValida_IgnoraLaNulaYCalculaMargen()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: null, superficieCosechada: 10m, costoArs: 500m, costoUsd: 50m);
            await AgregarLoteConCosechaAsync(
                idLote: 2, superficieLote: 10m, idCiclo: 2, idCultivo: 1, idCosecha: 2,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.True(costos.PrecioConfigurado);
            Assert.True(costos.MargenDisponible);
            Assert.Null(costos.MensajeMargen);
            Assert.Equal(1500m, costos.CostoTotalARS);
            Assert.Equal(150m, costos.CostoTotalUSD);
            Assert.Equal(50m * 100000m - 1500m, costos.MargenEstimadoARS);
            Assert.Equal(50m * 100m - 150m, costos.MargenEstimadoUSD);
            Assert.Equal(333233.3m, costos.RentabilidadProyectada);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_CampaniaHistorica_UsaPrecioDeEsaCampania()
        {
            await SembrarBaseAsync();
            await AgregarPrecioAsync(idCampania: 1, idCultivo: 1, ars: 100000m, usd: 100m, id: 1);
            await AgregarPrecioAsync(idCampania: 2, idCultivo: 1, ars: 300000m, usd: 300m, id: 2);
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m,
                idCampania: 2);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 2);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.True(costos.PrecioConfigurado);
            Assert.True(costos.MargenDisponible);
            // Usa el precio de la campania 2 (300.000 ARS / 300 USD), no el de la activa (100.000 / 100).
            Assert.Equal(50m * 300000m - 1000m, costos.MargenEstimadoARS);
            Assert.Equal(50m * 300m - 100m, costos.MargenEstimadoUSD);
            Assert.Equal(1499900.0m, costos.RentabilidadProyectada);
        }

        private async Task AgregarVentaAsync(
            int id,
            int idCampania,
            int idCultivo,
            int? idLote,
            decimal toneladas,
            decimal totalArs,
            decimal totalUsd,
            bool anulada = false,
            int idLicencia = 1)
        {
            await AddTestDataAsync(new VentaGrano
            {
                Id = id,
                IdLicencia = idLicencia,
                IdCampania = idCampania,
                IdCultivo = idCultivo,
                IdLote = idLote,
                Fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                Cantidad = toneladas,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = toneladas,
                PrecioTonelada = toneladas > 0 ? totalArs / toneladas : 0m,
                PrecioToneladaARS = toneladas > 0 ? totalArs / toneladas : 0m,
                PrecioToneladaUSD = toneladas > 0 ? totalUsd / toneladas : 0m,
                TotalARS = totalArs,
                TotalUSD = totalUsd,
                IdMoneda = (int)Monedas.Peso,
                Anulada = anulada
            });
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConVentasReales_CalculaIngresoYMargenReal()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarVentaAsync(1, 1, 1, idLote: 1, toneladas: 10m, totalArs: 2_500_000m, totalUsd: 2500m);
            await AgregarVentaAsync(2, 1, 1, idLote: null, toneladas: 5m, totalArs: 1_000_000m, totalUsd: 1000m);
            await AgregarVentaAsync(3, 1, 1, idLote: 1, toneladas: 99m, totalArs: 9_000_000m, totalUsd: 9000m, anulada: true);
            await AgregarVentaAsync(4, 2, 1, idLote: null, toneladas: 1m, totalArs: 500_000m, totalUsd: 500m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.True(costos.VentasDisponibles);
            Assert.Equal(1, costos.CantidadVentas);
            Assert.Equal(10m, costos.ToneladasVendidas);
            Assert.Equal(2_500_000m, costos.IngresoRealARS);
            Assert.Equal(2500m, costos.IngresoRealUSD);
            Assert.Equal(2_500_000m - 1000m, costos.MargenRealARS);
            Assert.Equal(2500m - 100m, costos.MargenRealUSD);
            Assert.Equal(Math.Round((2_500_000m - 1000m) / 1000m * 100m, 1), costos.RentabilidadReal);
            // Sin PrecioGrano configurado el margen estimado no se inventa, pero el real sí está.
            Assert.False(costos.MargenDisponible);
            Assert.Null(costos.MargenEstimadoARS);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_SoloVentasSinLote_NoImputaIngresoAlCampo()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 1000m, costoUsd: 100m);
            await AgregarVentaAsync(1, 1, 1, idLote: null, toneladas: 10m, totalArs: 2_000_000m, totalUsd: 2000m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.False(costos.VentasDisponibles);
            Assert.Equal(0, costos.CantidadVentas);
            Assert.Null(costos.IngresoRealARS);
            Assert.Null(costos.MargenRealARS);
            Assert.Null(costos.RentabilidadReal);
        }

        [Fact]
        public async Task GetReporteCampoIntegralAsync_ConVentasRealesYCostoCero_NoCalculaRentabilidadReal()
        {
            await SembrarBaseAsync();
            await AgregarLoteConCosechaAsync(
                idLote: 1, superficieLote: 10m, idCiclo: 1, idCultivo: 1, idCosecha: 1,
                rendimiento: 5m, superficieCosechada: 10m, costoArs: 0m, costoUsd: 0m);
            await AgregarVentaAsync(1, 1, 1, idLote: 1, toneladas: 10m, totalArs: 1_000_000m, totalUsd: 1000m);

            var result = await _reportService.GetReporteCampoIntegralAsync(1, 1);

            Assert.True(result.Success, result.ErrorMessage);
            var costos = result.Data.CostosRentabilidad;
            Assert.True(costos.VentasDisponibles);
            Assert.Equal(1_000_000m, costos.IngresoRealARS);
            Assert.Equal(1_000_000m, costos.MargenRealARS);
            Assert.Equal(1000m, costos.MargenRealUSD);
            Assert.Null(costos.RentabilidadReal);
        }
    }
}
