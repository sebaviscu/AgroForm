using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Business.Services;
using iText.IO.Font.Constants;
using iText.IO.Image;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Draw;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;
using System.Text.Json;

namespace AgroForm.Business.Services
{
    public class PdfService : IPdfService
    {
        private static readonly Color ColorPrimarioDefecto = new DeviceRgb(44, 62, 80);    // Gris oscuro
        private static readonly Color ColorSecundarioDefecto = new DeviceRgb(52, 73, 94);  // Gris medio
        private static readonly Color ColorAcentoDefecto = new DeviceRgb(26, 82, 118);     // Azul oscuro
        private static readonly Color ColorTextoContrasteOscuro = new DeviceRgb(31, 41, 51);

        private Color _colorPrimario = ColorPrimarioDefecto;
        private Color _colorSecundario = ColorSecundarioDefecto;
        private Color _colorAcento = ColorAcentoDefecto;
        private Color _colorTextoContrastePrimario = ColorConstants.WHITE;
        private Color _colorTextoContrasteSecundario = ColorConstants.WHITE;
        private readonly Color _colorTexto = new DeviceRgb(44, 62, 80);       // Texto oscuro
        private readonly Color _colorFondo = new DeviceRgb(248, 249, 250);    // Gris claro
        private readonly Color _colorBorde = new DeviceRgb(189, 195, 199);    // Gris borde

        public async Task<OperationResult<byte[]>> GenerarPdfCierreCampaniaAsync(ReporteCierreCampania reporte)
        {
            return await GenerarPdfCierreCampaniaAsync(reporte, null);
        }

        public async Task<OperationResult<byte[]>> GenerarPdfCierreCampaniaAsync(ReporteCierreCampania reporte, MarcaAsesor? marca)
        {
            try
            {
                AplicarColoresMarca(marca);

                using var memoryStream = new MemoryStream();
                var writer = new PdfWriter(memoryStream);
                var pdf = new PdfDocument(writer);
                var document = new Document(pdf, PageSize.A4);

                // Configurar márgenes es
                document.SetMargins(20, 25, 20, 30);

                // Agregar secciones
                AgregarHeader(document, reporte, marca);
                AgregarIndicadoresPrincipales(document, reporte);
                AgregarResumenMargen(document, reporte);

                AgregarDatosPorCultivo(document, reporte);
                AgregarDistribucionCostos(document, reporte);

                document.Add(new AreaBreak(AreaBreakType.NEXT_PAGE));

                AgregarDistribucionGastos(document, reporte);
                AgregarDatosPorCampoYLotes(document, reporte);
                AgregarSeccionAcopio(document, reporte);

                AgregarFooter(document, marca);

                document.Close();

                return OperationResult<byte[]>.SuccessResult(memoryStream.ToArray());
            }
            catch (Exception)
            {
                return OperationResult<byte[]>.Failure("No se pudo generar el PDF.", "PDF_ERROR");
            }
            finally
            {
                RestablecerColoresPorDefecto();
            }
        }

        private void AplicarColoresMarca(MarcaAsesor? marca)
        {
            var primarioHex = MarcaAsesorBranding.NormalizarColorHexVisual(marca?.ColorPrimario);
            var secundarioHex = MarcaAsesorBranding.NormalizarColorHexVisual(marca?.ColorSecundario);

            _colorPrimario = ParsearColorHex(primarioHex) ?? ColorPrimarioDefecto;
            _colorSecundario = ParsearColorHex(secundarioHex) ?? ColorSecundarioDefecto;
            _colorAcento = ParsearColorHex(primarioHex) ?? ColorAcentoDefecto;

            _colorTextoContrastePrimario = primarioHex != null
                && !string.Equals(MarcaAsesorBranding.ObtenerColorTextoContraste(primarioHex), "#FFFFFF", StringComparison.Ordinal)
                    ? ColorTextoContrasteOscuro
                    : ColorConstants.WHITE;
            _colorTextoContrasteSecundario = secundarioHex != null
                && !string.Equals(MarcaAsesorBranding.ObtenerColorTextoContraste(secundarioHex), "#FFFFFF", StringComparison.Ordinal)
                    ? ColorTextoContrasteOscuro
                    : ColorConstants.WHITE;
        }

        private void RestablecerColoresPorDefecto()
        {
            _colorPrimario = ColorPrimarioDefecto;
            _colorSecundario = ColorSecundarioDefecto;
            _colorAcento = ColorAcentoDefecto;
            _colorTextoContrastePrimario = ColorConstants.WHITE;
            _colorTextoContrasteSecundario = ColorConstants.WHITE;
        }

        /// <summary>
        /// Parsea un color hexadecimal de marca (#RRGGBB ya normalizado) a un
        /// DeviceRgb de iText. Ante cualquier valor inválido devuelve null para
        /// que el llamador use el color por defecto de RindeCampo.
        /// </summary>
        internal static DeviceRgb? ParsearColorHex(string? valor)
        {
            try
            {
                var hex = MarcaAsesorBranding.NormalizarColorHexVisual(valor);
                if (hex == null)
                    return null;

                var r = Convert.ToInt32(hex.Substring(1, 2), 16);
                var g = Convert.ToInt32(hex.Substring(3, 2), 16);
                var b = Convert.ToInt32(hex.Substring(5, 2), 16);
                return new DeviceRgb(r, g, b);
            }
            catch (Exception)
            {
                // Un color inválido nunca debe impedir generar el PDF.
                return null;
            }
        }

        internal static (string Primario, string Secundario) ResolverColoresHexMarca(MarcaAsesor? marca)
        {
            var primario = MarcaAsesorBranding.NormalizarColorHexVisual(marca?.ColorPrimario) ?? "#2C3E50";
            var secundario = MarcaAsesorBranding.NormalizarColorHexVisual(marca?.ColorSecundario) ?? "#34495E";
            return (primario, secundario);
        }

        private void AgregarHeader(Document document, ReporteCierreCampania reporte, MarcaAsesor? marca)
        {
            if (marca != null)
                AgregarMarcaHeader(document, marca);

            var headerTable = new Table(1)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(0);

            var headerCell = new Cell()
                .SetBorder(Border.NO_BORDER)
                .SetTextAlignment(TextAlignment.CENTER);

            var titleFont = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);
            var subtitleFont = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);

            // Título principal
            var mainTitle = new Paragraph($"INFORME DE CIERRE {reporte.NombreCampania.ToUpper()}")
                .SetFont(titleFont)
                .SetFontSize(16)
                .SetFontColor(_colorPrimario)
                .SetMarginBottom(0);
            headerCell.Add(mainTitle);

            // Período
            var period = new Paragraph($"Período: {reporte.FechaInicio:MM/yyyy} al {reporte.FechaFin:MM/yyyy}")
                .SetFont(subtitleFont)
                .SetFontSize(10)
                .SetFontColor(_colorSecundario);
            headerCell.Add(period);

