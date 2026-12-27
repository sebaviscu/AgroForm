using System.Globalization;
using System.Text;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Render CSV UTF-8 (BOM), separador ';' y coma decimal es-AR desde el
    /// dataset contable. Mantiene el formato histórico del export.
    /// </summary>
    internal static class ExportContableCsvWriter
    {
        private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

        public static byte[] Generar(ExportContableDataset data)
        {
            var sb = new StringBuilder();

            void Fila(params string?[] campos)
            {
                for (var i = 0; i < campos.Length; i++)
                {
                    if (i > 0)
                        sb.Append(';');
                    sb.Append(EscaparCsv(campos[i]));
                }
                sb.Append("\r\n");
            }

            void Vacia() => sb.Append("\r\n");

            Fila(ExportContableDataset.Titulo);
            Fila("Campaña", data.CampaniaNombre);
            Fila("Campo", data.CampoNombre ?? "Todos");
            Fila("Lote", data.LoteNombre ?? "Todos");
            Fila("Generado", data.Generado.ToString("dd/MM/yyyy HH:mm", Cultura));
            Fila("Formato", "CSV UTF-8 (BOM), separador ';', decimales coma es-AR");
            Fila("Alcance gastos y compras", "Campaña completa (no se imputan por campo/lote)");
            Fila("Alcance labores y ventas", data.FiltradoPorCampoOLote
                ? "Filtrados por campo/lote seleccionado (ventas sin lote excluidas)"
                : "Campaña completa");
            Vacia();

            Fila("GASTOS");
            Fila("Tipo", "Fecha", "Observacion", "Moneda", "Costo", "CostoARS", "CostoUSD");
            foreach (var gasto in data.Gastos)
            {
                Fila(
                    gasto.Tipo,
                    gasto.Fecha.ToString("dd/MM/yyyy", Cultura),
                    gasto.Observacion,
                    gasto.Moneda,
                    Numero(gasto.Costo),
                    Numero(gasto.CostoARS),
                    Numero(gasto.CostoUSD));
            }
            Vacia();

            Fila("COMPRAS");
            Fila("Fecha", "Proveedor", "NumeroComprobante", "NumeroRemito", "FechaRemito", "Producto",
                "RegistroSENASA", "PrincipioActivo", "CarenciaDias", "PeriodoReingresoHoras",
                "Cantidad", "PrecioUnitario", "Subtotal", "TotalARS", "TotalUSD", "Moneda", "IdGasto");
            foreach (var compra in data.Compras)
            {
                Fila(
                    compra.Fecha.ToString("dd/MM/yyyy", Cultura),
                    compra.Proveedor,
                    compra.NumeroComprobante,
                    compra.NumeroRemito,
                    compra.FechaRemito?.ToString("dd/MM/yyyy", Cultura) ?? string.Empty,
                    compra.Producto,
                    compra.RegistroSENASA,
                    compra.PrincipioActivo,
                    compra.CarenciaDias?.ToString(Cultura) ?? string.Empty,
                    compra.PeriodoReingresoHoras?.ToString(Cultura) ?? string.Empty,
                    Numero(compra.Cantidad),
                    Numero(compra.PrecioUnitario),
                    Numero(compra.Subtotal),
                    Numero(compra.TotalARS),
                    Numero(compra.TotalUSD),
                    compra.Moneda,
                    compra.IdGasto?.ToString(Cultura) ?? string.Empty);
            }
            Vacia();

            Fila("VENTAS DE GRANOS");
            Fila("Fecha", "Cultivo", "Lote", "Campo", "Cantidad", "Unidad", "CantidadToneladas",
                "PrecioTonelada", "Moneda", "PrecioToneladaARS", "PrecioToneladaUSD", "TipoCambio",
                "TotalARS", "TotalUSD", "Comprador", "Observacion");
            foreach (var venta in data.Ventas)
            {
                Fila(
                    venta.Fecha.ToString("dd/MM/yyyy", Cultura),
                    venta.Cultivo,
                    venta.Lote,
                    venta.Campo,
                    Numero(venta.Cantidad),
                    venta.Unidad,
                    Numero(venta.CantidadToneladas),
                    Numero(venta.PrecioTonelada),
                    venta.Moneda,
                    Numero(venta.PrecioToneladaARS),
                    Numero(venta.PrecioToneladaUSD),
                    Numero(venta.TipoCambio),
                    Numero(venta.TotalARS),
                    Numero(venta.TotalUSD),
                    venta.Comprador,
                    venta.Observacion);
            }
            Vacia();

            Fila("LABORES");
            Fila("Tipo", "Fecha", "Cultivo", "Lote", "Campo", "Moneda", "Costo", "CostoARS", "CostoUSD", "Observacion");
            foreach (var labor in data.Labores)
            {
                Fila(
                    labor.Tipo,
                    labor.Fecha.ToString("dd/MM/yyyy", Cultura),
                    labor.Cultivo,
                    labor.Lote,
                    labor.Campo,
                    labor.Moneda,
                    Numero(labor.Costo),
                    Numero(labor.CostoARS),
                    Numero(labor.CostoUSD),
                    labor.Observacion);
            }
            Vacia();

            Fila("TOTALES");
            Fila("Concepto", "ARS", "USD");
            Fila("Total labores", Numero(data.Totales.LaboresARS), Numero(data.Totales.LaboresUSD));
            Fila("Total gastos", Numero(data.Totales.GastosARS), Numero(data.Totales.GastosUSD));
            Fila("Total compras (informativo, ya incluidas en gastos)", Numero(data.Totales.ComprasARS), Numero(data.Totales.ComprasUSD));
            Fila("Total costos (labores + gastos)", Numero(data.Totales.CostosARS), Numero(data.Totales.CostosUSD));
            Fila("Total ingresos", Numero(data.Totales.IngresosARS), Numero(data.Totales.IngresosUSD));
            Fila("Margen real", Numero(data.Totales.MargenRealARS), Numero(data.Totales.MargenRealUSD));
            Fila("Nota: los gastos y compras corresponden a la campaña completa y no se imputan por campo/lote.");
            if (data.FiltradoPorCampoOLote)
            {
                Fila("Nota: las labores y ventas listadas están filtradas por campo/lote; las ventas sin lote se excluyen.");
            }
            Vacia();

            Fila("RESULTADOS");
            Fila("Metrica", "Valor");
            Fila("Cantidad de ventas", data.Resultados.CantidadVentas.ToString(Cultura));
            Fila("Toneladas vendidas", Numero(data.Resultados.ToneladasVendidas));
            Vacia();

            Fila("TOTALES POR CULTIVO");
            Fila("Cultivo", "LaboresARS", "LaboresUSD", "GastosARS", "GastosUSD",
                "IngresosARS", "IngresosUSD", "MargenARS", "MargenUSD");
            foreach (var totales in data.TotalesPorCultivo)
            {
                Fila(
                    totales.Cultivo,
                    Numero(totales.LaboresARS),
                    Numero(totales.LaboresUSD),
                    Numero(totales.GastosARS),
                    Numero(totales.GastosUSD),
                    Numero(totales.IngresosARS),
                    Numero(totales.IngresosUSD),
                    Numero(totales.MargenARS),
                    Numero(totales.MargenUSD));
            }

            return Encoding.UTF8.GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
                .ToArray();
        }

        internal static string Numero(decimal? valor)
            => valor.HasValue ? valor.Value.ToString("0.00", Cultura) : string.Empty;

        internal static string Numero(decimal valor)
            => valor.ToString("0.00", Cultura);

        internal static string EscaparCsv(string? valor)
        {
            if (string.IsNullOrEmpty(valor))
                return string.Empty;

            // Mitiga inyección de fórmulas CSV al abrir en Excel/Sheets,
            // sin alterar números negativos válidos.
            var texto = valor;
            if (texto.Length > 0
                && (texto[0] == '=' || texto[0] == '+' || texto[0] == '-' || texto[0] == '@')
                && !(texto[0] != '@' && texto[0] != '='
                     && (decimal.TryParse(texto, NumberStyles.Number, Cultura, out _)
                         || decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out _))))
                texto = "'" + texto;

            if (texto.Contains(';') || texto.Contains('"') || texto.Contains('\n') || texto.Contains('\r'))
                return "\"" + texto.Replace("\"", "\"\"") + "\"";

            return texto;
        }
    }
}
