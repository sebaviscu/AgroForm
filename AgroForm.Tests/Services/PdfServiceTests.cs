using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Microsoft.EntityFrameworkCore;
using AgroForm.Business.Services;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using System.Text;
using System.Text.Json;
using Xunit;

namespace AgroForm.Tests.Services
{
    public class PdfServiceTests : ServiceTestBase
    {
        private readonly PdfService _pdfService = new();

        private static string ExtraerTexto(byte[] pdfBytes)
        {
            using var reader = new PdfReader(new MemoryStream(pdfBytes));
            using var pdf = new PdfDocument(reader);
            return PdfTextExtractor.GetTextFromPage(pdf.GetPage(1));
        }

        private static string ExtraerTextoCompleto(byte[] pdfBytes)
        {
            using var reader = new PdfReader(new MemoryStream(pdfBytes));
            using var pdf = new PdfDocument(reader);
            var texto = new StringBuilder();
            for (int pagina = 1; pagina <= pdf.GetNumberOfPages(); pagina++)
            {
                texto.AppendLine(PdfTextExtractor.GetTextFromPage(pdf.GetPage(pagina)));
            }
            return texto.ToString();
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_DebeGenerarPdfCorrectamente()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2024",
                FechaInicio = DateTime.Now.AddMonths(-6),
                FechaFin = DateTime.Now,
                FechaCreacion = DateTime.Now,
                SuperficieTotalHa = 1000,
                ToneladasProducidas = 3325,
                CostoPorHaArs = 350,
                CostoPorToneladaArs = 105,
                CostoPorHaUsd = 1.17m,
                CostoPorToneladaUsd = 0.35m,
                RendimientoPromedioHa = 3.325m,
                AnalisisSueloArs = 5000,
                AnalisisSueloUsd = 16.67m,
                CostoSiembrasArs = 50000,
                CostoSiembrasUsd = 166.67m,
                CostoRiegosArs = 20000,
                CostoRiegosUsd = 66.67m,
                CostoPulverizacionesArs = 30000,
                CostoPulverizacionesUsd = 100m,
                CostoCosechasArs = 40000,
                CostoCosechasUsd = 133.33m,
                CostoMonitoreosArs = 10000,
                CostoMonitoreosUsd = 33.33m,
                CostoFertilizantesArs = 80000,
                CostoFertilizantesUsd = 266.67m,
                CostoOtrasLaboresArs = 15000,
                CostoOtrasLaboresUsd = 50m,
                GastosTotalesArs = 250000,
                GastosTotalesUsd = 833.33m,
                GastosPorCategoriaJson = @"[{""Categoria"":""Fertilizantes"",""CostoArs"":80000,""CostoUsd"":266.67}]",
                LluviaAcumuladaTotal = 800,
                LluviasPorMesJson = @"[{""Mes"":""Enero"",""Lluvia"":50},{""Mes"":""Febrero"",""Lluvia"":45}]",
                ResumenPorCultivoJson = @"[{""NombreCultivo"":""Trigo"",""SuperficieHa"":500,""ToneladasProducidas"":1600}]",
                ResumenPorCampoJson = @"[{""NombreCampo"":""Campo Norte"",""SuperficieHa"":500,""ToneladasProducidas"":1600}]",
                ResumenPorLoteJson = @"[{""NombreLote"":""Lote A-1"",""SuperficieHa"":250,""ToneladasProducidas"":800}]"
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0); // El PDF debe tener contenido