            headerTable.AddCell(headerCell);
            document.Add(headerTable);
        }

        private void AgregarMarcaHeader(Document document, MarcaAsesor marca)
        {
            var nombre = string.IsNullOrWhiteSpace(marca.NombreComercial) ? null : marca.NombreComercial.Trim();
            var contacto = string.Join(" · ", new[] { marca.EmailContacto, marca.TelefonoContacto }
                .Where(valor => !string.IsNullOrWhiteSpace(valor))
                .Select(valor => valor!.Trim()));
            var logo = CrearImagenLogo(marca);

            var hayTexto = nombre != null || contacto.Length > 0;
            if (!hayTexto && logo == null)
                return;

            var columnas = logo != null && hayTexto ? 2 : 1;
            var marcaTable = new Table(columnas)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(8);

            if (logo != null)
            {
                marcaTable.AddCell(new Cell()
                    .SetBorder(Border.NO_BORDER)
                    .SetVerticalAlignment(VerticalAlignment.MIDDLE)
                    .SetPaddingRight(12)
                    .Add(logo));
            }

            if (hayTexto)
            {
                var textoCell = new Cell()
                    .SetBorder(Border.NO_BORDER)
                    .SetVerticalAlignment(VerticalAlignment.MIDDLE);

                if (nombre != null)
                {
                    textoCell.Add(new Paragraph(nombre)
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                        .SetFontSize(13)
                        .SetFontColor(_colorPrimario)
                        .SetMarginBottom(0));
                }

                if (contacto.Length > 0)
                {
                    textoCell.Add(new Paragraph(contacto)
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                        .SetFontSize(9)
                        .SetFontColor(_colorSecundario));
                }

                marcaTable.AddCell(textoCell);
            }

            document.Add(marcaTable);
        }

        private static iText.Layout.Element.Image? CrearImagenLogo(MarcaAsesor marca)
        {
            if (marca.LogoContenido is not { Length: > 0 } contenido)
                return null;

            // Defensa en profundidad para logos preexistentes en base: se
            // revalida formato y dimensiones reales antes de decodificar.
            if (!MarcaAsesorService.TryDetectarFormatoImagen(contenido, out var contentType, out _)
                || !ImagenDimensionValidator.TryValidarDimensiones(
                    contenido,
                    contentType,
                    MarcaAsesorService.MaxDimensionLogoLado,
                    out _,
                    out _))
            {
                return null;
            }

            try
            {
                var imageData = ImageDataFactory.Create(contenido);
                return new iText.Layout.Element.Image(imageData)
                    .SetWidth(70)
                    .SetAutoScale(true);
            }
            catch (Exception)
            {
                // Un logo inválido no debe impedir generar el PDF.
                return null;
            }
        }

        private void AgregarIndicadoresPrincipales(Document document, ReporteCierreCampania reporte)
        {
            var sectionTitle = CrearTituloSeccion("INDICADORES");
            document.Add(sectionTitle);

            var indicadoresTable = new Table(3)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(10)
                .SetBackgroundColor(_colorFondo)
                .SetPadding(10);

            // Métricas operativas
            indicadoresTable.AddCell(CrearCeldaResumen($"{reporte.SuperficieTotalHa:N1} ha", "Superficie Total"));
            indicadoresTable.AddCell(CrearCeldaResumen($"{reporte.ToneladasProducidas:N0} Tn", "Producción Total"));
            indicadoresTable.AddCell(CrearCeldaResumen($"{reporte.RendimientoPromedioHa:N1} Tn/ha", "Rendimiento Promedio"));

            document.Add(indicadoresTable);

            // Segunda fila - Costos por unidad
            var costosTable = new Table(3)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(0)
                .SetBackgroundColor(_colorFondo)
                .SetPadding(15);

            // Inversión Total con ambas monedas
            var inversionContent = new Div()
                .Add(new Paragraph($"${reporte.CostoTotalArs:N0}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(11)
                    .SetFontColor(_colorPrimario)
                    .SetMarginBottom(2))
                .Add(new Paragraph($"US${reporte.CostoTotalUsd:N2}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario));

            var inversionCell = new Cell()
                .Add(inversionContent)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetBorder(Border.NO_BORDER)
                .SetPadding(5)
                .Add(new Paragraph("Costo Total")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(8)
                    .SetFontColor(_colorSecundario)
                    .SetMarginTop(4));

            costosTable.AddCell(inversionCell);

            // Costo por Hectárea
            var costoHaContent = new Div()
                .Add(new Paragraph($"${reporte.CostoPorHaArs:N0}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(11)
                    .SetFontColor(_colorPrimario)
                    .SetMarginBottom(2))
                .Add(new Paragraph($"US${reporte.CostoPorHaUsd:N2}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario));

            var costoHaCell = new Cell()
                .Add(costoHaContent)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetBorder(Border.NO_BORDER)
                .SetPadding(5)
                .Add(new Paragraph("Costo por Hectárea")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(8)
                    .SetFontColor(_colorSecundario)
                    .SetMarginTop(4));

            costosTable.AddCell(costoHaCell);

            // Costo por Tonelada
            var costoTnContent = new Div()
                .Add(new Paragraph($"${reporte.CostoPorToneladaArs:N0}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(11)
                    .SetFontColor(_colorPrimario)
                    .SetMarginBottom(2))
                .Add(new Paragraph($"US${reporte.CostoPorToneladaUsd:N2}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario));

            var costoTnCell = new Cell()
                .Add(costoTnContent)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetBorder(Border.NO_BORDER)
                .SetPadding(5)
                .Add(new Paragraph("Costo por Tonelada")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(8)
                    .SetFontColor(_colorSecundario)
                    .SetMarginTop(4));

            costosTable.AddCell(costoTnCell);

            document.Add(costosTable);
        }

        private void AgregarResumenMargen(Document document, ReporteCierreCampania reporte)
        {
            document.Add(CrearTituloSeccion("MARGEN Y RENTABILIDAD"));

            if (reporte.MargenDisponible)
            {
                var rentabilidad = reporte.RentabilidadProyectada.HasValue
                    ? $"{reporte.RentabilidadProyectada.Value:N1}%"
                    : "No calculada (costo cero)";

                var margenTable = new Table(3)
                    .SetWidth(UnitValue.CreatePercentValue(100))
                    .SetMarginBottom(10)
                    .SetBackgroundColor(_colorFondo)
                    .SetPadding(10);

                margenTable.AddCell(CrearCeldaResumen(
                    $"${reporte.MargenBrutoARS.GetValueOrDefault():N0}", "Margen Bruto ARS"));
                margenTable.AddCell(CrearCeldaResumen(
                    $"US${reporte.MargenBrutoUSD.GetValueOrDefault():N2}", "Margen Bruto USD"));
                margenTable.AddCell(CrearCeldaResumen(rentabilidad, "Rentabilidad"));

                document.Add(margenTable);
            }
            else
            {
                var mensaje = string.IsNullOrWhiteSpace(reporte.MensajeMargen)
                    ? "Sin precio configurado para calcular el margen."
                    : reporte.MensajeMargen!;

                var aviso = new Paragraph($"Margen no disponible: {mensaje}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario)
                    .SetBackgroundColor(_colorFondo)
                    .SetPadding(8)
                    .SetMarginBottom(10);
                document.Add(aviso);
            }

            if (reporte.CantidadVentas > 0 && reporte.IngresoRealARS.HasValue)
            {
                var rentabilidadReal = reporte.RentabilidadReal.HasValue
                    ? $"{reporte.RentabilidadReal.Value:N1}%"
                    : "No calculada (costo cero)";

                document.Add(CrearTituloSeccion("INGRESOS REALES POR VENTAS DE GRANO"));
                var realTable = new Table(4)
                    .SetWidth(UnitValue.CreatePercentValue(100))
                    .SetMarginBottom(6)
                    .SetBackgroundColor(_colorFondo)
                    .SetPadding(10);

                realTable.AddCell(CrearCeldaResumen(
                    $"${reporte.IngresoRealARS.GetValueOrDefault():N0}", "Ingreso real ARS"));
                realTable.AddCell(CrearCeldaResumen(
                    $"US${reporte.IngresoRealUSD.GetValueOrDefault():N2}", "Ingreso real USD"));
                realTable.AddCell(CrearCeldaResumen(
                    $"${reporte.MargenRealARS.GetValueOrDefault():N0}", "Margen real ARS"));
                realTable.AddCell(CrearCeldaResumen(
                    $"US${reporte.MargenRealUSD.GetValueOrDefault():N2}", "Margen real USD"));
                document.Add(realTable);

                var detalleVentas = new Paragraph(
                    $"Ventas registradas: {reporte.CantidadVentas} · Toneladas vendidas: {reporte.ToneladasVendidas:N2} · Rentabilidad real: {rentabilidadReal}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario)
                    .SetMarginBottom(10);
                document.Add(detalleVentas);
            }
        }

        private void AgregarDistribucionCostos(Document document, ReporteCierreCampania reporte)
        {
            var sectionTitle = CrearTituloSeccion("DISTRIBUCIÓN DE COSTOS OPERATIVOS");
            document.Add(sectionTitle);

            var costosTable = new Table(new float[] { 3, 2, 2, 1 })
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(5);

            // Header de la tabla
            costosTable.AddCell(CrearCeldaHeader("LABORES"));
            costosTable.AddCell(

            new Cell(1, 2)
                .Add(new Paragraph("COSTO")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(9)
                    .SetFontColor(_colorTextoContrastePrimario))
                .SetBackgroundColor(_colorPrimario)
                .SetPadding(8)
                .SetTextAlignment(TextAlignment.CENTER));



            costosTable.AddCell(CrearCeldaHeader("PARTICIPACIÓN"));

            // Datos de costos
            var costos = new[]
            {
                new { Nombre = "Cosechas", Ars = reporte.CostoCosechasArs, Usd = reporte.CostoCosechasUsd },
                new { Nombre = "Siembras", Ars = reporte.CostoSiembrasArs, Usd = reporte.CostoSiembrasUsd },
                new { Nombre = "Fertilizantes", Ars = reporte.CostoFertilizantesArs, Usd = reporte.CostoFertilizantesUsd },
                new { Nombre = "Riegos", Ars = reporte.CostoRiegosArs, Usd = reporte.CostoRiegosUsd },
                new { Nombre = "Pulverizaciones", Ars = reporte.CostoPulverizacionesArs, Usd = reporte.CostoPulverizacionesUsd },
                new { Nombre = "Análisis de Suelo", Ars = reporte.AnalisisSueloArs, Usd = reporte.AnalisisSueloUsd },
                new { Nombre = "Monitoreos", Ars = reporte.CostoMonitoreosArs, Usd = reporte.CostoMonitoreosUsd },
                new { Nombre = "Otras Labores", Ars = reporte.CostoOtrasLaboresArs, Usd = reporte.CostoOtrasLaboresUsd },
                new { Nombre = "Acopio", Ars = reporte.CostoAcopiosArs, Usd = reporte.CostoAcopiosUsd }
            };

            foreach (var costo in costos)
            {
                if (costo.Ars > 0)
                {
                    var porcentaje = reporte.CostoTotalArs > 0 ? (costo.Ars / reporte.CostoTotalArs) * 100 : 0;

                    costosTable.AddCell(CrearCeldaDatos(costo.Nombre));
                    costosTable.AddCell(CrearCeldaDatos($"${costo.Ars:N0}", TextAlignment.RIGHT));
                    costosTable.AddCell(CrearCeldaDatos($"US${costo.Usd:N2}", TextAlignment.RIGHT));
                    costosTable.AddCell(CrearCeldaDatos($"{porcentaje:N1}%", TextAlignment.RIGHT));
                }
            }

            // Total
            costosTable.AddCell(CrearCeldaTotal("TOTAL GENERAL"));
            costosTable.AddCell(CrearCeldaTotal($"${reporte.CostoTotalArs:N0}", TextAlignment.RIGHT));
            costosTable.AddCell(CrearCeldaTotal($"US${reporte.CostoTotalUsd:N2}", TextAlignment.RIGHT));
            costosTable.AddCell(CrearCeldaTotal("100%", TextAlignment.RIGHT));

            document.Add(costosTable);
        }

        private void AgregarDatosPorCultivo(Document document, ReporteCierreCampania reporte)
        {
            try
            {
                var cultivos = JsonSerializer.Deserialize<List<ResumenCultivo>>(reporte.ResumenPorCultivoJson);
                if (cultivos == null || !cultivos.Any()) return;

                var sectionTitle = CrearTituloSeccion("ANÁLISIS POR CULTIVO");
                document.Add(sectionTitle);

                // Mantener 3 columnas (3 cultivos por fila)
                var mainTable = new Table(3)
                    .SetWidth(UnitValue.CreatePercentValue(100))
                    .SetMarginBottom(0);

                for (int i = 0; i < cultivos.Count; i++)
                {
                    var cultivo = cultivos[i];

                    // Calcular métricas adicionales
                    var costoPorTnArs = cultivo.ToneladasProducidas > 0 ?
                        cultivo.CostoTotalArs / cultivo.ToneladasProducidas : 0;
                    var costoPorTnUsd = cultivo.ToneladasProducidas > 0 ?
                        cultivo.CostoTotalUsd / cultivo.ToneladasProducidas : 0;
                    var costoPorHaArs = cultivo.SuperficieHa > 0 ?
                        cultivo.CostoTotalArs / cultivo.SuperficieHa : 0;
                    var costoPorHaUsd = cultivo.SuperficieHa > 0 ?
                        cultivo.CostoTotalUsd / cultivo.SuperficieHa : 0;

                    // Crear tarjeta individual para cada cultivo
                    var cultivoCard = new Table(1)
                        .SetWidth(UnitValue.CreatePercentValue(100))
                        .SetMargin(5)
                        .SetBackgroundColor(_colorFondo)
                        .SetPadding(12)
                        .SetBorder(new SolidBorder(_colorBorde, 1))
                        .SetBorderRadius(new BorderRadius(4));

                    // Header del cultivo
                    var headerCell = new Cell()
                        .Add(new Paragraph(cultivo.NombreCultivo.ToUpper())
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                            .SetFontSize(10)
                            .SetFontColor(_colorPrimario))
                        .SetBorderBottom(new SolidBorder(_colorPrimario, 1))
                        .SetPaddingBottom(8)
                        .SetTextAlignment(TextAlignment.CENTER)
                        .SetMarginBottom(5);
                    cultivoCard.AddCell(headerCell);

                    // Métricas del cultivo en tabla 2x2
                    var metricsTable = new Table(2)
                        .SetWidth(UnitValue.CreatePercentValue(100))
                        .SetMarginTop(5);

                    // Fila 1: Superficie y Producción
                    metricsTable.AddCell(CrearCeldaCultivoCompacta("Superficie", $"{cultivo.SuperficieHa:N1} ha"));
                    metricsTable.AddCell(CrearCeldaCultivoCompacta("Producción", $"{cultivo.ToneladasProducidas:N1} Tn"));

                    // Fila 2: Rendimiento y Costo por Tonelada
                    metricsTable.AddCell(CrearCeldaCultivoCompacta("Rendimiento", $"{cultivo.RendimientoHa:N1} Tn/ha"));
                    metricsTable.AddCell(CrearCeldaCultivoCompacta("Inversión", CrearTablaInversionCompacta(cultivo.CostoTotalArs, cultivo.CostoTotalUsd, "Inversión")));

                    // Fila 3: Inversión Total
                    metricsTable.AddCell(CrearCeldaCultivoCompacta("Costo/Tn", CrearTablaInversionCompacta(costoPorTnArs, costoPorTnUsd, "Costo/Tn")));
                    metricsTable.AddCell(CrearCeldaCultivoCompacta("Costo/ha", CrearTablaInversionCompacta(costoPorHaArs, costoPorHaUsd, "Costo/ha")));

                    cultivoCard.AddCell(new Cell().Add(metricsTable).SetBorder(Border.NO_BORDER));

                    // Agregar la tarjeta a la tabla principal
                    var containerCell = new Cell()
                        .Add(cultivoCard)
                        .SetBorder(Border.NO_BORDER)
                        .SetPadding(3);

                    mainTable.AddCell(containerCell);

                    // Si es el último cultivo y no completa una fila, agregar celdas vacías
                    if (i == cultivos.Count - 1)
                    {
                        int remainingCells = 3 - ((i + 1) % 3);
                        if (remainingCells < 3) // Solo si no está completa la fila
                        {
                            for (int j = 0; j < remainingCells; j++)
                            {
                                mainTable.AddCell(new Cell().SetBorder(Border.NO_BORDER));
                            }
                        }
                    }
                }

                document.Add(mainTable);
            }
            catch (Exception)
            {
                // Si hay error en la deserialización, omitir esta sección
            }
        }

        private Table CrearTablaInversionCompacta(decimal valorArs, decimal valorUsd, string titulo)
        {
            // Tabla apilada: ARS arriba, USD abajo
            var tablaContenedora = new Table(1)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetBorder(Border.NO_BORDER)
                .SetHorizontalAlignment(HorizontalAlignment.CENTER);

            // Número ARS (arriba)
            tablaContenedora.AddCell(new Cell()
                .SetBorder(Border.NO_BORDER)
                .SetPadding(0)
                .SetPaddingBottom(1)
                .SetTextAlignment(TextAlignment.CENTER)
                .Add(new Paragraph($"${valorArs:N0}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(7)
                    .SetFontColor(_colorPrimario)));

            // Número USD (abajo)
            tablaContenedora.AddCell(new Cell()
                .SetBorder(Border.NO_BORDER)
                .SetPadding(0)
                .SetPaddingTop(1)
                .SetTextAlignment(TextAlignment.CENTER)
                .Add(new Paragraph($"US${valorUsd:N2}")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(7)
                    .SetFontColor(_colorPrimario)));

            return tablaContenedora;
        }

        private Cell CrearCeldaCultivoCompacta(string titulo, string valor)
        {
            return new Cell()
                .SetPadding(2)
                .SetBorder(Border.NO_BORDER)
                .Add(new Paragraph(titulo)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(7)
                    .SetFontColor(ColorConstants.DARK_GRAY))
                .Add(new Paragraph(valor)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(8))
                .SetTextAlignment(TextAlignment.CENTER);
        }

        private Cell CrearCeldaCultivoCompacta(string titulo, Table tablaValor)
        {
            return new Cell()
                .SetPadding(2)
                .SetBorder(Border.NO_BORDER)
                .Add(new Paragraph(titulo)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(7)
                    .SetFontColor(ColorConstants.DARK_GRAY))
                .Add(tablaValor)
                .SetTextAlignment(TextAlignment.CENTER);
        }

        private void AgregarDatosPorCampoYLotes(Document document, ReporteCierreCampania reporte)
        {
            try
            {
                var campos = JsonSerializer.Deserialize<List<ResumenCampo>>(reporte.ResumenPorCampoJson);
                if (campos == null || !campos.Any()) return;

                // Cargar datos climáticos
                var lluviasPorCampo = ObtenerLluviasPorCampo(reporte);

                var sectionTitle = CrearTituloSeccion("ANÁLISIS POR CAMPOS Y LOTES");
                document.Add(sectionTitle);

                foreach (var campo in campos)
                {
                    // Obtener datos climáticos para este campo
                    var lluviasCampo = lluviasPorCampo.ContainsKey(campo.IdCampo) ? lluviasPorCampo[campo.IdCampo] : new List<ResumenClima>();
                    var promedioMensual = lluviasCampo.Any() ? lluviasCampo.Average(l => l.Lluvia) : 0;

                    // Tarjeta principal del campo
                    var campoCard = new Table(1)
                        .SetWidth(UnitValue.CreatePercentValue(100))
                        .SetMarginBottom(7)
                        .SetBackgroundColor(_colorFondo)
                        .SetPadding(12)
                        .SetBorder(new SolidBorder(_colorBorde, 1))
                        .SetBorderRadius(new BorderRadius(6));

                    // Header del campo con métricas principales - MODIFICADO
                    var headerTable = new Table(4) // Reducido a 4 columnas
                        .SetWidth(UnitValue.CreatePercentValue(100))
                        .SetMarginBottom(0);

                    headerTable.AddCell(CrearHeaderCampo("CAMPO", campo.NombreCampo.ToUpper()));
                    headerTable.AddCell(CrearHeaderCampo("SUPERFICIE", $"{campo.SuperficieHa:N1} ha"));
                    headerTable.AddCell(CrearHeaderCampo("PRODUCCIÓN", $"{campo.ToneladasProducidas:N1} Tn"));

                    var tablaInversion = new Table(3) // 3 columnas: ARS | Separador | USD
                        .SetWidth(UnitValue.CreatePercentValue(80))
                        .SetBorder(Border.NO_BORDER)
                        .SetHorizontalAlignment(HorizontalAlignment.CENTER);

                    // Número ARS
                    tablaInversion.AddCell(new Cell()
                        .SetBorder(Border.NO_BORDER)
                        .SetPadding(2)
                        .SetTextAlignment(TextAlignment.RIGHT)
                        .Add(new Paragraph($"${campo.CostoTotalArs:N0}")
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                            .SetFontSize(9)
                            .SetFontColor(_colorPrimario)));

                    // Separador |
                    tablaInversion.AddCell(new Cell()
                        .SetWidth(8)
                        .SetBorder(Border.NO_BORDER)
                        .SetPadding(2)
                        .SetTextAlignment(TextAlignment.CENTER)
                        .SetVerticalAlignment(VerticalAlignment.MIDDLE)
                        .Add(new Paragraph("|")
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                            .SetFontSize(8)
                            .SetFontColor(_colorBorde)));

                    // Número USD
                    tablaInversion.AddCell(new Cell()
                        .SetBorder(Border.NO_BORDER)
                        .SetPadding(2)
                        .SetTextAlignment(TextAlignment.LEFT)
                        .Add(new Paragraph($"US${campo.CostoTotalUsd:N2}")
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                            .SetFontSize(8)
                            .SetFontColor(_colorPrimario)));

                    // Fila inferior: "INVERSIÓN" que ocupa las 3 columnas
                    var filaInversion = new Cell(1, 3) // Span de 3 columnas
                        .SetBorder(Border.NO_BORDER)
                        .SetPaddingTop(2)
                        .SetTextAlignment(TextAlignment.CENTER)
                        .Add(new Paragraph("COSTO")
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                            .SetFontSize(8)
                            .SetFontColor(_colorSecundario));

                    // Crear tabla contenedora para ambas filas
                    var tablaContenedora = new Table(1)
                        .SetWidth(UnitValue.CreatePercentValue(100))
                        .SetBorder(Border.NO_BORDER);

                    tablaContenedora.AddCell(new Cell().Add(tablaInversion).SetBorder(Border.NO_BORDER).SetPadding(0));
                    tablaContenedora.AddCell(filaInversion);

                    headerTable.AddCell(new Cell()
                        .SetBorder(Border.NO_BORDER)
                        .SetPadding(5)
                        .Add(tablaContenedora));



                    campoCard.AddCell(new Cell()
                        .Add(headerTable)
                        .SetPaddingBottom(8)
                        .SetBorder(Border.NO_BORDER));

                    // Tabla de lotes (código existente)
                    if (campo.Lotes != null && campo.Lotes.Any())
                    {
                        var tablaLotes = new Table(new float[] { 3, 2, 1.5f, 2, 2, 2, 2, 2 })
                            .SetWidth(UnitValue.CreatePercentValue(100))
                            .SetMarginTop(3);

                        // Header de la tabla de lotes
                        tablaLotes.AddHeaderCell(CrearHeaderTablaLotes("LOTE"));
                        tablaLotes.AddHeaderCell(CrearHeaderTablaLotes("CULTIVO"));
                        tablaLotes.AddHeaderCell(CrearHeaderTablaLotes("ÉPOCA"));
                        tablaLotes.AddHeaderCell(CrearHeaderTablaLotes("SUPERFICIE"));
                        tablaLotes.AddHeaderCell(CrearHeaderTablaLotes("PRODUCCIÓN"));
                        tablaLotes.AddHeaderCell(CrearHeaderTablaLotes("RENDIMIENTO"));
                        tablaLotes.AddHeaderCell(new Cell(1, 2)
                            .Add(new Paragraph("COSTO")
                                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                                .SetFontSize(8)
                                .SetFontColor(_colorTextoContrastePrimario))
                            .SetBackgroundColor(_colorPrimario)
                            .SetTextAlignment(TextAlignment.CENTER)
                            .SetPadding(5)
                            .SetBorder(Border.NO_BORDER));

                        // Filas de lotes
                        foreach (var lote in campo.Lotes)
                        {
                            tablaLotes.AddCell(CrearCeldaLote(lote.NombreLote, TextAlignment.LEFT));
                            tablaLotes.AddCell(CrearCeldaLote(lote.Cultivo ?? "Sin cultivo", TextAlignment.LEFT));
                            tablaLotes.AddCell(CrearCeldaLote(lote.Epoca ?? "-", TextAlignment.CENTER));
                            tablaLotes.AddCell(CrearCeldaLote($"{lote.SuperficieHa:N1} ha", TextAlignment.RIGHT));
                            tablaLotes.AddCell(CrearCeldaLote(lote.ToneladasProducidas > 0 ? $"{lote.ToneladasProducidas:N1} Tn" : "-", TextAlignment.RIGHT));
                            tablaLotes.AddCell(CrearCeldaLote(lote.RendimientoHa > 0 ? $"{lote.RendimientoHa:N1} Tn/ha" : "-", TextAlignment.RIGHT));
                            tablaLotes.AddCell(CrearCeldaLote(lote.CostoTotalArs > 0 ? $"${lote.CostoTotalArs:N0}" : "-", TextAlignment.RIGHT));
                            tablaLotes.AddCell(CrearCeldaLote(lote.CostoTotalUsd > 0 ? $"US${lote.CostoTotalUsd:N0}" : "-", TextAlignment.RIGHT));
                        }

                        campoCard.AddCell(new Cell().Add(tablaLotes).SetBorder(Border.NO_BORDER));

                    }
                    else
                    {
                        var sinLotes = new Paragraph("No hay lotes registrados")
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                            .SetFontSize(8)
                            .SetFontColor(_colorSecundario)
                            .SetTextAlignment(TextAlignment.CENTER)
                            .SetMarginTop(10);
                        campoCard.AddCell(new Cell().Add(sinLotes).SetBorder(Border.NO_BORDER));
                    }

                    // NUEVO: Tabla horizontal de lluvias mensuales
                    if (lluviasCampo.Any())
                    {
                        AgregarTablaLluviasHorizontal(campoCard, lluviasCampo, promedioMensual);
                    }

                    document.Add(campoCard);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error en AgregarDatosPorCampoYLotes: {ex.Message}");
            }
        }

        private void AgregarTablaLluviasHorizontal(Table campoCard, List<ResumenClima> lluviasCampo, decimal promedioMensual)
        {
            // Espacio antes de la sección climática
            campoCard.AddCell(new Cell()
                .SetHeight(10)
                .SetBorder(Border.NO_BORDER));

            // Título con línea separadora
            var tituloCell = new Cell(1, 2) // Span completo
                .SetBorder(Border.NO_BORDER)
                .SetPadding(0)
                .SetTextAlignment(TextAlignment.CENTER);

            var titulo = new Paragraph("PRECIPITACIÓN MENSUAL")
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .SetFontSize(8)
                .SetFontColor(_colorSecundario)
                .SetMarginBottom(3);

            tituloCell.Add(titulo);

            //// Línea separadora sutil
            //var lineaSeparadora = new Paragraph()
            //    .SetBorderBottom(new SolidBorder(_colorBorde, 0.5f))
            //    .SetMarginBottom(5)
            //    .SetHeight(5);

            //tituloCell.Add(lineaSeparadora);

            campoCard.AddCell(tituloCell);

            // Ordenar lluvias por mes
            var lluviasOrdenadas = lluviasCampo.OrderBy(l => l.Mes).ToList();

            // Crear tabla horizontal
            int cantidadMeses = lluviasOrdenadas.Count;
            var tablaLluvias = new Table(cantidadMeses + 1)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginTop(0);

            // Headers: Nombres de los meses
            foreach (var lluvia in lluviasOrdenadas)
            {
                tablaLluvias.AddHeaderCell(CrearHeaderLluviaHorizontal(ObtenerNombreMesCorto(lluvia.Mes)));
            }
            // Header para el promedio (más corto)
            tablaLluvias.AddHeaderCell(CrearHeaderLluviaHorizontal("PROM"));

            // Fila de datos: Valores de lluvia
            foreach (var lluvia in lluviasOrdenadas)
            {
                tablaLluvias.AddCell(CrearCeldaLluviaHorizontal($"{lluvia.Lluvia:N0}"));
            }
            // Celda del promedio
            tablaLluvias.AddCell(CrearCeldaTotal($"{promedioMensual:N0}", TextAlignment.CENTER));

            campoCard.AddCell(new Cell().Add(tablaLluvias).SetBorder(Border.NO_BORDER));

            var leyenda = new Paragraph("Valores en milímetros (mm)")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                    .SetFontSize(6)
                    .SetFontColor(_colorSecundario)
                    .SetTextAlignment(TextAlignment.CENTER)
                    .SetMarginTop(2);

            campoCard.AddCell(new Cell()
                .Add(leyenda)
                .SetBorder(Border.NO_BORDER)
                .SetPaddingTop(0));

        }
        private Cell CrearHeaderLluviaHorizontal(string texto)
        {
            return new Cell()
                .SetBackgroundColor(_colorPrimario)
                .SetFontColor(_colorTextoContrastePrimario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetPadding(5)
                .SetFontSize(7)
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .Add(new Paragraph(texto));
        }

        private Cell CrearCeldaLluviaHorizontal(string texto)
        {
            return new Cell()
                .SetPadding(5)
                .SetFontSize(8)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetBorderBottom(new SolidBorder(_colorBorde, 0.5f))
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontColor(_colorPrimario));
        }

        private string ObtenerNombreMesCorto(string mesAnio)
        {
            try
            {
                var partes = mesAnio.Split('-');
                if (partes.Length == 2)
                {
                    var mes = int.Parse(partes[0]);
                    var nombres = new[] { "Ene", "Feb", "Mar", "Abr", "May", "Jun", "Jul", "Ago", "Sep", "Oct", "Nov", "Dic" };
                    return nombres[mes - 1];
                }
            }
            catch { }
            return mesAnio.Length > 3 ? mesAnio.Substring(0, 3) : mesAnio;
        }
       
        private Dictionary<int, List<ResumenClima>> ObtenerLluviasPorCampo(ReporteCierreCampania reporte)
        {
            if (string.IsNullOrEmpty(reporte.LluviasPorMesJson))
                return new Dictionary<int, List<ResumenClima>>();

            try
            {
                var lluvias = JsonSerializer.Deserialize<List<ResumenClima>>(reporte.LluviasPorMesJson)
                             ?? new List<ResumenClima>();

                return lluvias.GroupBy(l => l.IdCampo)
                             .ToDictionary(g => g.Key, g => g.ToList());
            }
            catch
            {
                return new Dictionary<int, List<ResumenClima>>();
            }
        }

        private Cell CrearCeldaHeaderClima(string texto)
        {
            return new Cell()
                .SetBackgroundColor(_colorSecundario)
                .SetFontColor(_colorTextoContrasteSecundario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetPadding(5)
                .SetFontSize(8)
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .Add(new Paragraph(texto));
        }

        private Cell CrearCeldaDatosClima(string texto, TextAlignment alineacion)
        {
            return new Cell()
                .SetPadding(5)
                .SetFontSize(8)
                .SetTextAlignment(alineacion)
                .SetBorderBottom(new SolidBorder(_colorBorde, 0.5f))
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA)));
        }

        private Cell CrearCeldaLluviaMensual(string texto, TextAlignment alineacion = TextAlignment.LEFT)
        {
            return new Cell()
                .SetPadding(3)
                .SetFontSize(7)
                .SetTextAlignment(alineacion)
                .SetBorder(Border.NO_BORDER)
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA)));
        }

        private string ObtenerNombreMes(string mesAnio)
        {
            try
            {
                var partes = mesAnio.Split('-');
                if (partes.Length == 2)
                {
                    var mes = int.Parse(partes[0]);
                    var anio = partes[1];
                    var nombres = new[] { "Ene", "Feb", "Mar", "Abr", "May", "Jun", "Jul", "Ago", "Sep", "Oct", "Nov", "Dic" };
                    return $"{nombres[mes - 1]} {anio}";
                }
            }
            catch { }
            return mesAnio;
        }

        private void AgregarDistribucionGastos(Document document, ReporteCierreCampania reporte)
        {
            try
            {

                var gastosPorCategoria = JsonSerializer.Deserialize<List<ResumenGasto>>(reporte.GastosPorCategoriaJson);
                if (gastosPorCategoria == null || !gastosPorCategoria.Any()) return;

                var sectionTitle = CrearTituloSeccion("DISTRIBUCIÓN DE GASTOS");
                document.Add(sectionTitle);

                var gastosTable = new Table(4)
                    .SetWidth(UnitValue.CreatePercentValue(100))
                    .SetMarginBottom(5);

                // Header de la tabla
                gastosTable.AddCell(CrearCeldaHeader("CATEGORÍA"));

                gastosTable.AddCell(

                new Cell(1, 2)
                    .Add(new Paragraph("GASTO")
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                        .SetFontSize(9)
                        .SetFontColor(_colorTextoContrastePrimario))
                    .SetBackgroundColor(_colorPrimario)
                    .SetPadding(8)
                    .SetTextAlignment(TextAlignment.CENTER));

                gastosTable.AddCell(CrearCeldaHeader("PARTICIPACIÓN"));

                // Ordenar por monto descendente
                gastosPorCategoria = gastosPorCategoria
                    .OrderByDescending(g => g.CostoArs) // Asumiendo un tipo de cambio
                    .ToList();

                // Datos de gastos por categoría
                foreach (var gasto in gastosPorCategoria)
                {
                    if (gasto.CostoArs > 0 || gasto.CostoUsd > 0)
                    {
                        var porcentaje = reporte.GastosTotalesArs > 0 ?
                            (gasto.CostoArs / reporte.GastosTotalesArs) * 100 : 0;

                        gastosTable.AddCell(CrearCeldaDatos(gasto.Categoria));
                        gastosTable.AddCell(CrearCeldaDatos(gasto.CostoArs > 0 ? $"${gasto.CostoArs:N0}" : "-", TextAlignment.RIGHT));
                        gastosTable.AddCell(CrearCeldaDatos(gasto.CostoUsd > 0 ? $"US${gasto.CostoUsd:N2}" : "-", TextAlignment.RIGHT));
                        gastosTable.AddCell(CrearCeldaDatos($"{porcentaje:N1}%", TextAlignment.RIGHT));
                    }
                }

                // Si no hay gastos, mostrar mensaje
                if (!gastosPorCategoria.Any(g => g.CostoArs > 0 || g.CostoUsd > 0))
                {
                    gastosTable.AddCell(new Cell(1, 4)
                        .Add(new Paragraph("No se registraron gastos administrativos")
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                            .SetFontSize(9)
                            .SetFontColor(_colorSecundario)
                            .SetTextAlignment(TextAlignment.CENTER))
                        .SetPadding(10)
                        .SetBorder(Border.NO_BORDER));
                }
                else
                {
                    // Total general
                    gastosTable.AddCell(CrearCeldaTotal("TOTAL GASTOS"));
                    gastosTable.AddCell(CrearCeldaTotal($"${reporte.GastosTotalesArs:N0}", TextAlignment.RIGHT));
                    gastosTable.AddCell(CrearCeldaTotal($"US${reporte.GastosTotalesUsd:N2}", TextAlignment.RIGHT));
                    gastosTable.AddCell(CrearCeldaTotal("100%", TextAlignment.RIGHT));
                }

                document.Add(gastosTable);

            }
            catch (Exception ex)
            {

            }
        }


        private Cell CrearHeaderCampo(string label, string valor)
        {
            return new Cell()
                .SetTextAlignment(TextAlignment.CENTER)
                .SetPadding(5)
                .SetBorder(Border.NO_BORDER)
                .Add(new Paragraph(valor)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(10)
                    .SetFontColor(_colorPrimario)
                    .SetMarginBottom(2))
                .Add(new Paragraph(label)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(7)
                    .SetFontColor(_colorSecundario));
        }

        private Cell CrearHeaderTablaLotes(string texto)
        {
            return new Cell()
                .SetBackgroundColor(_colorPrimario)
                .SetFontColor(_colorTextoContrastePrimario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetPadding(6)
                .SetFontSize(8)
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .Add(new Paragraph(texto));
        }

        private Cell CrearCeldaLote(string texto, TextAlignment alineacion)
        {
            return new Cell()
                .SetPadding(5)
                .SetFontSize(8)
                .SetTextAlignment(alineacion)
                .SetBorderBottom(new SolidBorder(_colorBorde, 0.5f))
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA)));
        }

        private void AgregarSeccionAcopio(Document document, ReporteCierreCampania reporte)
        {
            try
            {
                List<ResumenAcopio>? acopios = null;
                if (!string.IsNullOrWhiteSpace(reporte.ResumenAcopioJson))
                {
                    try
                    {
                        acopios = JsonSerializer.Deserialize<List<ResumenAcopio>>(reporte.ResumenAcopioJson);
                    }
                    catch (Exception)
                    {
                        acopios = null;
                    }
                }

                acopios = acopios?.OfType<ResumenAcopio>().ToList();

                document.Add(CrearTituloSeccion("ANÁLISIS DE ACOPIO"));

                if (acopios == null || !acopios.Any())
                {
                    var vacioTable = new Table(1)
                        .SetWidth(UnitValue.CreatePercentValue(100))
                        .SetMarginBottom(10);

                    vacioTable.AddCell(new Cell()
                        .Add(new Paragraph("No se registraron acopios en la campaña.")
                            .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                            .SetFontSize(9)
                            .SetFontColor(_colorSecundario)
                            .SetTextAlignment(TextAlignment.CENTER))
                        .SetPadding(10)
                        .SetBorder(Border.NO_BORDER));

                    document.Add(vacioTable);
                    return;
                }

                var totalAlmacenado = acopios.Sum(a => a.CantidadActualTn ?? 0);
                var capacidadTotal = acopios.Sum(a => a.CapacidadTotalTn ?? 0);
                var ocupacionTotal = capacidadTotal > 0
                    ? $"{(totalAlmacenado / capacidadTotal) * 100:N1}%"
                    : "-";

                // Indicadores de acopio
                var indicadoresTable = new Table(4)
                    .SetWidth(UnitValue.CreatePercentValue(100))
                    .SetMarginBottom(10)
                    .SetBackgroundColor(_colorFondo)
                    .SetPadding(10);

                indicadoresTable.AddCell(CrearCeldaResumen($"{totalAlmacenado:N1} Tn", "Total Almacenado"));
                indicadoresTable.AddCell(CrearCeldaResumen($"{capacidadTotal:N1} Tn", "Capacidad Total"));
                indicadoresTable.AddCell(CrearCeldaResumen(ocupacionTotal, "Ocupación"));

                var costoAcopioContent = new Div()
                    .Add(new Paragraph($"${reporte.CostoAcopiosArs:N0}")
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                        .SetFontSize(11)
                        .SetFontColor(_colorPrimario)
                        .SetMarginBottom(2))
                    .Add(new Paragraph($"US${reporte.CostoAcopiosUsd:N2}")
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                        .SetFontSize(9)
                        .SetFontColor(_colorSecundario));

                var costoAcopioCell = new Cell()
                    .Add(costoAcopioContent)
                    .SetTextAlignment(TextAlignment.CENTER)
                    .SetBorder(Border.NO_BORDER)
                    .SetPadding(5)
                    .Add(new Paragraph("Costo de Acopio")
                        .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                        .SetFontSize(8)
                        .SetFontColor(_colorSecundario)
                        .SetMarginTop(4));

                indicadoresTable.AddCell(costoAcopioCell);
                document.Add(indicadoresTable);

                // Distribución por tipo y cultivo
                document.Add(new Paragraph("DISTRIBUCIÓN POR TIPO Y CULTIVO")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario)
                    .SetMarginTop(8)
                    .SetMarginBottom(4));

                var distribucionTable = new Table(new float[] { 1.6f, 1.5f, 1.1f, 1.1f, 0.9f, 1.2f, 1.2f })
                    .SetWidth(UnitValue.CreatePercentValue(100))
                    .SetMarginBottom(10);

                distribucionTable.AddCell(CrearCeldaHeader("TIPO"));
                distribucionTable.AddCell(CrearCeldaHeader("CULTIVO"));
                distribucionTable.AddCell(CrearCeldaHeader("CANTIDAD (Tn)"));
                distribucionTable.AddCell(CrearCeldaHeader("CAPACIDAD (Tn)"));
                distribucionTable.AddCell(CrearCeldaHeader("OCUPACIÓN (%)"));
                distribucionTable.AddCell(CrearCeldaHeader("COSTO ARS"));
                distribucionTable.AddCell(CrearCeldaHeader("COSTO USD"));

                var grupos = acopios
                    .GroupBy(a => new
                    {
                        Tipo = (a.TipoAcopio ?? string.Empty).Trim(),
                        Cultivo = (a.Cultivo ?? string.Empty).Trim()
                    })
                    .Select(g => new
                    {
                        g.Key.Tipo,
                        g.Key.Cultivo,
                        Cantidad = g.Sum(a => a.CantidadActualTn ?? 0),
                        Capacidad = g.Sum(a => a.CapacidadTotalTn ?? 0),
                        CostoArs = g.Sum(a => a.CostoARS),
                        CostoUsd = g.Sum(a => a.CostoUSD)
                    })
                    .OrderByDescending(g => g.Cantidad)
                    .ThenBy(g => g.Tipo)
                    .ThenBy(g => g.Cultivo)
                    .ToList();

                foreach (var grupo in grupos)
                {
                    var ocupacionGrupo = grupo.Capacidad > 0
                        ? $"{(grupo.Cantidad / grupo.Capacidad) * 100:N1}%"
                        : "-";

                    distribucionTable.AddCell(CrearCeldaDatos(MostrarTextoAcopio(grupo.Tipo)));
                    distribucionTable.AddCell(CrearCeldaDatos(MostrarTextoAcopio(grupo.Cultivo)));
                    distribucionTable.AddCell(CrearCeldaDatos($"{grupo.Cantidad:N1}", TextAlignment.RIGHT));
                    distribucionTable.AddCell(CrearCeldaDatos($"{grupo.Capacidad:N1}", TextAlignment.RIGHT));
                    distribucionTable.AddCell(CrearCeldaDatos(ocupacionGrupo, TextAlignment.RIGHT));
                    distribucionTable.AddCell(CrearCeldaDatos(grupo.CostoArs > 0 ? $"${grupo.CostoArs:N0}" : "-", TextAlignment.RIGHT));
                    distribucionTable.AddCell(CrearCeldaDatos(grupo.CostoUsd > 0 ? $"US${grupo.CostoUsd:N2}" : "-", TextAlignment.RIGHT));
                }

                distribucionTable.AddCell(CrearCeldaTotal("TOTAL GENERAL"));
                distribucionTable.AddCell(CrearCeldaTotal("-"));
                distribucionTable.AddCell(CrearCeldaTotal($"{totalAlmacenado:N1}", TextAlignment.RIGHT));
                distribucionTable.AddCell(CrearCeldaTotal($"{capacidadTotal:N1}", TextAlignment.RIGHT));
                distribucionTable.AddCell(CrearCeldaTotal(ocupacionTotal, TextAlignment.RIGHT));
                distribucionTable.AddCell(CrearCeldaTotal($"${reporte.CostoAcopiosArs:N0}", TextAlignment.RIGHT));
                distribucionTable.AddCell(CrearCeldaTotal($"US${reporte.CostoAcopiosUsd:N2}", TextAlignment.RIGHT));

                document.Add(distribucionTable);

                // Detalle de acopios
                document.Add(new Paragraph("DETALLE DE ACOPIOS")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario)
                    .SetMarginTop(8)
                    .SetMarginBottom(4));

                var detalleTable = new Table(new float[] { 1.2f, 1.25f, 1.3f, 1.0f, 1.05f, 1.05f, 1.05f, 0.95f, 1.0f, 2.5f })
                    .SetWidth(UnitValue.CreatePercentValue(100))
                    .SetMarginBottom(0);

                detalleTable.AddCell(CrearCeldaHeaderAcopio("CÓDIGO"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("TIPO"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("CULTIVO"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("LOTE"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("F. INGRESO"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("CANTIDAD (Tn)"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("CAPACIDAD (Tn)"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("HUMEDAD (%)"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("ESTADO"));
                detalleTable.AddCell(CrearCeldaHeaderAcopio("DETALLE"));

                foreach (var acopio in acopios)
                {
                    var fechaIngreso = acopio.FechaIngreso ?? acopio.Fecha;
                    var fechaTexto = fechaIngreso == default ? "-" : fechaIngreso.ToString("dd/MM/yyyy");

                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarTextoAcopio(acopio.Codigo)));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarTextoAcopio(acopio.TipoAcopio)));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarTextoAcopio(acopio.Cultivo)));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarTextoAcopio(acopio.Lote)));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(fechaTexto, TextAlignment.CENTER));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarDecimalAcopio(acopio.CantidadActualTn), TextAlignment.RIGHT));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarDecimalAcopio(acopio.CapacidadTotalTn), TextAlignment.RIGHT));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarDecimalAcopio(acopio.HumedadGrano), TextAlignment.RIGHT));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(MostrarTextoAcopio(acopio.Estado)));
                    detalleTable.AddCell(CrearCeldaDetalleAcopio(ArmarDetalleAcopio(acopio)));
                }

                document.Add(detalleTable);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error en AgregarSeccionAcopio: {ex.Message}");
            }
        }

        private string ArmarDetalleAcopio(ResumenAcopio acopio)
        {
            var partes = new List<string>();

            if (!string.IsNullOrWhiteSpace(acopio.Ubicacion))
            {
                partes.Add(acopio.Ubicacion.Trim());
            }

            var tipo = (acopio.TipoAcopio ?? string.Empty).Trim();

            if (string.Equals(tipo, "Silo Bolsa", StringComparison.OrdinalIgnoreCase))
            {
                if (acopio.Longitud.HasValue)
                    partes.Add($"Long. {acopio.Longitud.Value:N1} m");

                if (acopio.Diametro.HasValue)
                    partes.Add($"Diám. {acopio.Diametro.Value:N1} m");

                if (acopio.FechaEmbolsado.HasValue)
                    partes.Add($"Embolsado {acopio.FechaEmbolsado.Value:dd/MM/yyyy}");
            }
            else if (string.Equals(tipo, "Silo", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(acopio.TipoSilo))
                    partes.Add($"Tipo: {acopio.TipoSilo.Trim()}");

                if (acopio.Aireacion.HasValue)
                    partes.Add($"Aireación: {(acopio.Aireacion.Value ? "Sí" : "No")}");

                if (acopio.TemperaturaGrano.HasValue)
                    partes.Add($"Temp. {acopio.TemperaturaGrano.Value:N1} °C");
            }
            else if (string.Equals(tipo, "Planta Externa", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(acopio.Empresa))
                    partes.Add($"Empresa: {acopio.Empresa.Trim()}");

                if (!string.IsNullOrWhiteSpace(acopio.NumeroContrato))
                    partes.Add($"Contrato: {acopio.NumeroContrato.Trim()}");

                if (acopio.TarifaAlmacenaje.HasValue)
                    partes.Add($"Tarifa: {acopio.TarifaAlmacenaje.Value:N2}");
            }

            return partes.Any() ? string.Join(" · ", partes) : "-";
        }

        private Cell CrearCeldaHeaderAcopio(string texto)
        {
            return new Cell()
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(7)
                    .SetFontColor(_colorTextoContrastePrimario))
                .SetBackgroundColor(_colorPrimario)
                .SetPadding(4)
                .SetTextAlignment(TextAlignment.CENTER);
        }

        private Cell CrearCeldaDetalleAcopio(string texto, TextAlignment alignment = TextAlignment.LEFT)
        {
            return new Cell()
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(7))
                .SetPadding(4)
                .SetBorderBottom(new SolidBorder(_colorBorde, 0.5f))
                .SetTextAlignment(alignment);
        }

        private static string MostrarTextoAcopio(string? texto)
        {
            return string.IsNullOrWhiteSpace(texto) ? "-" : texto.Trim();
        }

        private static string MostrarDecimalAcopio(decimal? valor, string formato = "N1")
        {
            return valor.HasValue ? valor.Value.ToString(formato) : "-";
        }

        private void AgregarFooter(Document document, MarcaAsesor? marca = null)
        {
            var ahora = TimeHelper.GetArgentinaTime();
            var textoGenerado = $"Generado por el Sistema de Gestión RindeCampo el {ahora:dd/MM/yyyy} a las {ahora:HH:mm}";
            var textoPie = MarcaAsesorBranding.NormalizarTextoPie(marca?.TextoPie);
            var contenidoFooter = textoPie != null ? $"{textoPie}\n{textoGenerado}" : textoGenerado;
            var footer = new Paragraph(contenidoFooter)
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                .SetFontSize(8)
                .SetFontColor(_colorSecundario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginTop(30)
                .SetPaddingTop(10)
                .SetBorderTop(new SolidBorder(_colorBorde, 0.5f));
            document.Add(footer);
        }

        #region Métodos Auxiliares es
        private Paragraph CrearTituloSeccion(string titulo)
        {
            return new Paragraph(titulo)
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .SetFontSize(12)
                .SetFontColor(_colorPrimario)
                .SetMarginTop(20)
                .SetMarginBottom(5)
                .SetBorderBottom(new SolidBorder(_colorPrimario, 1))
                .SetPaddingBottom(4);
        }

        private Cell CrearCeldaResumen(string valor, string label)
        {
            return new Cell()
                .SetTextAlignment(TextAlignment.CENTER)
                .SetBorder(Border.NO_BORDER)
                .SetPadding(5)
                .Add(new Paragraph(valor)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(11)
                    .SetFontColor(_colorAcento))
                .Add(new Paragraph(label)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(8)
                    .SetFontColor(_colorSecundario)
                    .SetMarginTop(2));
        }

        private Cell CrearTarjetaMetrica(string titulo, string valor)
        {
            return new Cell()
                .SetBackgroundColor(ColorConstants.WHITE)
                .SetPadding(15)
                .SetBorder(new SolidBorder(_colorBorde, 1))
                .SetTextAlignment(TextAlignment.CENTER)
                .Add(new Paragraph(valor)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(12)
                    .SetFontColor(_colorPrimario)
                    .SetMarginBottom(4))
                .Add(new Paragraph(titulo)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(9)
                    .SetFontColor(_colorSecundario)
                    .SetTextAlignment(TextAlignment.CENTER));
        }

        private Cell CrearCeldaHeader(string texto)
        {
            return new Cell()
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(9)
                    .SetFontColor(_colorTextoContrastePrimario))
                .SetBackgroundColor(_colorPrimario)
                .SetPadding(8)
                .SetTextAlignment(TextAlignment.CENTER);
        }

        private Cell CrearCeldaDatos(string texto, TextAlignment alignment = TextAlignment.LEFT)
        {
            return new Cell()
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(8))
                .SetPadding(6)
                .SetBorderBottom(new SolidBorder(_colorBorde, 0.5f))
                .SetTextAlignment(alignment);
        }

        private Cell CrearCeldaTotal(string texto, TextAlignment alignment = TextAlignment.LEFT)
        {
            return new Cell()
                .Add(new Paragraph(texto)
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(9))
                .SetBackgroundColor(new DeviceRgb(232, 244, 248))
                .SetPadding(8)
                .SetBorderBottom(new SolidBorder(_colorPrimario, 1))
                .SetTextAlignment(alignment);
        }

        #endregion
    }

    public class LluviaMes
    {
        public string Mes { get; set; } = string.Empty;
        public decimal Lluvia { get; set; }
    }

    public class GastoCategoria
    {
        public string Categoria { get; set; } = string.Empty;
        public decimal CostoArs { get; set; }
        public decimal CostoUsd { get; set; }
    }
}