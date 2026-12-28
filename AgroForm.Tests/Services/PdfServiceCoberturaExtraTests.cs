using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;

namespace AgroForm.Tests.Services
{
    public class PdfServiceCoberturaExtraTests
    {
        private readonly PdfService _pdfService = new();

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

        private static ReporteCierreCampania CrearReporteBase() => new()
        {
            IdLicencia = 1,
            IdCampania = 1,
            NombreCampania = "Campaña 2026",
            FechaInicio = new DateTime(2026, 1, 1),
            FechaFin = new DateTime(2026, 6, 30),
            FechaCreacion = new DateTime(2026, 6, 30),
            GastosPorCategoriaJson = "[]",
            ResumenPorCultivoJson = "[]",
            ResumenPorCampoJson = "[]",
            ResumenPorLoteJson = "[]",
            ResumenAcopioJson = "[]"
        };

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_PorCampoConLotesYPrecipitacion_IncluyeDetalleCompleto()
        {
            var campos = new List<ResumenCampo>
            {
                new()
                {
                    IdCampo = 1,
                    NombreCampo = "Campo Norte",
                    SuperficieHa = 100,
                    ToneladasProducidas = 350,
                    CostoTotalArs = 1000,
                    CostoTotalUsd = 10,
                    Lotes = new List<ResumenLote>
                    {
                        new()
                        {
                            NombreLote = "Lote A",
                            Cultivo = "Soja",
                            Epoca = "1era",
                            SuperficieHa = 50,
                            ToneladasProducidas = 200,
                            RendimientoHa = 4,
                            CostoTotalArs = 500,
                            CostoTotalUsd = 5
                        },
                        new()
                        {
                            NombreLote = "Lote B",
                            Cultivo = null,
                            Epoca = null,
                            SuperficieHa = 50,
                            ToneladasProducidas = 0,
                            RendimientoHa = 0,
                            CostoTotalArs = 0,
                            CostoTotalUsd = 0
                        }
                    }
                },
                new()
                {
                    IdCampo = 2,
                    NombreCampo = "Campo Sur",
                    SuperficieHa = 20,
                    ToneladasProducidas = 50,
                    CostoTotalArs = 200,
                    CostoTotalUsd = 2,
                    Lotes = new List<ResumenLote>()
                }
            };
            var lluvias = new List<ResumenClima>
            {
                new() { IdCampo = 1, Mes = "1-2026", Lluvia = 50 },
                new() { IdCampo = 1, Mes = "12-2026", Lluvia = 80 },
                new() { IdCampo = 1, Mes = "13-2026", Lluvia = 10 },
                new() { IdCampo = 1, Mes = "Abril-2026", Lluvia = 20 },
                new() { IdCampo = 1, Mes = "Solo", Lluvia = 5 },
                new() { IdCampo = 1, Mes = "E", Lluvia = 1 }
            };
            var reporte = CrearReporteBase();
            reporte.ResumenPorCampoJson = JsonSerializer.Serialize(campos);
            reporte.LluviasPorMesJson = JsonSerializer.Serialize(lluvias);

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, result.Data!.Take(4));
            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("ANÁLISIS POR CAMPOS Y LOTES", texto);
            Assert.Contains("CAMPO NORTE", texto);
            Assert.Contains("CAMPO SUR", texto);
            Assert.Contains("Lote A", texto);
            Assert.Contains("Soja", texto);
            Assert.Contains("1era", texto);
            Assert.Contains("Sin cultivo", texto);
            Assert.Contains("No hay lotes registrados", texto);
            Assert.Contains("PRECIPITACIÓN MENSUAL", texto);
            Assert.Contains("Ene", texto);
            Assert.Contains("Dic", texto);
            Assert.Contains("PROM", texto);
            Assert.Contains("Valores en milímetros (mm)", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_LluviasJsonInvalidoONulo_OmitePrecipitacionSinError()
        {
            var campos = new List<ResumenCampo>
            {
                new()
                {
                    IdCampo = 1,
                    NombreCampo = "Campo Seco",
                    SuperficieHa = 10,
                    Lotes = new List<ResumenLote>()
                }
            };
            var reporteInvalido = CrearReporteBase();
            reporteInvalido.ResumenPorCampoJson = JsonSerializer.Serialize(campos);
            reporteInvalido.LluviasPorMesJson = "{invalido";

            var resultInvalido = await _pdfService.GenerarPdfCierreCampaniaAsync(reporteInvalido);

            Assert.True(resultInvalido.Success, resultInvalido.ErrorMessage);
            var textoInvalido = ExtraerTextoCompleto(resultInvalido.Data!);
            Assert.Contains("CAMPO SECO", textoInvalido);
            Assert.DoesNotContain("PRECIPITACIÓN MENSUAL", textoInvalido);

            var reporteNulo = CrearReporteBase();
            reporteNulo.ResumenPorCampoJson = JsonSerializer.Serialize(campos);
            reporteNulo.LluviasPorMesJson = "null";

            var resultNulo = await _pdfService.GenerarPdfCierreCampaniaAsync(reporteNulo);

            Assert.True(resultNulo.Success, resultNulo.ErrorMessage);
            Assert.DoesNotContain("PRECIPITACIÓN MENSUAL", ExtraerTextoCompleto(resultNulo.Data!));
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_GastosMixtosYVacios_MuestraCategoriasYTotalOMensaje()
        {
            var gastos = new List<ResumenGasto>
            {
                new() { Categoria = "Fertilizantes", CostoArs = 80000, CostoUsd = 267 },
                new() { Categoria = "Combustible", CostoArs = 0, CostoUsd = 10 },
                new() { Categoria = "Otros", CostoArs = 15000, CostoUsd = 0 },
                new() { Categoria = "Sin monto", CostoArs = 0, CostoUsd = 0 }
            };
            var reporte = CrearReporteBase();
            reporte.GastosPorCategoriaJson = JsonSerializer.Serialize(gastos);
            reporte.GastosTotalesArs = 95000;
            reporte.GastosTotalesUsd = 277;

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("DISTRIBUCIÓN DE GASTOS", texto);
            Assert.Contains("Fertilizantes", texto);
            Assert.Contains("Combustible", texto);
            Assert.Contains("Otros", texto);
            Assert.Contains($"US${10m:N2}", texto);
            Assert.Contains($"${15000m:N0}", texto);
            Assert.Contains("TOTAL GASTOS", texto);
            Assert.Contains($"${95000m:N0}", texto);
            Assert.Contains($"US${277m:N2}", texto);
            Assert.True(texto.IndexOf("Fertilizantes", StringComparison.Ordinal) <
                        texto.IndexOf("Otros", StringComparison.Ordinal));

            var reporteVacio = CrearReporteBase();
            reporteVacio.GastosPorCategoriaJson = JsonSerializer.Serialize(new List<ResumenGasto>
            {
                new() { Categoria = "Sin monto", CostoArs = 0, CostoUsd = 0 }
            });

            var resultVacio = await _pdfService.GenerarPdfCierreCampaniaAsync(reporteVacio);

            Assert.True(resultVacio.Success, resultVacio.ErrorMessage);
            var textoVacio = ExtraerTextoCompleto(resultVacio.Data!);
            Assert.Contains("No se registraron gastos administrativos", textoVacio);
            Assert.DoesNotContain("TOTAL GASTOS", textoVacio);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_AcopiosConDatosNulosYVacios_ManejaGuionesYDetalle()
        {
            var acopios = new List<ResumenAcopio>
            {
                new()
                {
                    TipoAcopio = "Silo Bolsa",
                    Codigo = "  ",
                    Cultivo = "",
                    Lote = " ",
                    Fecha = default,
                    FechaIngreso = null,
                    CantidadActualTn = null,
                    CapacidadTotalTn = null,
                    HumedadGrano = null,
                    Estado = "",
                    Ubicacion = "",
                    CostoARS = 0,
                    CostoUSD = 0,
                    Longitud = null,
                    Diametro = null,
                    FechaEmbolsado = null
                },
                new()
                {
                    TipoAcopio = "Silo",
                    Codigo = "SILO-1",
                    Cultivo = "Trigo",
                    Lote = "L1",
                    Fecha = new DateTime(2026, 5, 1),
                    FechaIngreso = null,
                    CantidadActualTn = 10,
                    CapacidadTotalTn = 0,
                    HumedadGrano = 13,
                    Estado = "En uso",
                    Ubicacion = "Galpón",
                    CostoARS = 100,
                    CostoUSD = 0,
                    TipoSilo = "",
                    Aireacion = false,
                    TemperaturaGrano = null
                },
                new()
                {
                    TipoAcopio = "Planta Externa",
                    Codigo = "PE-1",
                    Cultivo = "Maíz",
                    Lote = "L2",
                    Fecha = new DateTime(2026, 6, 1),
                    FechaIngreso = null,
                    CantidadActualTn = 5,
                    CapacidadTotalTn = 10,
                    HumedadGrano = null,
                    Estado = "Almacenado",
                    Ubicacion = "",
                    CostoARS = 0,
                    CostoUSD = 0,
                    Empresa = "",
                    NumeroContrato = "",
                    TarifaAlmacenaje = null
                }
            };
            var reporte = CrearReporteBase();
            reporte.ResumenAcopioJson = JsonSerializer.Serialize(acopios);

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            var texto = ExtraerTextoCompleto(result.Data!);
            Assert.Contains("ANÁLISIS DE ACOPIO", texto);
            Assert.Contains("DETALLE DE ACOPIOS", texto);
            Assert.Contains("Silo Bolsa", texto);
            Assert.Contains("SILO-1", texto);
            Assert.Contains("Aireación: No", texto);
            Assert.Contains("Galpón", texto);
            Assert.Contains("PE-1", texto);
            Assert.Contains("Maíz", texto);
            Assert.Contains($"{50m:N1}%", texto);
            Assert.Contains($"{150m:N1}%", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_MarcaConColoresClaros_UsaContrasteOscuroYGeneraPdf()
        {
            var marca = new MarcaAsesor
            {
                NombreComercial = "Asesor Claro",
                ColorPrimario = "#999999",
                ColorSecundario = "#AAAAAA",
                TextoPie = "Pie claro"
            };

            Assert.Equal("#999999", MarcaAsesorBranding.NormalizarColorHexVisual(marca.ColorPrimario));
            Assert.Equal("#1F2933", MarcaAsesorBranding.ObtenerColorTextoContraste("#999999"));

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(CrearReporteBase(), marca);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, result.Data!.Take(4));
            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("Asesor Claro", texto);
            Assert.Contains("Pie claro", texto);
        }

        [Fact]
        public async Task GenerarPdfCierreCampaniaAsync_CultivosConDenominadoresCeroYCostosNegativos_ManejaFormulas()
        {
            var cultivos = new List<ResumenCultivo>
            {
                new()
                {
                    NombreCultivo = "Cero",
                    SuperficieHa = 0,
                    ToneladasProducidas = 0,
                    CostoTotalArs = 100,
                    CostoTotalUsd = 10,
                    RendimientoHa = 0
                },
                new()
                {
                    NombreCultivo = "Normal",
                    SuperficieHa = 10,
                    ToneladasProducidas = 5,
                    CostoTotalArs = 500,
                    CostoTotalUsd = 50,
                    RendimientoHa = 0.5m
                }
            };
            var reporte = CrearReporteBase();
            reporte.ResumenPorCultivoJson = JsonSerializer.Serialize(cultivos);
            reporte.CostoSiembrasArs = 100;
            reporte.CostoRiegosArs = -100;

            var result = await _pdfService.GenerarPdfCierreCampaniaAsync(reporte);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(new byte[] { 0x25, 0x50, 0x44, 0x46 }, result.Data!.Take(4));
            var texto = ExtraerTextoCompleto(result.Data);
            Assert.Contains("ANÁLISIS POR CULTIVO", texto);
            Assert.Contains("CERO", texto);
            Assert.Contains("NORMAL", texto);
            Assert.Contains("DISTRIBUCIÓN DE COSTOS OPERATIVOS", texto);
        }
    }
}
