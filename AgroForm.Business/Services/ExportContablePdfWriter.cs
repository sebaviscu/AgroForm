using System.Globalization;
using System.Text;
using AgroForm.Model;
using iText.IO.Font.Constants;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Borders;
using iText.Layout.Element;
using iText.Layout.Properties;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Resumen PDF (iText7) de la exportación contable: encabezado, filtros,
    /// totales ARS/USD, resultados y totales por cultivo, desde el mismo
    /// dataset que CSV/XLSX.
    /// </summary>
    internal static class ExportContablePdfWriter
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");
        private static readonly Color ColorPrimario = new DeviceRgb(44, 62, 80);
        private static readonly Color ColorSecundario = new DeviceRgb(52, 73, 94);
        private static readonly Color ColorFondo = new DeviceRgb(248, 249, 250);
        private static readonly Color ColorBorde = new DeviceRgb(189, 195, 199);
        private static readonly Color ColorTextoContraste = new DeviceRgb(255, 255, 255);

        public static byte[] Generar(ExportContableDataset data)
        {
            using var memoryStream = new MemoryStream();
            var writer = new PdfWriter(memoryStream);
            var pdf = new PdfDocument(writer);
            var document = new Document(pdf, PageSize.A4);
            document.SetMargins(25, 25, 30, 25);

            AgregarEncabezado(document, data);
            AgregarMetadatos(document, data);
            AgregarTotales(document, data);
            AgregarResultados(document, data);
            AgregarTotalesPorCultivo(document, data);
            AgregarFooter(document);

            document.Close();
            return memoryStream.ToArray();
        }

        private static void AgregarEncabezado(Document document, ExportContableDataset data)
        {
            document.Add(new Paragraph(Sanitizar(ExportContableDataset.Titulo))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .SetFontSize(16)
                .SetFontColor(ColorPrimario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginBottom(2));

            document.Add(new Paragraph(Sanitizar($"Campaña {data.CampaniaNombre} - Resumen para contador / ARCA"))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                .SetFontSize(10)
                .SetFontColor(ColorSecundario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginBottom(10));
        }

        private static void AgregarMetadatos(Document document, ExportContableDataset data)
        {
            document.Add(CrearTituloSeccion("FILTROS Y ALCANCE"));

            var tabla = new Table(2)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            AgregarFilaDato(tabla, "Campaña", data.CampaniaNombre);
            AgregarFilaDato(tabla, "Campo", data.CampoNombre ?? "Todos");
            AgregarFilaDato(tabla, "Lote", data.LoteNombre ?? "Todos");
            AgregarFilaDato(tabla, "Generado", data.Generado.ToString("dd/MM/yyyy HH:mm", Cultura));
            AgregarFilaDato(tabla, "Gastos y compras",
                "Campaña completa (no se imputan por campo/lote)");
            AgregarFilaDato(tabla, "Labores y ventas", data.FiltradoPorCampoOLote
                ? "Filtrados por campo/lote seleccionado (ventas sin lote excluidas)"
                : "Campaña completa");

            document.Add(tabla);

            document.Add(new Paragraph(Sanitizar(
                    "Las compras se listan como detalle informativo porque ya generan un Gasto de campaña; no se suman dos veces."))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                .SetFontSize(8)
                .SetFontColor(ColorSecundario)
                .SetMarginTop(2)
                .SetMarginBottom(6));
        }

        private static void AgregarTotales(Document document, ExportContableDataset data)
        {
            document.Add(CrearTituloSeccion("TOTALES"));

            var tabla = new Table(new float[] { 3.2f, 2f, 2f, 3.8f })
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            AgregarCeldaHeader(tabla, "Concepto");
            AgregarCeldaHeader(tabla, "ARS");
            AgregarCeldaHeader(tabla, "USD");
            AgregarCeldaHeader(tabla, "Origen / Alcance");

            AgregarFilaTotal(tabla, "Total labores",
                data.Totales.LaboresARS, data.Totales.LaboresUSD,
                data.FiltradoPorCampoOLote ? "Labores filtradas por campo/lote" : "Labores de la campaña");
            AgregarFilaTotal(tabla, "Total gastos",
                data.Totales.GastosARS, data.Totales.GastosUSD,
                "Campaña completa (no se imputa por campo/lote)");
            AgregarFilaTotal(tabla, "Total compras (informativo, ya incluidas en gastos)",
                data.Totales.ComprasARS, data.Totales.ComprasUSD,
                "Campaña completa (no se suma en costos)");
            AgregarFilaTotal(tabla, "Total costos (labores + gastos)",
                data.Totales.CostosARS, data.Totales.CostosUSD,
                "Labores + gastos; sin doble conteo de compras");
            AgregarFilaTotal(tabla, "Total ingresos",
                data.Totales.IngresosARS, data.Totales.IngresosUSD,
                data.FiltradoPorCampoOLote
                    ? "Ventas filtradas por campo/lote (sin ventas de nivel campaña)"
                    : "Ventas de granos no anuladas de la campaña");
            AgregarFilaTotal(tabla, "Margen real",
                data.Totales.MargenRealARS, data.Totales.MargenRealUSD,
                "Ingresos - costos (labores + gastos)");

            document.Add(tabla);
        }

        private static void AgregarResultados(Document document, ExportContableDataset data)
        {
            document.Add(CrearTituloSeccion("RESULTADOS"));

            var tabla = new Table(2)
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            AgregarCeldaHeader(tabla, "Métrica");
            AgregarCeldaHeader(tabla, "Valor");
            AgregarFilaSimple(tabla, "Cantidad de ventas", data.Resultados.CantidadVentas.ToString(Cultura));
            AgregarFilaSimple(tabla, "Toneladas vendidas", FormatearNumero(data.Resultados.ToneladasVendidas));

            document.Add(tabla);
        }

        private static void AgregarTotalesPorCultivo(Document document, ExportContableDataset data)
        {
            document.Add(CrearTituloSeccion("TOTALES POR CULTIVO"));

            if (data.TotalesPorCultivo.Count == 0)
            {
                document.Add(new Paragraph("Sin datos de cultivos para la campaña.")
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                    .SetFontSize(9)
                    .SetFontColor(ColorSecundario));
                return;
            }

            var tabla = new Table(new float[] { 2.8f, 1.8f, 1.8f, 1.8f, 1.8f, 1.8f })
                .SetWidth(UnitValue.CreatePercentValue(100))
                .SetMarginBottom(4);

            AgregarCeldaHeader(tabla, "Cultivo", 8);
            AgregarCeldaHeader(tabla, "Labores ARS", 8);
            AgregarCeldaHeader(tabla, "Gastos ARS", 8);
            AgregarCeldaHeader(tabla, "Ingresos ARS", 8);
            AgregarCeldaHeader(tabla, "Margen ARS", 8);
            AgregarCeldaHeader(tabla, "Margen USD", 8);

            foreach (var cultivo in data.TotalesPorCultivo)
            {
                AgregarCeldaDatos(tabla, cultivo.Cultivo, TextAlignment.LEFT);
                AgregarCeldaDatos(tabla, FormatearNumero(cultivo.LaboresARS), TextAlignment.RIGHT);
                AgregarCeldaDatos(tabla, FormatearNumero(cultivo.GastosARS), TextAlignment.RIGHT);
                AgregarCeldaDatos(tabla, FormatearNumero(cultivo.IngresosARS), TextAlignment.RIGHT);
                AgregarCeldaDatos(tabla, FormatearNumero(cultivo.MargenARS), TextAlignment.RIGHT);
                AgregarCeldaDatos(tabla, FormatearNumero(cultivo.MargenUSD), TextAlignment.RIGHT);
            }

            document.Add(tabla);
        }

        private static void AgregarFooter(Document document)
        {
            var generado = TimeHelper.GetArgentinaTime();
            document.Add(new Paragraph(Sanitizar(
                    $"Generado por RindeCampo el {generado:dd/MM/yyyy} a las {generado:HH:mm}"))
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_OBLIQUE))
                .SetFontSize(8)
                .SetFontColor(ColorSecundario)
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginTop(20)
                .SetPaddingTop(8)
                .SetBorderTop(new SolidBorder(ColorBorde, 0.5f)));
        }

        private static Paragraph CrearTituloSeccion(string titulo)
        {
            return new Paragraph(titulo)
                .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                .SetFontSize(11)
                .SetFontColor(ColorPrimario)
                .SetMarginTop(12)
                .SetMarginBottom(4)
                .SetBorderBottom(new SolidBorder(ColorPrimario, 1))
                .SetPaddingBottom(3);
        }

        private static void AgregarFilaDato(Table tabla, string etiqueta, string valor)
        {
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(etiqueta))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(8)
                    .SetFontColor(ColorSecundario))
                .SetBackgroundColor(ColorFondo)
                .SetPadding(4)
                .SetBorder(new SolidBorder(ColorBorde, 0.5f)));
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(valor))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA))
                    .SetFontSize(8)
                    .SetFontColor(ColorPrimario))
                .SetPadding(4)
                .SetBorder(new SolidBorder(ColorBorde, 0.5f)));
        }

        private static void AgregarCeldaHeader(Table tabla, string texto, float fontSize = 8)
        {
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(texto))
                    .SetFont(PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD))
                    .SetFontSize(fontSize)
                    .SetFontColor(ColorTextoContraste))
                .SetBackgroundColor(ColorPrimario)
                .SetPadding(4)
                .SetTextAlignment(TextAlignment.CENTER));
        }

        private static void AgregarFilaTotal(
            Table tabla,
            string concepto,
            decimal ars,
            decimal usd,
            string alcance)
        {
            AgregarCeldaDatos(tabla, concepto, TextAlignment.LEFT, bold: true);
            AgregarCeldaDatos(tabla, FormatearNumero(ars), TextAlignment.RIGHT, bold: true);
            AgregarCeldaDatos(tabla, FormatearNumero(usd), TextAlignment.RIGHT, bold: true);
            AgregarCeldaDatos(tabla, alcance, TextAlignment.LEFT, fontSize: 7);
        }

        private static void AgregarFilaSimple(Table tabla, string etiqueta, string valor)
        {
            AgregarCeldaDatos(tabla, etiqueta, TextAlignment.LEFT);
            AgregarCeldaDatos(tabla, valor, TextAlignment.RIGHT);
        }

        private static void AgregarCeldaDatos(
            Table tabla,
            string texto,
            TextAlignment alignment,
            bool bold = false,
            float fontSize = 8)
        {
            var fuente = PdfFontFactory.CreateFont(
                bold ? StandardFonts.HELVETICA_BOLD : StandardFonts.HELVETICA);
            tabla.AddCell(new Cell()
                .Add(new Paragraph(Sanitizar(texto))
                    .SetFont(fuente)
                    .SetFontSize(fontSize)
                    .SetFontColor(ColorPrimario))
                .SetPadding(4)
                .SetBorderBottom(new SolidBorder(ColorBorde, 0.5f))
                .SetTextAlignment(alignment));
        }

        private static string FormatearNumero(decimal valor)
            => valor.ToString("N2", Cultura);

        internal static string Sanitizar(string? valor)
        {
            if (string.IsNullOrEmpty(valor))
                return string.Empty;

            var sb = new StringBuilder(valor.Length);
            foreach (var c in valor)
            {
                switch (c)
                {
                    case '\r':
                    case '\n':
                    case '\t':
                        sb.Append(' ');
                        break;
                    case '\u2013':
                    case '\u2014':
                        sb.Append('-');
                        break;
                    case '\u2018':
                    case '\u2019':
                        sb.Append('\'');
                        break;
                    case '\u201C':
                    case '\u201D':
                        sb.Append('"');
                        break;
                    case '\u2026':
                        sb.Append("...");
                        break;
                    case '\u00A0':
                        sb.Append(' ');
                        break;
                    default:
                        if (c < 0x20 || c > 0xFF)
                            sb.Append('?');
                        else
                            sb.Append(c);
                        break;
                }
            }

            return sb.ToString();
        }
    }
}