            // Verificar que es un PDF válido (debe comenzar con el header PDF)
            var pdfHeader = new byte[] { 0x25, 0x50, 0x44, 0x46 }; // %PDF
            Assert.Equal(pdfHeader, result.Data.Take(4));
            var texto = ExtraerTexto(result.Data);
            Assert.Contains("CAMPAÑA", texto, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("2024", texto);
            Assert.Contains("SUPERFICIE", texto, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_DebeRetornarError_CuandoReporteNulo()
        {
            // Arrange
            ReporteCierreCampania reporte = null;

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.False(result.Success);
            Assert.NotNull(result.ErrorMessage);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_DebeGenerarPdfConDatosMinimos()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña Test",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now,
                FechaCreacion = DateTime.Now
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);
            Assert.Contains("CAMPAÑA TEST", ExtraerTexto(result.Data), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_DebeManejarDatosVacios()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now,
                FechaCreacion = DateTime.Now
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);
            Assert.NotEmpty(ExtraerTexto(result.Data));
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_DebeGenerarPdfConMuchosDatos()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2024",
                FechaInicio = DateTime.Now.AddMonths(-6),
                FechaFin = DateTime.Now,
                FechaCreacion = DateTime.Now,
                SuperficieTotalHa = 5000,
                ToneladasProducidas = 20160,
                CostoPorHaArs = 350,
                CostoPorToneladaArs = 87,
                CostoPorHaUsd = 1.17m,
                CostoPorToneladaUsd = 0.29m,
                RendimientoPromedioHa = 4.032m,
                GastosTotalesArs = 1750000,
                GastosTotalesUsd = 5833.33m,
                LluviaAcumuladaTotal = 1200
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);
            var texto = ExtraerTexto(result.Data);
            Assert.Contains("CAMPAÑA 2024", texto, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("5.000", texto); // superficie formateada es-AR
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_DebeManejarValoresNumericosExtremos()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña Test",
                FechaInicio = DateTime.Now,
                FechaFin = DateTime.Now,
                FechaCreacion = DateTime.Now,
                SuperficieTotalHa = decimal.MaxValue,
                ToneladasProducidas = decimal.MaxValue,
                CostoPorHaArs = decimal.MaxValue,
                CostoPorToneladaArs = decimal.MaxValue,
                CostoPorHaUsd = decimal.MaxValue,
                CostoPorToneladaUsd = decimal.MaxValue,
                RendimientoPromedioHa = decimal.MaxValue
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);
            Assert.NotEmpty(ExtraerTexto(result.Data));
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_DebeIncluirSeccionAcopio()
        {
            // Arrange
            var acopios = new List<ResumenAcopio>
            {
                new ResumenAcopio
                {
                    TipoAcopio = "Silo Bolsa",
                    Codigo = "SB-001",
                    Cultivo = "Soja",
                    Lote = "Lote A",
                    Campo = "Campo Norte",
                    Fecha = new DateTime(2026, 5, 10),
                    FechaIngreso = new DateTime(2026, 5, 12),
                    CantidadActualTn = 120.5m,
                    CapacidadTotalTn = 200m,
                    HumedadGrano = 13.5m,
                    Estado = "En uso",
                    Ubicacion = "Galpon 1",
                    CostoARS = 50000m,
                    CostoUSD = 40m,
                    Longitud = 50m,
                    Diametro = 2.5m,
                    FechaEmbolsado = new DateTime(2026, 5, 11)
                },
                new ResumenAcopio
                {
                    TipoAcopio = "Silo",
                    Codigo = "SI-001",
                    Cultivo = "Trigo",
                    Lote = "Lote B",
                    Campo = "Campo Norte",
                    Fecha = new DateTime(2026, 5, 15),
                    FechaIngreso = new DateTime(2026, 5, 15),
                    CantidadActualTn = 50m,
                    CapacidadTotalTn = 100m,
                    HumedadGrano = 12.5m,
                    Estado = "En uso",
                    Ubicacion = "Galpon 2",
                    CostoARS = 20000m,
                    CostoUSD = 15m,
                    TipoSilo = "Chapa",
                    Aireacion = true,
                    TemperaturaGrano = 22.5m
                },
                new ResumenAcopio
                {
                    TipoAcopio = "Planta Externa",
                    Codigo = "PE-002",
                    Cultivo = "Maiz",
                    Lote = "Lote C",
                    Campo = "Campo Sur",
                    Fecha = new DateTime(2026, 6, 2),
                    FechaIngreso = null,
                    CantidadActualTn = 80.5m,
                    CapacidadTotalTn = 200m,
                    HumedadGrano = 14m,
                    Estado = "Almacenado",
                    Ubicacion = "Planta Centro",
                    CostoARS = 30000m,
                    CostoUSD = 25m,
                    Empresa = "AgroPlanta",
                    NumeroContrato = "CTR-99",
                    TarifaAlmacenaje = 12.5m
                }
            };

            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2026",
                FechaInicio = new DateTime(2026, 1, 1),
                FechaFin = new DateTime(2026, 6, 30),
                FechaCreacion = new DateTime(2026, 6, 30),
                CostoAcopiosArs = 100000m,
                CostoAcopiosUsd = 80m,
                GastosPorCategoriaJson = "[]",
                ResumenPorCultivoJson = "[]",
                ResumenPorCampoJson = "[]",
                ResumenPorLoteJson = "[]",
                ResumenAcopioJson = JsonSerializer.Serialize(acopios)
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);
            var pdfHeader = new byte[] { 0x25, 0x50, 0x44, 0x46 }; // %PDF
            Assert.Equal(pdfHeader, result.Data.Take(4));

            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("ACOPIO", texto);
            Assert.Contains("SB-001", texto);
            Assert.Contains("SI-001", texto);
            Assert.Contains("PE-002", texto);
            Assert.Contains("Silo Bolsa", texto);
            Assert.Contains("Silo", texto);
            Assert.Contains("Planta Externa", texto);
            Assert.Contains("Soja", texto);
            Assert.Contains("Trigo", texto);
            Assert.Contains("Maiz", texto);
            Assert.Contains("Long.", texto);
            Assert.Contains("11/05/2026", texto);
            Assert.Contains("Chapa", texto);
            Assert.Contains("Aireación:", texto);
            Assert.Contains("Temp.", texto);
            Assert.Contains("AgroPlanta", texto);
            Assert.Contains("CTR-99", texto);
            Assert.Contains("02/06/2026", texto);

            // Totales formateados (cantidad, capacidad, ocupación y costos)
            var totalAlmacenado = 251.0m.ToString("N1");
            var capacidadTotal = 500.0m.ToString("N1");
            var ocupacion = $"{(251.0m / 500.0m) * 100:N1}%";
            var costoArs = $"${100000m:N0}";
            var costoUsd = $"US${80m:N2}";

            Assert.Contains(totalAlmacenado, texto);
            Assert.Contains(capacidadTotal, texto);
            Assert.Contains(ocupacion, texto);
            Assert.Contains(costoArs, texto);
            Assert.Contains(costoUsd, texto);

            // La sección de acopio debe quedar antes del footer
            var indiceSeccionAcopio = texto.IndexOf("ANÁLISIS DE ACOPIO");
            var indiceFooter = texto.IndexOf("Generado por");
            Assert.True(indiceSeccionAcopio >= 0, "No se encontró el título de la sección de acopio.");
            Assert.True(indiceFooter >= 0, "No se encontró el footer del PDF.");
            Assert.True(indiceSeccionAcopio < indiceFooter, "La sección de acopio debe quedar antes del footer.");
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_SinAcopios_DebeMostrarMensajeVacio()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2026",
                FechaInicio = new DateTime(2026, 1, 1),
                FechaFin = new DateTime(2026, 6, 30),
                FechaCreacion = new DateTime(2026, 6, 30),
                ResumenAcopioJson = "[]"
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);

            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("ACOPIO", texto);
            Assert.Contains("No se registraron acopios en la campaña.", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConAcopiosNulos_DebeMostrarMensajeVacio()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2026",
                FechaInicio = new DateTime(2026, 1, 1),
                FechaFin = new DateTime(2026, 6, 30),
                FechaCreacion = new DateTime(2026, 6, 30),
                ResumenAcopioJson = "[null]"
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);

            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("ACOPIO", texto);
            Assert.Contains("No se registraron acopios en la campaña.", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConJsonDeAcopioInvalido_DebeGenerarPdfIgualmente()
        {
            // Arrange
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2026",
                FechaInicio = new DateTime(2026, 1, 1),
                FechaFin = new DateTime(2026, 6, 30),
                FechaCreacion = new DateTime(2026, 6, 30),
                ResumenAcopioJson = "{invalido"
            };

            // Act
            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            // Assert
            Assert.True(result.Success);
            Assert.NotNull(result.Data);
            Assert.True(result.Data.Length > 0);
            var pdfHeader = new byte[] { 0x25, 0x50, 0x44, 0x46 }; // %PDF
            Assert.Equal(pdfHeader, result.Data.Take(4));

            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("ACOPIO", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_ConVentasReales_IncluyeSeccionDeIngresos()
        {
            var reporte = new ReporteCierreCampania
            {
                IdLicencia = 1,
                IdCampania = 1,
                NombreCampania = "Campaña 2026",
                FechaInicio = new DateTime(2026, 1, 1),
                FechaFin = new DateTime(2026, 6, 30),
                FechaCreacion = new DateTime(2026, 6, 30),
                MargenDisponible = false,
                MensajeMargen = "Sin precio configurado",
                CantidadVentas = 2,
                ToneladasVendidas = 25.5m,
                IngresoRealARS = 500000m,
                IngresoRealUSD = 500m,
                MargenRealARS = 490000m,
                MargenRealUSD = 490m,
                RentabilidadReal = 15.5m,
                ResumenPorCultivoJson = "[]",
                ResumenPorCampoJson = "[]",
                ResumenAcopioJson = "[]"
            };

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("INGRESOS REALES POR VENTAS DE GRANO", texto);
            Assert.Contains("Ventas registradas: 2", texto);
            Assert.Contains("15,5%", texto);

            reporte.RentabilidadReal = null;
            var resultSinRentabilidad = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);
            Assert.True(resultSinRentabilidad.Success);
            Assert.Contains("No calculada (costo cero)", ExtraerTextoCompleto(resultSinRentabilidad.Data!));
        }
    }
}
