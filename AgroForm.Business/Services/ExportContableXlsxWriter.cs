using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Genera un libro .xlsx (OOXML) sin dependencias externas usando
    /// System.IO.Compression. Los textos se escriben como inlineStr (nunca como
    /// fórmula) y los importes como celdas numéricas.
    /// </summary>
    internal static class ExportContableXlsxWriter
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

        private const string NsMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string NsRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string NsPackageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string NsContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

        private sealed class HojaXlsx
        {
            public string Nombre { get; init; } = string.Empty;
            public List<object?[]> Filas { get; init; } = new();
        }

        public static byte[] Generar(ExportContableDataset data)
        {
            var hojas = ConstruirHojas(data);

            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                EscribirEntrada(zip, "[Content_Types].xml", ConstruirContentTypes(hojas.Count));
                EscribirEntrada(zip, "_rels/.rels", ConstruirRootRels());
                EscribirEntrada(zip, "xl/workbook.xml", ConstruirWorkbook(hojas));
                EscribirEntrada(zip, "xl/_rels/workbook.xml.rels", ConstruirWorkbookRels(hojas.Count));
                EscribirEntrada(zip, "xl/styles.xml", EstilosXml);
                for (var i = 0; i < hojas.Count; i++)
                {
                    EscribirEntrada(zip, $"xl/worksheets/sheet{i + 1}.xml", ConstruirWorksheet(hojas[i]));
                }
            }

            return memoria.ToArray();
        }

        private static List<HojaXlsx> ConstruirHojas(ExportContableDataset data)
        {
            var hojas = new List<HojaXlsx>();

            var metadatos = new HojaXlsx { Nombre = "Metadatos" };
            metadatos.Filas.Add(new object?[] { ExportContableDataset.Titulo, null });
            metadatos.Filas.Add(new object?[] { "Campaña", data.CampaniaNombre });
            metadatos.Filas.Add(new object?[] { "Campo", data.CampoNombre ?? "Todos" });
            metadatos.Filas.Add(new object?[] { "Lote", data.LoteNombre ?? "Todos" });
            metadatos.Filas.Add(new object?[] { "Generado", data.Generado.ToString("dd/MM/yyyy HH:mm", Cultura) });
            metadatos.Filas.Add(new object?[] { "Formato", "XLSX (Office Open XML)" });
            metadatos.Filas.Add(new object?[] { "Alcance gastos y compras", "Campaña completa (no se imputan por campo/lote)" });
            metadatos.Filas.Add(new object?[]
            {
                "Alcance labores y ventas",
                data.FiltradoPorCampoOLote
                    ? "Filtrados por campo/lote seleccionado (ventas sin lote excluidas)"
                    : "Campaña completa"
            });
            metadatos.Filas.Add(new object?[]
            {
                "Criterio de conciliación",
                "Las compras se listan como detalle informativo porque ya generan un Gasto de campaña; no se suman dos veces."
            });
            hojas.Add(metadatos);

            var gastos = new HojaXlsx { Nombre = "Gastos" };
            gastos.Filas.Add(new object?[] { "Tipo", "Fecha", "Observacion", "Moneda", "Costo", "CostoARS", "CostoUSD" });
            foreach (var gasto in data.Gastos)
            {
                gastos.Filas.Add(new object?[]
                {
                    gasto.Tipo,
                    gasto.Fecha.ToString("dd/MM/yyyy", Cultura),
                    gasto.Observacion,
                    gasto.Moneda,
                    gasto.Costo,
                    gasto.CostoARS,
                    gasto.CostoUSD
                });
            }
            hojas.Add(gastos);

            var compras = new HojaXlsx { Nombre = "Compras" };
            compras.Filas.Add(new object?[]
            {
                "Fecha", "Proveedor", "NumeroComprobante", "NumeroRemito", "FechaRemito", "Producto",
                "RegistroSENASA", "PrincipioActivo", "CarenciaDias", "PeriodoReingresoHoras",
                "Cantidad", "PrecioUnitario", "Subtotal", "TotalARS", "TotalUSD", "Moneda", "IdGasto"
            });
            foreach (var compra in data.Compras)
            {
                compras.Filas.Add(new object?[]
                {
                    compra.Fecha.ToString("dd/MM/yyyy", Cultura),
                    compra.Proveedor,
                    compra.NumeroComprobante,
                    compra.NumeroRemito,
                    compra.FechaRemito?.ToString("dd/MM/yyyy", Cultura),
                    compra.Producto,
                    compra.RegistroSENASA,
                    compra.PrincipioActivo,
                    compra.CarenciaDias,
                    compra.PeriodoReingresoHoras,
                    compra.Cantidad,
                    compra.PrecioUnitario,
                    compra.Subtotal,
                    compra.TotalARS,
                    compra.TotalUSD,
                    compra.Moneda,
                    compra.IdGasto
                });
            }
            hojas.Add(compras);

            var ventas = new HojaXlsx { Nombre = "Ventas" };
            ventas.Filas.Add(new object?[]
            {
                "Fecha", "Cultivo", "Lote", "Campo", "Cantidad", "Unidad", "CantidadToneladas",
                "PrecioTonelada", "Moneda", "PrecioToneladaARS", "PrecioToneladaUSD", "TipoCambio",
                "TotalARS", "TotalUSD", "Comprador", "Observacion"
            });
            foreach (var venta in data.Ventas)
            {
                ventas.Filas.Add(new object?[]
                {
                    venta.Fecha.ToString("dd/MM/yyyy", Cultura),
                    venta.Cultivo,
                    venta.Lote,
                    venta.Campo,
                    venta.Cantidad,
                    venta.Unidad,
                    venta.CantidadToneladas,
                    venta.PrecioTonelada,
                    venta.Moneda,
                    venta.PrecioToneladaARS,
                    venta.PrecioToneladaUSD,
                    venta.TipoCambio,
                    venta.TotalARS,
                    venta.TotalUSD,
                    venta.Comprador,
                    venta.Observacion
                });
            }
            hojas.Add(ventas);

            var labores = new HojaXlsx { Nombre = "Labores" };
            labores.Filas.Add(new object?[]
            {
                "Tipo", "Fecha", "Cultivo", "Lote", "Campo", "Moneda", "Costo", "CostoARS", "CostoUSD", "Observacion"
            });
            foreach (var labor in data.Labores)
            {
                labores.Filas.Add(new object?[]
                {
                    labor.Tipo,
                    labor.Fecha.ToString("dd/MM/yyyy", Cultura),
                    labor.Cultivo,
                    labor.Lote,
                    labor.Campo,
                    labor.Moneda,
                    labor.Costo,
                    labor.CostoARS,
                    labor.CostoUSD,
                    labor.Observacion
                });
            }
            hojas.Add(labores);

            var totales = new HojaXlsx { Nombre = "Totales" };
            totales.Filas.Add(new object?[] { "Concepto", "ARS", "USD", "Origen / Alcance" });
            totales.Filas.Add(new object?[]
            {
                "Total labores",
                data.Totales.LaboresARS,
                data.Totales.LaboresUSD,
                data.FiltradoPorCampoOLote ? "Labores filtradas por campo/lote" : "Labores de la campaña"
            });
            totales.Filas.Add(new object?[]
            {
                "Total gastos",
                data.Totales.GastosARS,
                data.Totales.GastosUSD,
                "Campaña completa (no se imputa por campo/lote)"
            });
            totales.Filas.Add(new object?[]
            {
                "Total compras (informativo, ya incluidas en gastos)",
                data.Totales.ComprasARS,
                data.Totales.ComprasUSD,
                "Campaña completa (informativo, no se suma en costos)"
            });
            totales.Filas.Add(new object?[]
            {
                "Total costos (labores + gastos)",
                data.Totales.CostosARS,
                data.Totales.CostosUSD,
                "Labores + gastos; compras no se suman dos veces"
            });
            totales.Filas.Add(new object?[]
            {
                "Total ingresos",
                data.Totales.IngresosARS,
                data.Totales.IngresosUSD,
                data.FiltradoPorCampoOLote
                    ? "Ventas no anuladas filtradas por campo/lote (sin ventas de nivel campaña)"
                    : "Ventas de granos no anuladas de la campaña"
            });
            totales.Filas.Add(new object?[]
            {
                "Margen real",
                data.Totales.MargenRealARS,
                data.Totales.MargenRealUSD,
                "Ingresos - costos (labores + gastos)"
            });
            hojas.Add(totales);

            var resultados = new HojaXlsx { Nombre = "Resultados" };
            resultados.Filas.Add(new object?[] { "Metrica", "Valor" });
            resultados.Filas.Add(new object?[] { "Cantidad de ventas", data.Resultados.CantidadVentas });
            resultados.Filas.Add(new object?[] { "Toneladas vendidas", data.Resultados.ToneladasVendidas });
            hojas.Add(resultados);

            var porCultivo = new HojaXlsx { Nombre = "TotalesPorCultivo" };
            porCultivo.Filas.Add(new object?[]
            {
                "Cultivo", "LaboresARS", "LaboresUSD", "GastosARS", "GastosUSD",
                "IngresosARS", "IngresosUSD", "MargenARS", "MargenUSD"
            });
            foreach (var cultivo in data.TotalesPorCultivo)
            {
                porCultivo.Filas.Add(new object?[]
                {
                    cultivo.Cultivo,
                    cultivo.LaboresARS,
                    cultivo.LaboresUSD,
                    cultivo.GastosARS,
                    cultivo.GastosUSD,
                    cultivo.IngresosARS,
                    cultivo.IngresosUSD,
                    cultivo.MargenARS,
                    cultivo.MargenUSD
                });
            }
            hojas.Add(porCultivo);

            return hojas;
        }

        private static void EscribirEntrada(ZipArchive zip, string ruta, string contenido)
        {
            var entrada = zip.CreateEntry(ruta, CompressionLevel.Optimal);
            using var stream = entrada.Open();
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(contenido);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static string ConstruirContentTypes(int cantidadHojas)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Types xmlns=\"").Append(NsContentTypes).Append("\">");
            sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            for (var i = 1; i <= cantidadHojas; i++)
            {
                sb.Append("<Override PartName=\"/xl/worksheets/sheet")
                    .Append(i)
                    .Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            }
            sb.Append("</Types>");
            return sb.ToString();
        }

        private static string ConstruirRootRels()
            => "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
             + $"<Relationships xmlns=\"{NsPackageRel}\">"
             + "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>"
             + "</Relationships>";

        private static string ConstruirWorkbook(List<HojaXlsx> hojas)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<workbook xmlns=\"").Append(NsMain).Append("\" xmlns:r=\"").Append(NsRel).Append("\"><sheets>");
            for (var i = 0; i < hojas.Count; i++)
            {
                var nombre = SanitizarNombreHoja(hojas[i].Nombre);
                sb.Append("<sheet name=\"").Append(SecurityElement.Escape(nombre))
                    .Append("\" sheetId=\"").Append(i + 1)
                    .Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
            }
            sb.Append("</sheets></workbook>");
            return sb.ToString();
        }

        private static string ConstruirWorkbookRels(int cantidadHojas)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<Relationships xmlns=\"").Append(NsPackageRel).Append("\">");
            for (var i = 1; i <= cantidadHojas; i++)
            {
                sb.Append("<Relationship Id=\"rId").Append(i)
                    .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet")
                    .Append(i).Append(".xml\"/>");
            }
            sb.Append("<Relationship Id=\"rId").Append(cantidadHojas + 1)
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            sb.Append("</Relationships>");
            return sb.ToString();
        }

        private static string ConstruirWorksheet(HojaXlsx hoja)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"").Append(NsMain).Append("\"><sheetData>");

            for (var i = 0; i < hoja.Filas.Count; i++)
            {
                var numeroFila = i + 1;
                var fila = hoja.Filas[i];
                sb.Append("<row r=\"").Append(numeroFila).Append("\">");
                for (var j = 0; j < fila.Length; j++)
                {
                    var valor = fila[j];
                    if (valor == null)
                        continue;

                    var referencia = ReferenciaCelda(j + 1, numeroFila);
                    switch (valor)
                    {
                        case decimal numeroDecimal:
                            sb.Append("<c r=\"").Append(referencia).Append("\" s=\"1\"><v>")
                                .Append(numeroDecimal.ToString(CultureInfo.InvariantCulture))
                                .Append("</v></c>");
                            break;
                        case int numeroEntero:
                            sb.Append("<c r=\"").Append(referencia).Append("\"><v>")
                                .Append(numeroEntero.ToString(CultureInfo.InvariantCulture))
                                .Append("</v></c>");
                            break;
                        default:
                            var texto = SanitizarTextoCelda(valor.ToString());
                            sb.Append("<c r=\"").Append(referencia).Append("\" t=\"inlineStr\"><is><t xml:space=\"preserve\">")
                                .Append(SecurityElement.Escape(texto))
                                .Append("</t></is></c>");
                            break;
                    }
                }
                sb.Append("</row>");
            }

            sb.Append("</sheetData></worksheet>");
            return sb.ToString();
        }

        private static string ReferenciaCelda(int columna, int fila)
        {
            var letras = new StringBuilder();
            var actual = columna;
            while (actual > 0)
            {
                actual--;
                letras.Insert(0, (char)('A' + actual % 26));
                actual /= 26;
            }
            return letras.Append(fila).ToString();
        }

        private static string SanitizarNombreHoja(string nombre)
        {
            var invalidos = new[] { '\\', '/', '?', '*', '[', ']', ':' };
            var limpio = new string((nombre ?? string.Empty).Where(c => !invalidos.Contains(c)).ToArray());
            if (string.IsNullOrWhiteSpace(limpio))
                limpio = "Hoja";
            return limpio.Length > 31 ? limpio[..31] : limpio;
        }

        private static string SanitizarTextoCelda(string? texto)
        {
            if (string.IsNullOrEmpty(texto))
                return string.Empty;

            var sb = new StringBuilder(texto.Length);
            foreach (var c in texto)
            {
                if (c == '\t' || c == '\n' || c == '\r')
                {
                    sb.Append(' ');
                }
                else if (c >= 0x20 && c != 0xFFFE && c != 0xFFFF)
                {
                    sb.Append(c);
                }
            }

            return sb.Length > 32767 ? sb.ToString(0, 32767) : sb.ToString();
        }

        private const string EstilosXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
            "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
            "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"2\">" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"2\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
            "</cellXfs>" +
            "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
            "</styleSheet>";
    }
}
