using System.Globalization;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Tests.Services
{
    public class Fase2ExportContableConciliacionTests : ServiceTestBase
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

        private ExportContableService CrearServicioExport()
        {
            return new ExportContableService(
                GetService<IUnitOfWork>(),
                NullLogger<ExportContableService>.Instance,
                GetService<IUserContext>());
        }

        private static string LeerCsv(ExportContableArchivoDto archivo)
        {
            return Encoding.UTF8.GetString(archivo.Contenido, 3, archivo.Contenido.Length - 3);
        }

        private static decimal LeerValorCsv(string csv, string concepto, int columna = 1)
        {
            var linea = csv.Split("\r\n")
                .FirstOrDefault(l => l.StartsWith(concepto + ";", StringComparison.Ordinal));
            Assert.NotNull(linea);
            var partes = linea!.Split(';');
            Assert.True(partes.Length > columna, $"La fila '{concepto}' no tiene columna {columna}.");
            return decimal.Parse(partes[columna], NumberStyles.Number, Cultura);
        }

        private async Task SembrarConciliacionAsync()
        {
            await AddTestDataAsync(new Campania
            {
                Id = 1,
                Nombre = "2026/27",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 2,
                Nombre = "Ajena",
                IdLicencia = 2,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-2)
            });
            await AddTestDataAsync(new Campania
            {
                Id = 3,
                Nombre = "Otra campaña",
                IdLicencia = 1,
                EstadosCampania = EstadosCamapaña.EnCurso,
                FechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-6)
            });

            await AddTestDataAsync(new Campo { Id = 1, Nombre = "Campo Norte", IdLicencia = 1 });
            await AddTestDataAsync(new Campo { Id = 2, Nombre = "Campo Ajeno", IdLicencia = 2 });
            await AddTestDataAsync(new Campo { Id = 3, Nombre = "Campo Sur", IdLicencia = 1 });

            await AddTestDataAsync(new Lote { Id = 1, Nombre = "Lote 1", IdCampo = 1, IdCampania = 1, IdLicencia = 1, SuperficieHectareas = 10 });
            await AddTestDataAsync(new Lote { Id = 2, Nombre = "Lote 2", IdCampo = 1, IdCampania = 1, IdLicencia = 1, SuperficieHectareas = 5 });
            await AddTestDataAsync(new Lote { Id = 3, Nombre = "Lote Ajeno", IdCampo = 2, IdCampania = 2, IdLicencia = 2 });
            await AddTestDataAsync(new Lote { Id = 4, Nombre = "Lote Sur", IdCampo = 3, IdCampania = 1, IdLicencia = 1 });

            await AddTestDataAsync(new Cultivo { Id = 1, Nombre = "Soja", IdLicencia = 1 });
            await AddTestDataAsync(new Cultivo { Id = 2, Nombre = "Maíz", IdLicencia = 1 });
            await AddTestDataAsync(new CicloCultivo { Id = 1, IdLote = 1, IdCultivo = 1, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new CicloCultivo { Id = 2, IdLote = 2, IdCultivo = 2, IdCampania = 1, IdLicencia = 1 });
            await AddTestDataAsync(new CicloCultivo { Id = 3, IdLote = 4, IdCultivo = 1, IdCampania = 1, IdLicencia = 1 });

            await AddTestDataAsync(new Gasto
            {
                Id = 1,
                TipoGasto = TipoGastoEnum.Insumos,
                Observacion = "Gasto de campaña",
                Fecha = new DateOnly(2026, 12, 1),
                CostoARS = 1500.50m,
                CostoUSD = 1.50m,
                IdMoneda = 1,
                IdCampania = 1,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 2,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Gasto de otra campaña",
                Fecha = new DateOnly(2026, 11, 1),
                CostoARS = 999m,
                CostoUSD = 1m,
                IdMoneda = 1,
                IdCampania = 3,
                IdLicencia = 1
            });
            await AddTestDataAsync(new Gasto
            {
                Id = 3,
                TipoGasto = TipoGastoEnum.Otros,
                Observacion = "Gasto ajeno",
                Fecha = new DateOnly(2026, 12, 1),
                CostoARS = 888m,
                CostoUSD = 1m,
                IdMoneda = 1,
                IdCampania = 2,
                IdLicencia = 2
            });

            await AddTestDataAsync(new Producto
            {
                Id = 10,
                Nombre = "Glifosato 62%",
                Tipo = TipoProductoStockEnum.Agroquimico,
                RegistroSENASA = "SENASA-12345",
                PrincipioActivo = "Glifosato",
                CarenciaDias = 7,
                PeriodoReingresoHoras = 24,
                IdLicencia = 1
            });
            await AddTestDataAsync(new CompraProducto
            {
                Id = 20,
                Fecha = new DateOnly(2026, 12, 2),
                Proveedor = "AgroProveedor",
                NumeroComprobante = "A-0001",
                NumeroRemito = "REM-777",
                FechaRemito = new DateOnly(2026, 12, 3),
                Total = 1000m,
                TotalARS = 1000m,
                TotalUSD = 1m,
                IdMoneda = 1,
                IdCampania = 1,
                IdDeposito = 1,
                IdGasto = 1,
                IdLicencia = 1,
                Detalles = new List<CompraProductoDetalle>
                {
                    new()
                    {
                        Id = 30,
                        IdProducto = 10,
                        Cantidad = 2m,
                        PrecioUnitario = 500m,
                        Subtotal = 1000m,
                        IdLicencia = 1
                    }
                }
            });
            await AddTestDataAsync(new CompraProducto
            {
                Id = 21,
                Fecha = new DateOnly(2026, 12, 4),
                Proveedor = "Sin detalle",
                Total = 50m,
                TotalARS = 50m,
                TotalUSD = 0.05m,
                IdMoneda = 1,
                IdCampania = 1,
                IdDeposito = 1,
                IdLicencia = 1
            });

            await AddTestDataAsync(new VentaGrano
            {
                Id = 40,
                Fecha = new DateOnly(2026, 12, 10),
                IdCampania = 1,
                IdCultivo = 1,
                IdLote = 1,
                Cantidad = 10m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 10m,
                PrecioTonelada = 100m,
                TipoCambio = 1000m,
                PrecioToneladaARS = 100000m,
                PrecioToneladaUSD = 100m,
                TotalARS = 1000m,
                TotalUSD = 100m,
                IdMoneda = 1,
                Comprador = "Comprador Soja",
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 41,
                Fecha = new DateOnly(2026, 12, 11),
                IdCampania = 1,
                IdCultivo = 1,
                IdLote = null,
                Cantidad = 5m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 5m,
                PrecioTonelada = 50m,
                TipoCambio = 1000m,
                PrecioToneladaARS = 50000m,
                PrecioToneladaUSD = 50m,
                TotalARS = 500m,
                TotalUSD = 50m,
                IdMoneda = 1,
                Comprador = "Venta campaña",
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 42,
                Fecha = new DateOnly(2026, 12, 12),
                IdCampania = 1,
                IdCultivo = 1,
                IdLote = 1,
                Cantidad = 99m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 99m,
                PrecioTonelada = 100m,
                TipoCambio = 1000m,
                PrecioToneladaARS = 100000m,
                PrecioToneladaUSD = 100m,
                TotalARS = 99999m,
                TotalUSD = 99999m,
                IdMoneda = 1,
                Comprador = "ANULADA",
                Anulada = true,
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 43,
                Fecha = new DateOnly(2026, 12, 12),
                IdCampania = 3,
                IdCultivo = 1,
                IdLote = null,
                Cantidad = 7m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 7m,
                PrecioTonelada = 10m,
                TipoCambio = 1000m,
                PrecioToneladaARS = 10000m,
                PrecioToneladaUSD = 10m,
                TotalARS = 7000m,
                TotalUSD = 70m,
                IdMoneda = 1,
                Comprador = "OTRA CAMPANA",
                IdLicencia = 1
            });
            await AddTestDataAsync(new VentaGrano
            {
                Id = 44,
                Fecha = new DateOnly(2026, 12, 12),
                IdCampania = 2,
                IdCultivo = 1,
                IdLote = 3,
                Cantidad = 1m,
                Unidad = UnidadVentaGrano.Tonelada,
                CantidadToneladas = 1m,
                PrecioTonelada = 10m,
                TipoCambio = 1000m,
                PrecioToneladaARS = 10000m,
                PrecioToneladaUSD = 10m,
                TotalARS = 10000m,
                TotalUSD = 100m,
                IdMoneda = 1,
                Comprador = "AJENA LICENCIA",
                IdLicencia = 2
            });

            var fecha = new DateTime(2026, 12, 20);
            await AddTestDataAsync(new Siembra
            {
                Id = 50, Fecha = fecha, IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdCultivo = 1, IdMoneda = 1, Costo = 100m, CostoARS = 1000m, CostoUSD = 1m,
                Observacion = "Siembra directa", IdLicencia = 1
            });
            await AddTestDataAsync(new Riego
            {
                Id = 51, Fecha = fecha.AddDays(1), IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdMoneda = 1, CostoARS = 200m, CostoUSD = 0.2m, Observacion = "Riego 1", IdLicencia = 1
            });
            await AddTestDataAsync(new Fertilizacion
            {
                Id = 52, Fecha = fecha.AddDays(2), IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdMoneda = 1, CostoARS = 300m, CostoUSD = 0.3m, Observacion = "Urea", IdLicencia = 1
            });
            await AddTestDataAsync(new Pulverizacion
            {
                Id = 53, Fecha = fecha.AddDays(3), IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdMoneda = 2, CostoARS = 400m, CostoUSD = 0.4m, Observacion = "Pulverización", IdLicencia = 1
            });
            await AddTestDataAsync(new Monitoreo
            {
                Id = 54, Fecha = fecha.AddDays(4), IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdMoneda = 1, CostoARS = 50m, CostoUSD = 0.05m, Observacion = "Monitoreo", IdLicencia = 1
            });
            await AddTestDataAsync(new AnalisisSuelo
            {
                Id = 55, Fecha = fecha.AddDays(5), IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdMoneda = 1, CostoARS = 60m, CostoUSD = 0.06m, Observacion = "Análisis", IdLicencia = 1
            });
            await AddTestDataAsync(new Cosecha
            {
                Id = 56, Fecha = fecha.AddDays(6), IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdCultivo = 1, IdMoneda = 1, CostoARS = 70m, CostoUSD = 0.07m,
                Observacion = "Cosecha", IdLicencia = 1
            });
            await AddTestDataAsync(new OtraLabor
            {
                Id = 57, Fecha = fecha.AddDays(7), IdCampania = 1, IdLote = 1, IdCicloCultivo = 1,
                IdMoneda = 1, CostoARS = 80m, CostoUSD = 0.08m, Observacion = "Otra", IdLicencia = 1
            });
            await AddTestDataAsync(new Acopio
            {
                Id = 58, Fecha = fecha.AddDays(8), IdCampania = 1, IdLote = 2, IdCicloCultivo = 2,
                IdCultivo = 2, IdMoneda = 1, CostoARS = 90m, CostoUSD = 0.09m,
                Observacion = "Acopio", IdLicencia = 1
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 59, Fecha = fecha.AddDays(9), IdCampania = 1, IdLote = 4, IdCicloCultivo = 3,
                IdCultivo = 1, IdMoneda = 1, CostoARS = 5000m, CostoUSD = 5m,
                Observacion = "Lote Sur", IdLicencia = 1
            });
            await AddTestDataAsync(new Siembra
            {
                Id = 60, Fecha = fecha.AddDays(10), IdCampania = 1, IdLote = 3, IdCicloCultivo = 1,
                IdCultivo = 1, IdMoneda = 1, CostoARS = 8888m, CostoUSD = 8m,
                Observacion = "AJENA", IdLicencia = 2
            });
        }

        [Fact]
        public async Task ExportacionYCierreCampania_SinFiltro_ConciliacionDeTotales()
        {
            await SembrarConciliacionAsync();
            var exportService = CrearServicioExport();
            var cierreService = GetService<ICierreCampaniaService>();

            var exportResult = await exportService.GenerarCsvAsync(1);
            Assert.True(exportResult.Success, exportResult.ErrorMessage);
            var csv = LeerCsv(exportResult.Data!);

            var cierreResult = await cierreService.GenerarReporteCierreAsync(1);
            Assert.True(cierreResult.Success, cierreResult.ErrorMessage);
            var cierre = cierreResult.Data!;

            // Cierre: labores 7250/7.25, gastos 1500.50/1.50, ventas 1500/150.
            Assert.Equal(7250m, cierre.CostoTotalArs);
            Assert.Equal(7.25m, cierre.CostoTotalUsd);
            Assert.Equal(1500.50m, cierre.GastosTotalesArs);
            Assert.Equal(1.50m, cierre.GastosTotalesUsd);
            Assert.Equal(1500m, cierre.IngresoRealARS);
            Assert.Equal(150m, cierre.IngresoRealUSD);
            Assert.Equal(-7250.50m, cierre.MargenRealARS);
            Assert.Equal(141.25m, cierre.MargenRealUSD);

            Assert.Equal(cierre.CostoTotalArs, LeerValorCsv(csv, "Total labores", 1));
            Assert.Equal(cierre.CostoTotalUsd, LeerValorCsv(csv, "Total labores", 2));
            Assert.Equal(cierre.GastosTotalesArs, LeerValorCsv(csv, "Total gastos", 1));
            Assert.Equal(cierre.GastosTotalesUsd, LeerValorCsv(csv, "Total gastos", 2));
            Assert.Equal(1050m, LeerValorCsv(csv, "Total compras (informativo, ya incluidas en gastos)", 1));
            Assert.Equal(1.05m, LeerValorCsv(csv, "Total compras (informativo, ya incluidas en gastos)", 2));
            Assert.Equal(cierre.CostoTotalArs + cierre.GastosTotalesArs, LeerValorCsv(csv, "Total costos (labores + gastos)", 1));
            Assert.Equal(cierre.CostoTotalUsd + cierre.GastosTotalesUsd, LeerValorCsv(csv, "Total costos (labores + gastos)", 2));
            // Las compras no se suman dos veces a los costos.
            Assert.NotEqual(
                cierre.CostoTotalArs + cierre.GastosTotalesArs + 1050m,
                LeerValorCsv(csv, "Total costos (labores + gastos)", 1));
            Assert.Equal(cierre.IngresoRealARS!.Value, LeerValorCsv(csv, "Total ingresos", 1));
            Assert.Equal(cierre.IngresoRealUSD!.Value, LeerValorCsv(csv, "Total ingresos", 2));
            Assert.Equal(cierre.MargenRealARS!.Value, LeerValorCsv(csv, "Margen real", 1));
            Assert.Equal(cierre.MargenRealUSD!.Value, LeerValorCsv(csv, "Margen real", 2));
            Assert.Equal(cierre.CantidadVentas, (int)LeerValorCsv(csv, "Cantidad de ventas"));
            Assert.Equal(cierre.ToneladasVendidas, LeerValorCsv(csv, "Toneladas vendidas"));

            Assert.Contains("Alcance gastos y compras;Campaña completa (no se imputan por campo/lote)", csv);
            Assert.Contains("Alcance labores y ventas;Campaña completa", csv);
        }

        [Fact]
        public async Task ExportacionConFiltroCampo_AcotaLaboresYVentasPeroDejaGastosYComprasDeCampania()
        {
            await SembrarConciliacionAsync();
            var exportService = CrearServicioExport();
            var reportService = GetService<IReportService>();
            var cierreService = GetService<ICierreCampaniaService>();

            var exportResult = await exportService.GenerarCsvAsync(1, idCampo: 1);
            Assert.True(exportResult.Success, exportResult.ErrorMessage);
            var csv = LeerCsv(exportResult.Data!);

            var comparativa = await reportService.GetComparativaCamposAsync(idCampania: 1, idCampo: 1);
            Assert.True(comparativa.Success, comparativa.ErrorMessage);
            var costoCampo = comparativa.Data!.Sum(x => x.CostoTotalARS ?? 0m);
            Assert.Equal(2250m, costoCampo);
            Assert.Equal(costoCampo, LeerValorCsv(csv, "Total labores", 1));
            Assert.Equal(2.25m, LeerValorCsv(csv, "Total labores", 2));

            // Solo la venta con lote del campo (1000); la venta sin lote no se imputa.
            Assert.Equal(1000m, LeerValorCsv(csv, "Total ingresos", 1));
            Assert.Equal(100m, LeerValorCsv(csv, "Total ingresos", 2));
            Assert.DoesNotContain("Lote Sur", csv);

            // Gastos y compras siguen siendo de campaña completa (no tienen campo/lote).
            var cierreResult = await cierreService.GenerarReporteCierreAsync(1);
            Assert.True(cierreResult.Success, cierreResult.ErrorMessage);
            Assert.Equal(cierreResult.Data!.GastosTotalesArs, LeerValorCsv(csv, "Total gastos", 1));
            Assert.Equal(1500.50m, LeerValorCsv(csv, "Total gastos", 1));
            Assert.Equal(1.50m, LeerValorCsv(csv, "Total gastos", 2));
            Assert.Equal(1050m, LeerValorCsv(csv, "Total compras (informativo, ya incluidas en gastos)", 1));

            Assert.Contains("Campo;Campo Norte", csv);
            Assert.Contains("Alcance gastos y compras;Campaña completa (no se imputan por campo/lote)", csv);
            Assert.Contains("Alcance labores y ventas;Filtrados por campo/lote seleccionado (ventas sin lote excluidas)", csv);
            Assert.Contains("Nota: los gastos y compras corresponden a la campaña completa y no se imputan por campo/lote.", csv);
            Assert.Contains("Nota: las labores y ventas listadas están filtradas por campo/lote; las ventas sin lote se excluyen.", csv);
        }

        [Fact]
        public async Task ExportacionConFiltroLote_AcotaLaboresYVentasAlLoteSeleccionado()
        {
            await SembrarConciliacionAsync();
            var exportService = CrearServicioExport();
            var reportService = GetService<IReportService>();

            var exportResult = await exportService.GenerarCsvAsync(1, idCampo: 1, idLote: 1);
            Assert.True(exportResult.Success, exportResult.ErrorMessage);
            var csv = LeerCsv(exportResult.Data!);

            var comparativa = await reportService.GetComparativaCamposAsync(idCampania: 1, idCampo: 1, idLote: 1);
            Assert.True(comparativa.Success, comparativa.ErrorMessage);
            var costoLote = comparativa.Data!.Sum(x => x.CostoTotalARS ?? 0m);
            Assert.Equal(2160m, costoLote);
            Assert.Equal(costoLote, LeerValorCsv(csv, "Total labores", 1));
            Assert.Equal(1000m, LeerValorCsv(csv, "Total ingresos", 1));
            Assert.Equal(1500.50m, LeerValorCsv(csv, "Total gastos", 1));

            Assert.Contains("Campo;Campo Norte", csv);
            Assert.Contains("Lote;Lote 1", csv);
            Assert.DoesNotContain("Lote 2", csv);
            Assert.DoesNotContain("Lote Sur", csv);
            Assert.Contains("Alcance labores y ventas;Filtrados por campo/lote", csv);
        }
    }
}
