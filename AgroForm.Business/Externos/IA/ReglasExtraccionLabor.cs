using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;

namespace AgroForm.Business.Externos.IA
{
    /// <summary>
    /// Fallback determinístico por reglas cuando el proveedor de IA no está
    /// configurado o falla. Solo interpreta patrones simples en español; los
    /// campos que no reconoce quedan vacíos para que el validador pida
    /// aclaración contra los catálogos reales de la licencia.
    /// </summary>
    public static class ReglasExtraccionLabor
    {
        private const string PatronNumero = @"(\d+(?:[.,]\d+)?)";
        private const string PatronUnidad =
            @"(l\s*/\s*ha|lt\s*/\s*ha|lts\s*/\s*ha|litros?\s*/\s*ha|kg\s*/\s*ha|kilos?\s*/\s*ha|ml\s*/\s*ha|cc\s*/\s*ha|g\s*/\s*ha|kg|kilos?|litros?|lts?|l|ml|cc|g)\b";

        private static readonly Regex RegexDosisUnidad = new(
            PatronNumero + @"\s*" + PatronUnidad,
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexSuperficie = new(
            PatronNumero + @"\s*(?:ha|hectareas?)\b(?!\s*/)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexLote = new(
            @"\blote\s+([a-z0-9]+)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RegexCosto = new(
            @"(?:\$|usd|us\$|dolares?)?\s*" + PatronNumero + @"\s*(mil|k)?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static BorradorCapturaDto Extraer(ExtraccionLaborRequest request)
        {
            var textoOriginal = request.Texto?.Trim() ?? string.Empty;
            var normalizado = CapturaTextoHelper.Normalizar(textoOriginal);
            var resultado = new BorradorCapturaDto
            {
                Observacion = CapturaTextoHelper.Truncar(textoOriginal, 500),
                Fecha = request.FechaReferencia == default
                    ? TimeHelper.GetArgentinaTime().Date
                    : request.FechaReferencia.Date,
                Confianza = 0.6,
                Faltantes = new List<string>(),
                Ambiguedades = new List<string>()
            };

            if (string.IsNullOrWhiteSpace(normalizado))
            {
                if (request.Imagen != null && request.Imagen.Length > 0)
                {
                    resultado.Ambiguedades.Add(
                        "Recibimos una imagen sin texto. Describí la labor o cargala desde la web.");
                }
                return resultado;
            }

            if (normalizado.Contains("anteayer", StringComparison.Ordinal))
                resultado.Fecha = resultado.Fecha.Value.AddDays(-2);
            else if (normalizado.Contains("ayer", StringComparison.Ordinal))
                resultado.Fecha = resultado.Fecha.Value.AddDays(-1);

            if (EsGasto(normalizado))
            {
                ExtraerGasto(normalizado, resultado);
                return resultado;
            }

            ExtraerLabor(normalizado, request.Catalogos, resultado);
            return resultado;
        }

        private static bool EsGasto(string normalizado)
        {
            return normalizado.Contains("gast", StringComparison.Ordinal)
                || normalizado.Contains("pague", StringComparison.Ordinal)
                || normalizado.Contains("compre", StringComparison.Ordinal);
        }

        private static void ExtraerGasto(string normalizado, BorradorCapturaDto resultado)
        {
            resultado.Tipo = "Gasto";
            resultado.TipoGasto = DetectarTipoGasto(normalizado);
            resultado.Observacion = resultado.Observacion ?? normalizado;

            var match = RegexCosto.Match(normalizado);
            if (match.Success)
            {
                var valor = CapturaTextoHelper.ParsearDecimal(match.Groups[1].Value);
                if (valor.HasValue)
                {
                    var multiplicador = match.Groups[2].Success ? 1000m : 1m;
                    resultado.Costo = valor.Value * multiplicador;
                }
            }

            resultado.EsDolar = normalizado.Contains("usd", StringComparison.Ordinal)
                || normalizado.Contains("dolar", StringComparison.Ordinal)
                || normalizado.Contains("u$s", StringComparison.Ordinal);
        }

        private static string DetectarTipoGasto(string normalizado)
        {
            if (normalizado.Contains("sueldo", StringComparison.Ordinal)
                || normalizado.Contains("salario", StringComparison.Ordinal))
                return "Sueldo";
            if (normalizado.Contains("combustible", StringComparison.Ordinal)
                || normalizado.Contains("gasoil", StringComparison.Ordinal)
                || normalizado.Contains("nafta", StringComparison.Ordinal))
                return "Combustible";
            if (normalizado.Contains("mantenimiento", StringComparison.Ordinal)
                || normalizado.Contains("reparacion", StringComparison.Ordinal))
                return "Mantenimiento";
            if (normalizado.Contains("impuesto", StringComparison.Ordinal)
                || normalizado.Contains("tasa", StringComparison.Ordinal)
                || normalizado.Contains("iva", StringComparison.Ordinal))
                return "Impuestos";
            if (normalizado.Contains("insumo", StringComparison.Ordinal)
                || normalizado.Contains("semilla", StringComparison.Ordinal)
                || normalizado.Contains("fertilizante", StringComparison.Ordinal))
                return "Insumos";
            return "Otros";
        }

        private static void ExtraerLabor(string normalizado, CatalogosIA catalogos, BorradorCapturaDto resultado)
        {
            resultado.Tipo = "Labor";

            if (normalizado.Contains("pulveric", StringComparison.Ordinal)
                || normalizado.Contains("pulveriz", StringComparison.Ordinal)
                || normalizado.Contains("fumigu", StringComparison.Ordinal)
                || normalizado.Contains("aplic", StringComparison.Ordinal))
            {
                resultado.TipoLabor = "Pulverizacion";
            }
            else if (normalizado.Contains("fertilic", StringComparison.Ordinal)
                     || normalizado.Contains("fertiliz", StringComparison.Ordinal)
                     || normalizado.Contains("abon", StringComparison.Ordinal))
            {
                resultado.TipoLabor = "Fertilizacion";
            }
            else if (normalizado.Contains("sembr", StringComparison.Ordinal))
            {
                resultado.TipoLabor = "Siembra";
            }
            else if (normalizado.Contains("labor", StringComparison.Ordinal)
                     || normalizado.Contains("trabaj", StringComparison.Ordinal))
            {
                resultado.TipoLabor = "OtrasLabores";
            }

            var tipo = resultado.TipoLabor;

            // Lote por nombre de catálogo (contiene palabra) o por "lote N".
            var lotesDetectados = BuscarNombresEnTexto(normalizado, catalogos.Lotes);
            if (lotesDetectados.Count == 1)
                resultado.Lote = lotesDetectados[0];
            else if (lotesDetectados.Count > 1)
                resultado.Ambiguedades!.Add("El mensaje menciona más de un lote.");
            else
            {
                var matchLote = RegexLote.Match(normalizado);
                if (matchLote.Success)
                    resultado.Lote = matchLote.Groups[1].Value;
            }

            if (tipo == "Pulverizacion")
            {
                var productos = catalogos.ProductosAgroquimicos
                    .Concat(catalogos.ProductosStock)
                    .ToList();
                AsignarProducto(normalizado, productos, resultado);
            }
            else if (tipo == "Fertilizacion")
            {
                var productos = catalogos.Nutrientes
                    .Concat(catalogos.TiposFertilizante)
                    .Concat(catalogos.ProductosStock)
                    .ToList();
                AsignarProducto(normalizado, productos, resultado);
            }
            else if (tipo == "Siembra")
            {
                var cultivos = BuscarNombresEnTexto(normalizado, catalogos.Cultivos);
                if (cultivos.Count == 1)
                    resultado.Cultivo = cultivos[0];
                else if (cultivos.Count > 1)
                    resultado.Ambiguedades!.Add("El mensaje menciona más de un cultivo.");
            }

            var matchUnidad = RegexDosisUnidad.Match(normalizado);
            if (matchUnidad.Success)
            {
                var valor = CapturaTextoHelper.ParsearDecimal(matchUnidad.Groups[1].Value);
                var unidad = Regex.Replace(matchUnidad.Groups[2].Value, @"\s+", string.Empty).ToLowerInvariant();
                if (valor.HasValue)
                {
                    switch (tipo)
                    {
                        case "Pulverizacion":
                        case "Fertilizacion":
                            resultado.Dosis = valor.Value;
                            resultado.Unidad = unidad;
                            break;
                        case "Siembra":
                            if (unidad.Contains("/ha"))
                            {
                                resultado.Densidad = valor.Value;
                                resultado.Unidad = unidad;
                            }
                            else
                            {
                                resultado.Cantidad = valor.Value;
                                resultado.Unidad = unidad;
                            }
                            break;
                    }
                }
            }

            if (tipo == "Siembra")
            {
                var matchSuperficie = RegexSuperficie.Match(normalizado);
                if (matchSuperficie.Success)
                {
                    var superficie = CapturaTextoHelper.ParsearDecimal(matchSuperficie.Groups[1].Value);
                    if (superficie.HasValue)
                        resultado.Superficie = superficie.Value;
                }
            }

            if (normalizado.Contains("costo", StringComparison.Ordinal)
                || normalizado.Contains("$", StringComparison.Ordinal))
            {
                var textoCosto = normalizado;
                var indiceSigno = normalizado.IndexOf('$');
                var indiceCosto = normalizado.IndexOf("costo", StringComparison.Ordinal);
                if (indiceSigno >= 0)
                    textoCosto = normalizado[indiceSigno..];
                else if (indiceCosto >= 0)
                    textoCosto = normalizado[indiceCosto..];

                var matchCosto = RegexCosto.Match(textoCosto);
                if (matchCosto.Success)
                {
                    var valor = CapturaTextoHelper.ParsearDecimal(matchCosto.Groups[1].Value);
                    if (valor.HasValue)
                        resultado.Costo = valor.Value * (matchCosto.Groups[2].Success ? 1000m : 1m);
                }
            }

            resultado.EsDolar = normalizado.Contains("usd", StringComparison.Ordinal)
                || normalizado.Contains("dolar", StringComparison.Ordinal)
                || normalizado.Contains("u$s", StringComparison.Ordinal);
        }

        private static void AsignarProducto(string normalizado, List<ItemCatalogoIA> productos, BorradorCapturaDto resultado)
        {
            var detectados = BuscarNombresEnTexto(normalizado, productos);
            if (detectados.Count == 1)
                resultado.Producto = detectados[0];
            else if (detectados.Count > 1)
                resultado.Ambiguedades!.Add("El mensaje menciona más de un producto.");
        }

        private static List<string> BuscarNombresEnTexto(string normalizado, IEnumerable<ItemCatalogoIA>? items)
        {
            var encontrados = new List<string>();
            if (items == null)
                return encontrados;

            foreach (var item in items)
            {
                var nombre = CapturaTextoHelper.Normalizar(item.Nombre);
                if (string.IsNullOrWhiteSpace(nombre))
                    continue;
                if (Regex.IsMatch(normalizado, $@"(^|\W){Regex.Escape(nombre)}($|\W)"))
                    encontrados.Add(item.Nombre);
            }

            return encontrados
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
