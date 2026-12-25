using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace AgroForm.Business.Services
{
    public partial class ImportacionService
    {
        private const decimal AreaMaximaHa = 999999.9999m;
        private const int MaxColumnasTabla = 64;
        private const int MaxFilaXlsx = 1048576;

        private static readonly Regex ReferenciaCeldaXlsxRegex = new(
            @"^([A-Za-z]{1,3})([1-9][0-9]{0,6})$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private sealed class LimiteFilasImportacionException : Exception
        {
        }

        private sealed class LimiteTamanoXlsxException : Exception
        {
        }

        private sealed class PreparacionImportacion
        {
            public ResultadoParseo Resultado { get; init; } = new();
            public Dictionary<string, int> CamposExistentes { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class ResultadoParseo
        {
            public string Formato { get; init; } = string.Empty;
            public string? CampoArchivo { get; init; }
            public List<FilaCruda> Filas { get; init; } = new();
        }

        private sealed class FilaCruda
        {
            public int NumeroFila { get; init; }
            public string? CampoNombre { get; set; }
            public string? LoteNombre { get; set; }
            public decimal? SuperficieHectareas { get; set; }
            public double? Latitud { get; set; }
            public double? Longitud { get; set; }
            public string? Ubicacion { get; set; }
            public PoligonoImportado? Poligono { get; set; }
            public List<string> Errores { get; } = new();
            public string Estado { get; set; } = "Valida";
            public string Mensaje { get; set; } = string.Empty;
        }

        private sealed class PoligonoImportado
        {
            public string GeoJson { get; init; } = string.Empty;
            public string CoordenadasCampoJson { get; init; } = string.Empty;
            public decimal AreaHa { get; init; }
            public double CentroLat { get; init; }
            public double CentroLng { get; init; }
            public string BoundsJson { get; init; } = string.Empty;
        }

        private sealed class HojaXlsxLeida
        {
            public List<List<string>> Registros { get; } = new();
            public Dictionary<int, List<string>> ErroresPorFila { get; } = new();
        }

        private sealed class XlsxEstilos
        {
            public static readonly XlsxEstilos Vacio = new(new HashSet<int>(), Array.Empty<int>());

            private readonly HashSet<int> _formatosFecha;
            private readonly int[] _numFmtPorEstilo;

            public XlsxEstilos(HashSet<int> formatosFecha, int[] numFmtPorEstilo)
            {
                _formatosFecha = formatosFecha;
                _numFmtPorEstilo = numFmtPorEstilo;
            }

            public bool EsFecha(int estilo)
            {
                return estilo < _numFmtPorEstilo.Length
                    && _formatosFecha.Contains(_numFmtPorEstilo[estilo]);
            }
        }

        private sealed class PoligonoGeometria
        {
            public List<(double Lon, double Lat)> Exterior { get; init; } = new();
            public List<List<(double Lon, double Lat)>> Huecos { get; } = new();
        }

        private sealed class PoligonoNormalizado
        {
            public List<(double Lon, double Lat)> Exterior { get; init; } = new();
            public List<List<(double Lon, double Lat)>> Huecos { get; init; } = new();
            public double AreaNeta { get; init; }
        }

        private static readonly Dictionary<string, string> AliasEncabezados = new(StringComparer.Ordinal)
        {
            ["campo"] = "campo",
            ["nombrecampo"] = "campo",
            ["camponombre"] = "campo",
            ["lote"] = "lote",
            ["nombrelote"] = "lote",
            ["lotenombre"] = "lote",
            ["superficie"] = "superficie",
            ["superficieha"] = "superficie",
            ["superficiehectareas"] = "superficie",
            ["superficiehectarea"] = "superficie",
            ["superficiehas"] = "superficie",
            ["ha"] = "superficie",
            ["has"] = "superficie",
            ["hectarea"] = "superficie",
            ["hectareas"] = "superficie",
            ["sup"] = "superficie",
            ["latitud"] = "latitud",
            ["lat"] = "latitud",
            ["longitud"] = "longitud",
            ["lon"] = "longitud",
            ["lng"] = "longitud",
            ["long"] = "longitud",
            ["ubicacion"] = "ubicacion"
        };

        private OperationResult<ResultadoParseo> Parsear(string nombreArchivo, byte[] contenido)
        {
            var extension = Path.GetExtension((nombreArchivo ?? string.Empty).Trim()).ToLowerInvariant();

            try
            {
                switch (extension)
                {
                    case ".csv":
                        return ParsearDelimitado(contenido, "CSV");
                    case ".tsv":
                        return ParsearDelimitado(contenido, "TSV");
                    case ".xlsx":
                        return ParsearXlsx(contenido);
                    case ".kml":
                        return ParsearKml(contenido);
                    case ".geojson":
                    case ".json":
                        return ParsearGeoJson(contenido);
                    default:
                        return OperationResult<ResultadoParseo>.Failure(
                            "Formato no soportado. Usá CSV, TSV, XLSX, KML o GeoJSON.",
                            "FORMATO_NO_SOPORTADO");
                }
            }
            catch (LimiteFilasImportacionException)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");
            }
            catch (FormatException)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo tiene un formato inválido.", "FORMATO_INVALIDO");
            }
        }

        // ============================================================
        // CSV / TSV
        // ============================================================

        private OperationResult<ResultadoParseo> ParsearDelimitado(byte[] contenido, string formato)
        {
            var texto = DecodificarTexto(contenido);
            var primeraLinea = ObtenerPrimeraLineaNoVacia(texto);
            var separador = DetectarSeparador(primeraLinea);
            var registros = ParsearRegistros(texto, separador, out var error);

            if (error != null)
                return OperationResult<ResultadoParseo>.Failure(error, "FORMATO_INVALIDO");

            return ProcesarTabla(registros, formato);
        }

        private static string DecodificarTexto(byte[] contenido)
        {
            string texto;

            try
            {
                texto = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                    .GetString(contenido);
            }
            catch (DecoderFallbackException)
            {
                texto = Encoding.Latin1.GetString(contenido);
            }

            if (texto.StartsWith('\uFEFF'))
                texto = texto.Substring(1);

            return texto;
        }

        private static string ObtenerPrimeraLineaNoVacia(string texto)
        {
            var lineas = texto.Split(new[] { '\r', '\n' }, StringSplitOptions.None);

            foreach (var linea in lineas)
            {
                if (!string.IsNullOrWhiteSpace(linea))
                    return linea;
            }

            return string.Empty;
        }

        private static char DetectarSeparador(string linea)
        {
            var comas = 0;
            var puntoYComas = 0;
            var tabs = 0;
            var enComillas = false;

            foreach (var caracter in linea)
            {
                if (caracter == '"')
                {
                    enComillas = !enComillas;
                    continue;
                }

                if (enComillas)
                    continue;

                if (caracter == ',')
                    comas++;
                else if (caracter == ';')
                    puntoYComas++;
                else if (caracter == '\t')
                    tabs++;
            }

            if (tabs > 0 && tabs >= puntoYComas && tabs >= comas)
                return '\t';

            if (puntoYComas > 0 && puntoYComas >= comas)
                return ';';

            return ',';
        }

        private List<List<string>> ParsearRegistros(string texto, char separador, out string? error)
        {
            error = null;
            var registros = new List<List<string>>();
            var campos = new List<string>();
            var actual = new StringBuilder();
            var enComillas = false;
            var filasProcesadas = 0;
            var i = 0;

            void AgregarCampo(List<string> lista, StringBuilder builder)
            {
                if (lista.Count >= MaxColumnasTabla)
                    throw new FormatException("El archivo supera el máximo de columnas permitidas.");

                lista.Add(builder.ToString());
            }

            while (i < texto.Length)
            {
                var caracter = texto[i];

                if (enComillas)
                {
                    if (caracter == '"')
                    {
                        if (i + 1 < texto.Length && texto[i + 1] == '"')
                        {
                            actual.Append('"');
                            i += 2;
                            continue;
                        }

                        enComillas = false;
                        i++;
                        continue;
                    }

                    actual.Append(caracter);
                    i++;
                    continue;
                }

                if (caracter == '"' && actual.Length == 0)
                {
                    enComillas = true;
                    i++;
                    continue;
                }

                if (caracter == separador)
                {
                    AgregarCampo(campos, actual);
                    actual.Clear();
                    i++;
                    continue;
                }

                if (caracter == '\r' || caracter == '\n')
                {
                    if (caracter == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                        i++;

                    AgregarCampo(campos, actual);
                    actual.Clear();
                    RegistrarRegistro(registros, campos, ref filasProcesadas);
                    campos = new List<string>();
                    i++;
                    continue;
                }

                actual.Append(caracter);
                i++;
            }

            if (enComillas)
            {
                error = "El archivo tiene comillas sin cerrar.";
                return registros;
            }

            if (actual.Length > 0 || campos.Count > 0)
            {
                AgregarCampo(campos, actual);
                RegistrarRegistro(registros, campos, ref filasProcesadas);
            }

            return registros;
        }

        private void RegistrarRegistro(List<List<string>> registros, List<string> campos, ref int filasProcesadas)
        {
            filasProcesadas++;
            if (filasProcesadas > MaxFilas + 1)
                throw new LimiteFilasImportacionException();

            if (campos.Any(c => !string.IsNullOrWhiteSpace(c)))
                registros.Add(campos);
        }

        private OperationResult<ResultadoParseo> ProcesarTabla(
            List<List<string>> registros,
            string formato,
            Dictionary<int, List<string>>? erroresPorFila = null)
        {
            if (registros.Count == 0)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo está vacío.", "ARCHIVO_VACIO");
            }

            var encabezado = registros[0];
            var indices = MapearEncabezado(encabezado, out var errorEncabezado);
            if (errorEncabezado != null)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    errorEncabezado, "ENCABEZADO_INVALIDO");
            }

            if (!indices.ContainsKey("campo") && !indices.ContainsKey("lote"))
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "No se reconoció una columna de Campo o Lote en el encabezado.",
                    "ENCABEZADO_INVALIDO");
            }

            var filas = new List<FilaCruda>();

            for (var i = 1; i < registros.Count; i++)
            {
                var fila = CrearFilaTabular(registros[i], indices, i + 1);
                if (erroresPorFila != null && erroresPorFila.TryGetValue(i, out var erroresFila))
                    fila.Errores.AddRange(erroresFila);
                filas.Add(fila);
            }

            if (filas.Count == 0)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo no contiene filas para importar.", "ARCHIVO_VACIO");
            }

            return OperationResult<ResultadoParseo>.SuccessResult(new ResultadoParseo
            {
                Formato = formato,
                Filas = filas
            });
        }

        private static Dictionary<string, int> MapearEncabezado(List<string> celdas, out string? error)
        {
            error = null;
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);

            for (var i = 0; i < celdas.Count; i++)
            {
                var canonico = CanonizarEncabezado(celdas[i]);
                if (canonico == null)
                    continue;

                if (indices.ContainsKey(canonico))
                {
                    error = $"El encabezado tiene una columna repetida: {celdas[i].Trim()}.";
                    return indices;
                }

                indices[canonico] = i;
            }

            return indices;
        }

        private static string? CanonizarEncabezado(string? celda)
        {
            var normalizado = NormalizarEncabezado(celda);
            return AliasEncabezados.TryGetValue(normalizado, out var canonico) ? canonico : null;
        }

        private static string NormalizarEncabezado(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return string.Empty;

            var descompuesto = valor.Trim().Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(descompuesto.Length);

            foreach (var caracter in descompuesto)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(caracter) == UnicodeCategory.NonSpacingMark)
                    continue;

                if (char.IsLetterOrDigit(caracter))
                    builder.Append(char.ToLowerInvariant(caracter));
            }

            return builder.ToString();
        }

        private FilaCruda CrearFilaTabular(List<string> registro, Dictionary<string, int> indices, int numeroFila)
        {
            string Valor(string clave)
            {
                if (indices.TryGetValue(clave, out var idx) && idx < registro.Count)
                    return registro[idx];
                return string.Empty;
            }

            var fila = new FilaCruda
            {
                NumeroFila = numeroFila,
                CampoNombre = Valor("campo"),
                LoteNombre = Valor("lote"),
                Ubicacion = Valor("ubicacion")
            };

            var superficieTexto = Valor("superficie").Trim();
            if (superficieTexto.Length > 0)
            {
                if (TryParseDecimal(superficieTexto, out var superficie))
                    fila.SuperficieHectareas = superficie;
                else
                    fila.Errores.Add("La superficie no es un número válido.");
            }

            var latTexto = Valor("latitud").Trim();
            var lonTexto = Valor("longitud").Trim();
            var hayLat = latTexto.Length > 0;
            var hayLon = lonTexto.Length > 0;

            if (hayLat != hayLon)
                fila.Errores.Add("Latitud y longitud deben informarse juntas.");

            if (hayLat)
            {
                if (TryParseDecimal(latTexto, out var latitud))
                    fila.Latitud = (double)latitud;
                else
                    fila.Errores.Add("La latitud no es un número válido.");
            }

            if (hayLon)
            {
                if (TryParseDecimal(lonTexto, out var longitud))
                    fila.Longitud = (double)longitud;
                else
                    fila.Errores.Add("La longitud no es un número válido.");
            }

            return fila;
        }

        private static bool TryParseDecimal(string? valor, out decimal numero)
        {
            numero = 0;

            if (string.IsNullOrWhiteSpace(valor))
                return false;

            var texto = valor.Trim()
                .Replace(" ", string.Empty)
                .Replace("\u00A0", string.Empty)
                .Replace("\u2212", "-");

            var tieneComa = texto.IndexOf(',') >= 0;
            var tienePunto = texto.IndexOf('.') >= 0;

            if (tieneComa && tienePunto)
            {
                if (texto.LastIndexOf(',') > texto.LastIndexOf('.'))
                {
                    texto = texto.Replace(".", string.Empty).Replace(',', '.');
                }
                else
                {
                    texto = texto.Replace(",", string.Empty);
                }
            }
            else if (tieneComa)
            {
                if (texto.Count(c => c == ',') > 1)
                    return false;
                texto = texto.Replace(',', '.');
            }
            else if (tienePunto && texto.Count(c => c == '.') > 1)
            {
                texto = texto.Replace(".", string.Empty);
            }

            return decimal.TryParse(
                texto,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out numero);
        }

        // ============================================================
        // XLSX (ZIP + XML, sin dependencias externas)
        // ============================================================

        private OperationResult<ResultadoParseo> ParsearXlsx(byte[] contenido)
        {
            try
            {
                using var stream = new MemoryStream(contenido);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                var limiteDescomprimido = (long)MaxBytes * 20;

                var libro = zip.GetEntry("xl/workbook.xml");
                var relaciones = zip.GetEntry("xl/_rels/workbook.xml.rels");
                var hoja = ObtenerHojaXlsx(zip, libro, relaciones, limiteDescomprimido, out var fecha1904);

                var cadenas = zip.GetEntry("xl/sharedStrings.xml");
                var compartidos = cadenas == null
                    ? new List<string>()
                    : LeerCadenasCompartidas(cadenas, limiteDescomprimido);

                var estilos = LeerEstilosXlsx(zip.GetEntry("xl/styles.xml"), limiteDescomprimido);
                var hojaLeida = LeerHojaXlsx(hoja, compartidos, estilos, fecha1904, limiteDescomprimido);
                return ProcesarTabla(hojaLeida.Registros, "XLSX", hojaLeida.ErroresPorFila);
            }
            catch (LimiteTamanoXlsxException)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo XLSX es demasiado grande para procesar.", "LIMITE_EXCEDIDO");
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is XmlException || ex is FormatException)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo XLSX no es válido.", "FORMATO_INVALIDO");
            }
        }

        private static ZipArchiveEntry ObtenerHojaXlsx(
            ZipArchive zip,
            ZipArchiveEntry? libro,
            ZipArchiveEntry? relaciones,
            long limiteDescomprimido,
            out bool fecha1904)
        {
            fecha1904 = false;

            if (libro == null)
            {
                return zip.GetEntry("xl/worksheets/sheet1.xml")
                    ?? throw new FormatException("El archivo XLSX no tiene una hoja válida.");
            }

            var documentoLibro = LeerXmlEntrada(libro, limiteDescomprimido);
            var hojas = documentoLibro.Descendants()
                .Where(e => e.Name.LocalName == "sheet")
                .ToList();

            if (hojas.Count == 0)
                throw new FormatException("El libro XLSX no tiene hojas.");

            var hoja = hojas.FirstOrDefault(EsHojaVisibleXlsx) ?? hojas[0];
            var workbookPr = documentoLibro.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "workbookPr");
            var date1904 = workbookPr?.Attribute("date1904")?.Value;
            fecha1904 = string.Equals(date1904, "1", StringComparison.Ordinal)
                || string.Equals(date1904, "true", StringComparison.OrdinalIgnoreCase);

            var relacionId = hoja.Attributes()
                .FirstOrDefault(a => a.Name.LocalName == "id")?.Value;
            if (string.IsNullOrWhiteSpace(relacionId))
                throw new FormatException("La hoja XLSX no tiene relación.");

            if (relaciones == null)
                throw new FormatException("El libro XLSX no tiene relaciones.");

            var documentoRelaciones = LeerXmlEntrada(relaciones, limiteDescomprimido);
            var relacion = documentoRelaciones.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "Relationship"
                    && string.Equals(e.Attribute("Id")?.Value, relacionId, StringComparison.Ordinal))
                ?? throw new FormatException("No se encontró la relación de la hoja XLSX.");

            if (string.Equals(relacion.Attribute("TargetMode")?.Value, "External", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Relación de hoja XLSX inválida.");

            var ruta = ResolverRutaHojaXlsx(relacion.Attribute("Target")?.Value);
            return zip.GetEntry(ruta)
                ?? throw new FormatException("No se encontró la hoja XLSX.");
        }

        private static bool EsHojaVisibleXlsx(XElement hoja)
        {
            var estado = hoja.Attribute("state")?.Value?.Trim();
            return !string.Equals(estado, "hidden", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(estado, "veryHidden", StringComparison.OrdinalIgnoreCase);
        }

        private static string ResolverRutaHojaXlsx(string? target)
        {
            if (string.IsNullOrWhiteSpace(target) || target.Contains(':'))
                throw new FormatException("Relación de hoja XLSX inválida.");

            var normalizado = target.Replace('\\', '/').Trim();
            var segmentos = normalizado.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segmentos.Length == 0 || segmentos.Any(s => s == ".." || s == "."))
                throw new FormatException("Relación de hoja XLSX inválida.");

            var ruta = normalizado.StartsWith('/')
                ? string.Join('/', segmentos)
                : "xl/" + string.Join('/', segmentos);

            if (!ruta.StartsWith("xl/", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Relación de hoja XLSX inválida.");

            return ruta;
        }

        private static XDocument LeerXmlEntrada(ZipArchiveEntry entrada, long limiteBytes)
        {
            using var origen = entrada.Open();
            using var memoria = new MemoryStream();
            var buffer = new byte[8192];
            long total = 0;
            int leidos;

            while ((leidos = origen.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += leidos;
                if (total > limiteBytes)
                    throw new LimiteTamanoXlsxException();

                memoria.Write(buffer, 0, leidos);
            }

            memoria.Position = 0;
            using var reader = XmlReader.Create(memoria, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = limiteBytes
            });
            return XDocument.Load(reader);
        }

        private static List<string> LeerCadenasCompartidas(ZipArchiveEntry entry, long limiteBytes)
        {
            var documento = LeerXmlEntrada(entry, limiteBytes);
            var lista = new List<string>();

            foreach (var si in documento.Descendants().Where(e => e.Name.LocalName == "si"))
            {
                var texto = new StringBuilder();
                foreach (var t in si.Descendants().Where(e => e.Name.LocalName == "t"))
                    texto.Append(t.Value);
                lista.Add(texto.ToString());
            }

            return lista;
        }

        private static XlsxEstilos LeerEstilosXlsx(ZipArchiveEntry? entry, long limiteBytes)
        {
            if (entry == null)
                return XlsxEstilos.Vacio;

            var documento = LeerXmlEntrada(entry, limiteBytes);
            var formatosFecha = new HashSet<int>();

            for (var id = 14; id <= 22; id++)
                formatosFecha.Add(id);
            for (var id = 45; id <= 47; id++)
                formatosFecha.Add(id);

            foreach (var numFmt in documento.Descendants().Where(e => e.Name.LocalName == "numFmt"))
            {
                if (!int.TryParse(
                        numFmt.Attribute("numFmtId")?.Value,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var numFmtId))
                {
                    continue;
                }

                if (EsFormatoFechaPersonalizado(numFmt.Attribute("formatCode")?.Value))
                    formatosFecha.Add(numFmtId);
            }

            var cellXfs = documento.Descendants().FirstOrDefault(e => e.Name.LocalName == "cellXfs");
            if (cellXfs == null)
                return new XlsxEstilos(formatosFecha, Array.Empty<int>());

            var estilos = new List<int>();
            foreach (var xf in cellXfs.Elements().Where(e => e.Name.LocalName == "xf"))
            {
                var numFmtId = 0;
                if (int.TryParse(
                        xf.Attribute("numFmtId")?.Value,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var parseado))
                {
                    numFmtId = parseado;
                }

                estilos.Add(numFmtId);
            }

            return new XlsxEstilos(formatosFecha, estilos.ToArray());
        }

        private static bool EsFormatoFechaPersonalizado(string? formatCode)
        {
            if (string.IsNullOrWhiteSpace(formatCode))
                return false;

            var limpio = new StringBuilder();
            var enComillas = false;

            for (var i = 0; i < formatCode.Length; i++)
            {
                var caracter = formatCode[i];

                if (enComillas)
                {
                    if (caracter == '"')
                        enComillas = false;
                    continue;
                }

                if (caracter == '"')
                {
                    enComillas = true;
                    continue;
                }

                if (caracter == '\\' || caracter == '_' || caracter == '*')
                {
                    i++;
                    continue;
                }

                if (caracter == '[')
                {
                    var cierre = formatCode.IndexOf(']', i + 1);
                    if (cierre < 0)
                        break;
                    i = cierre;
                    continue;
                }

                limpio.Append(char.ToLowerInvariant(caracter));
            }

            var texto = limpio.ToString();
            if (texto == "general")
                return false;

            foreach (var caracter in texto)
            {
                if (caracter == 'y' || caracter == 'm' || caracter == 'd' || caracter == 'h' || caracter == 's')
                    return true;
            }

            return false;
        }

        private static bool TryConvertirSerialFecha(string? valor, bool fecha1904, out string texto)
        {
            texto = string.Empty;
            if (!TryParseDouble(valor?.Trim() ?? string.Empty, out var serial))
                return false;

            if (serial < 0 || serial > 2958465.999999)
                return false;

            var dias = Math.Floor(serial);
            var fraccion = serial - dias;
            var minutos = (int)Math.Round(fraccion * 24 * 60, MidpointRounding.AwayFromZero);
            if (minutos >= 1440)
            {
                dias += 1;
                minutos -= 1440;
            }

            if (dias > 2958465)
                return false;

            if (fecha1904)
            {
                var base1904 = new DateTime(1904, 1, 1);
                if (dias >= (DateTime.MaxValue - base1904).TotalDays)
                    return false;

                var fechaConvertida = base1904.AddDays(dias);
                if (minutos != 0)
                    fechaConvertida = fechaConvertida.AddMinutes(minutos);

                texto = minutos == 0
                    ? fechaConvertida.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : fechaConvertida.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                return true;
            }

            if (dias == 0)
            {
                texto = TimeSpan.FromMinutes(minutos).ToString(@"hh\:mm", CultureInfo.InvariantCulture);
                return true;
            }

            if (dias == 60)
                return false;

            var fecha = dias < 60
                ? new DateTime(1899, 12, 31).AddDays(dias)
                : new DateTime(1899, 12, 30).AddDays(dias);

            if (minutos != 0)
                fecha = fecha.AddMinutes(minutos);

            texto = minutos == 0
                ? fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : fecha.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            return true;
        }

        private HojaXlsxLeida LeerHojaXlsx(
            ZipArchiveEntry entry,
            List<string> compartidos,
            XlsxEstilos estilos,
            bool fecha1904,
            long limiteBytes)
        {
            var documento = LeerXmlEntrada(entry, limiteBytes);
            var hoja = new HojaXlsxLeida();
            var filasProcesadas = 0;

            foreach (var row in documento.Descendants().Where(e => e.Name.LocalName == "row"))
            {
                filasProcesadas++;
                if (filasProcesadas > MaxFilas + 1)
                    throw new LimiteFilasImportacionException();

                var celdas = new Dictionary<int, string>();
                var erroresFila = new List<string>();
                var celdasEnFila = 0;
                var siguienteColumna = 0;
                var maxColumnaVista = -1;

                foreach (var celda in row.Elements().Where(e => e.Name.LocalName == "c"))
                {
                    celdasEnFila++;
                    if (celdasEnFila > MaxColumnasTabla)
                        throw new FormatException("La fila XLSX tiene demasiadas celdas.");

                    var referencia = celda.Attribute("r")?.Value;
                    var columna = referencia != null
                        ? ColumnaDeReferencia(referencia)
                        : siguienteColumna;

                    siguienteColumna = columna + 1;
                    if (columna > maxColumnaVista)
                        maxColumnaVista = columna;

                    var valor = LeerValorCelda(
                        celda, compartidos, estilos, fecha1904, erroresFila, referencia);
                    if (!string.IsNullOrWhiteSpace(valor))
                        celdas[columna] = valor;
                }

                if (celdas.Count == 0 && erroresFila.Count == 0)
                    continue;

                var maxColumna = celdas.Count > 0 ? celdas.Keys.Max() : maxColumnaVista;
                var fila = new List<string>(maxColumna + 1);
                for (var i = 0; i <= maxColumna; i++)
                    fila.Add(celdas.TryGetValue(i, out var valor) ? valor : string.Empty);

                hoja.Registros.Add(fila);
                if (erroresFila.Count > 0)
                    hoja.ErroresPorFila[hoja.Registros.Count - 1] = erroresFila;
            }

            return hoja;
        }

        private static int ColumnaDeReferencia(string referencia)
        {
            var coincidencia = ReferenciaCeldaXlsxRegex.Match(referencia);
            if (!coincidencia.Success)
                throw new FormatException("Referencia de celda inválida.");

            var columna = 0;
            foreach (var letra in coincidencia.Groups[1].Value)
                columna = columna * 26 + (char.ToUpperInvariant(letra) - 'A' + 1);

            var fila = int.Parse(coincidencia.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            if (columna > MaxColumnasTabla || fila > MaxFilaXlsx)
                throw new FormatException("Referencia de celda inválida.");

            return columna - 1;
        }

        private static string LeerValorCelda(
            XElement celda,
            List<string> compartidos,
            XlsxEstilos estilos,
            bool fecha1904,
            List<string> erroresFila,
            string? referencia)
        {
            var tipo = celda.Attribute("t")?.Value;
            var nodoValor = celda.Elements().FirstOrDefault(e => e.Name.LocalName == "v");
            var tieneFormula = celda.Elements().Any(e => e.Name.LocalName == "f");

            if (tieneFormula && nodoValor == null)
            {
                erroresFila.Add(DescribirCelda(referencia) + " contiene una fórmula sin valor calculado.");
                return string.Empty;
            }

            if (tipo == "s")
            {
                var valor = nodoValor?.Value;
                if (!int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var indice)
                    || indice < 0
                    || indice >= compartidos.Count)
                {
                    throw new FormatException("Referencia de cadena compartida inválida.");
                }

                return compartidos[indice];
            }

            if (tipo == "inlineStr")
            {
                var enLinea = celda.Elements().FirstOrDefault(e => e.Name.LocalName == "is");
                if (enLinea == null)
                    return string.Empty;

                return string.Concat(
                    enLinea.Descendants()
                        .Where(e => e.Name.LocalName == "t")
                        .Select(e => e.Value));
            }

            if (tipo == "b")
            {
                var valor = nodoValor?.Value?.Trim();
                return valor switch
                {
                    "1" => "VERDADERO",
                    "0" => "FALSO",
                    _ => valor ?? string.Empty
                };
            }

            if (tipo == "e")
            {
                var valorError = nodoValor?.Value?.Trim();
                var descripcion = DescribirCelda(referencia);
                erroresFila.Add(string.IsNullOrEmpty(valorError)
                    ? descripcion + " contiene un error de Excel."
                    : $"{descripcion} contiene un error de Excel ({valorError}).");
                return string.Empty;
            }

            var valorCelda = nodoValor?.Value ?? string.Empty;

            if (tipo == null || tipo == "n")
            {
                var estilo = 0;
                var tieneEstilo = int.TryParse(
                    celda.Attribute("s")?.Value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out estilo)
                    && estilo >= 0;

                if (tieneEstilo
                    && estilos.EsFecha(estilo)
                    && TryConvertirSerialFecha(valorCelda, fecha1904, out var fechaTexto))
                {
                    return fechaTexto;
                }
            }

            return valorCelda;
        }

        private static string DescribirCelda(string? referencia)
        {
            return string.IsNullOrWhiteSpace(referencia) ? "La hoja" : $"La celda {referencia}";
        }

        // ============================================================
        // KML
        // ============================================================

        private OperationResult<ResultadoParseo> ParsearKml(byte[] contenido)
        {
            XDocument documento;

            try
            {
                using var stream = new MemoryStream(contenido);
                using var reader = XmlReader.Create(stream, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null
                });
                documento = XDocument.Load(reader);
            }
            catch (Exception)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo KML no es válido.", "FORMATO_INVALIDO");
            }

            var placemarks = documento.Descendants()
                .Where(e => e.Name.LocalName == "Placemark")
                .ToList();

            if (placemarks.Count == 0)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo KML no contiene lotes para importar.", "ARCHIVO_VACIO");
            }

            if (placemarks.Count > MaxFilas)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");
            }

            var nombreDocumento = documento.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "Document")?
                .Elements()
                .FirstOrDefault(e => e.Name.LocalName == "name")?
                .Value
                .Trim();

            if (string.IsNullOrWhiteSpace(nombreDocumento))
                nombreDocumento = null;

            var filas = new List<FilaCruda>();

            for (var i = 0; i < placemarks.Count; i++)
            {
                var placemark = placemarks[i];
                var fila = new FilaCruda
                {
                    NumeroFila = i + 1,
                    LoteNombre = placemark.Elements()
                        .FirstOrDefault(e => e.Name.LocalName == "name")?.Value ?? string.Empty
                };

                var poligonos = ParsearPoligonosKml(placemark, fila.Errores);
                if (poligonos != null)
                    fila.Poligono = ConstruirPoligono(poligonos, fila.Errores);

                if (string.IsNullOrWhiteSpace(fila.LoteNombre))
                    fila.Errores.Add("El nombre del lote es obligatorio.");

                filas.Add(fila);
            }

            return OperationResult<ResultadoParseo>.SuccessResult(new ResultadoParseo
            {
                Formato = "KML",
                CampoArchivo = nombreDocumento,
                Filas = filas
            });
        }

        private static List<PoligonoGeometria>? ParsearPoligonosKml(XElement placemark, List<string> errores)
        {
            var poligonos = placemark.Descendants()
                .Where(e => e.Name.LocalName == "Polygon")
                .ToList();

            if (poligonos.Count == 0)
            {
                errores.Add("El elemento no tiene un polígono.");
                return null;
            }

            var resultado = new List<PoligonoGeometria>();

            foreach (var poligonoElemento in poligonos)
            {
                var coordenadas = poligonoElemento.Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "outerBoundaryIs")?
                    .Descendants()
                    .FirstOrDefault(e => e.Name.LocalName == "coordinates");

                if (coordenadas == null)
                {
                    errores.Add("El polígono no tiene coordenadas.");
                    return null;
                }

                var puntos = ParsearCoordenadasKml(coordenadas.Value, errores);
                if (puntos == null)
                    return null;

                var poligono = new PoligonoGeometria { Exterior = puntos };

                foreach (var hueco in poligonoElemento.Descendants()
                             .Where(e => e.Name.LocalName == "innerBoundaryIs"))
                {
                    var coordenadasHueco = hueco.Descendants()
                        .FirstOrDefault(e => e.Name.LocalName == "coordinates");

                    if (coordenadasHueco == null)
                    {
                        errores.Add("El hueco no tiene coordenadas.");
                        return null;
                    }

                    var puntosHueco = ParsearCoordenadasKml(coordenadasHueco.Value, errores, esHueco: true);
                    if (puntosHueco == null)
                        return null;

                    poligono.Huecos.Add(puntosHueco);
                }

                resultado.Add(poligono);
            }

            return resultado;
        }

        private static List<(double Lon, double Lat)>? ParsearCoordenadasKml(
            string texto,
            List<string> errores,
            bool esHueco = false)
        {
            var tokens = texto.Split(
                new[] { ' ', '\t', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            var etiqueta = esHueco ? "hueco" : "polígono";

            if (tokens.Length == 0)
            {
                errores.Add($"El {etiqueta} no tiene coordenadas.");
                return null;
            }

            var puntos = new List<(double Lon, double Lat)>();

            foreach (var token in tokens)
            {
                var partes = token.Split(',');
                if (partes.Length < 2)
                {
                    errores.Add($"Las coordenadas del {etiqueta} no son válidas.");
                    return null;
                }

                if (!TryParseDouble(partes[0].Trim(), out var lon)
                    || !TryParseDouble(partes[1].Trim(), out var lat))
                {
                    errores.Add($"Las coordenadas del {etiqueta} no son válidas.");
                    return null;
                }

                if (lon < -180 || lon > 180 || lat < -90 || lat > 90)
                {
                    errores.Add($"Las coordenadas del {etiqueta} están fuera de rango.");
                    return null;
                }

                puntos.Add((lon, lat));
            }

            return puntos;
        }

        private static bool TryParseDouble(string texto, out double valor)
        {
            return double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out valor)
                && !double.IsNaN(valor)
                && !double.IsInfinity(valor);
        }

        // ============================================================
        // GeoJSON
        // ============================================================

        private OperationResult<ResultadoParseo> ParsearGeoJson(byte[] contenido)
        {
            var texto = DecodificarTexto(contenido);
            JsonDocument documento;

            try
            {
                documento = JsonDocument.Parse(texto);
            }
            catch (JsonException)
            {
                return OperationResult<ResultadoParseo>.Failure(
                    "El archivo GeoJSON no es válido.", "FORMATO_INVALIDO");
            }

            using (documento)
            {
                var raiz = documento.RootElement;

                if (raiz.ValueKind != JsonValueKind.Object)
                {
                    return OperationResult<ResultadoParseo>.Failure(
                        "El archivo GeoJSON no es válido.", "FORMATO_INVALIDO");
                }

                var tipo = ObtenerTextoPropiedad(raiz, "type");
                if (string.IsNullOrWhiteSpace(tipo))
                {
                    return OperationResult<ResultadoParseo>.Failure(
                        "El archivo GeoJSON no es válido.", "FORMATO_INVALIDO");
                }

                List<JsonElement> features;

                if (string.Equals(tipo, "FeatureCollection", StringComparison.OrdinalIgnoreCase))
                {
                    if (!raiz.TryGetProperty("features", out var featuresEl)
                        || featuresEl.ValueKind != JsonValueKind.Array)
                    {
                        return OperationResult<ResultadoParseo>.Failure(
                            "El archivo GeoJSON no es válido.", "FORMATO_INVALIDO");
                    }

                    var cantidad = featuresEl.GetArrayLength();
                    if (cantidad == 0)
                    {
                        return OperationResult<ResultadoParseo>.Failure(
                            "El archivo GeoJSON no contiene lotes para importar.", "ARCHIVO_VACIO");
                    }

                    if (cantidad > MaxFilas)
                    {
                        return OperationResult<ResultadoParseo>.Failure(
                            $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");
                    }

                    features = featuresEl.EnumerateArray().Select(e => e.Clone()).ToList();
                }
                else if (string.Equals(tipo, "Feature", StringComparison.OrdinalIgnoreCase))
                {
                    features = new List<JsonElement> { raiz.Clone() };
                }
                else
                {
                    return OperationResult<ResultadoParseo>.Failure(
                        "El archivo GeoJSON no es válido.", "FORMATO_INVALIDO");
                }

                string? nombreArchivo = null;
                if (raiz.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String)
                    nombreArchivo = nameEl.GetString()!.Trim();

                if (string.IsNullOrWhiteSpace(nombreArchivo))
                    nombreArchivo = null;

                var filas = new List<FilaCruda>();

                for (var i = 0; i < features.Count; i++)
                    filas.Add(ParsearFeatureGeoJson(features[i], i + 1));

                return OperationResult<ResultadoParseo>.SuccessResult(new ResultadoParseo
                {
                    Formato = "GeoJSON",
                    CampoArchivo = nombreArchivo,
                    Filas = filas
                });
            }
        }

        private static FilaCruda ParsearFeatureGeoJson(JsonElement feature, int numeroFila)
        {
            var fila = new FilaCruda { NumeroFila = numeroFila };

            if (feature.ValueKind != JsonValueKind.Object)
            {
                fila.Errores.Add("El elemento no es un Feature válido.");
                return fila;
            }

            var tienePropiedades = feature.TryGetProperty("properties", out var propiedades)
                && propiedades.ValueKind == JsonValueKind.Object;

            if (tienePropiedades)
            {
                fila.LoteNombre = ObtenerTextoPropiedadCaseInsensitive(propiedades, "nombre", "name", "lote");
                fila.CampoNombre = ObtenerTextoPropiedadCaseInsensitive(propiedades, "campo");
                fila.Ubicacion = ObtenerTextoPropiedadCaseInsensitive(propiedades, "ubicacion");

                if (TryObtenerPropiedadCaseInsensitive(propiedades, out var superficieEl, "superficie", "superficieha", "ha"))
                {
                    if (superficieEl.ValueKind == JsonValueKind.Number)
                    {
                        if (superficieEl.TryGetDecimal(out var superficie))
                            fila.SuperficieHectareas = superficie;
                        else
                            fila.Errores.Add("La superficie no es un número válido.");
                    }
                    else if (superficieEl.ValueKind == JsonValueKind.String)
                    {
                        if (TryParseDecimal(superficieEl.GetString(), out var superficie))
                            fila.SuperficieHectareas = superficie;
                        else
                            fila.Errores.Add("La superficie no es un número válido.");
                    }
                    else
                    {
                        fila.Errores.Add("La superficie no es un número válido.");
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(fila.LoteNombre))
                fila.Errores.Add("El nombre del lote es obligatorio.");

            if (!feature.TryGetProperty("geometry", out var geometria)
                || geometria.ValueKind != JsonValueKind.Object)
            {
                fila.Errores.Add("El elemento no tiene un polígono.");
                return fila;
            }

            var tipoGeometria = ObtenerTextoPropiedad(geometria, "type");
            var poligonos = ObtenerPoligonosGeoJson(geometria, tipoGeometria, fila.Errores);

            if (poligonos != null)
                fila.Poligono = ConstruirPoligono(poligonos, fila.Errores);

            return fila;
        }

        private static List<PoligonoGeometria>? ObtenerPoligonosGeoJson(
            JsonElement geometria,
            string? tipoGeometria,
            List<string> errores)
        {
            var esPoligono = string.Equals(tipoGeometria, "Polygon", StringComparison.OrdinalIgnoreCase);
            var esMultiPoligono = string.Equals(tipoGeometria, "MultiPolygon", StringComparison.OrdinalIgnoreCase);

            if (!esPoligono && !esMultiPoligono)
            {
                errores.Add("La geometría no es un polígono.");
                return null;
            }

            if (!geometria.TryGetProperty("coordinates", out var coordenadas)
                || coordenadas.ValueKind != JsonValueKind.Array
                || coordenadas.GetArrayLength() == 0)
            {
                errores.Add("Las coordenadas del polígono no son válidas.");
                return null;
            }

            var poligonos = new List<PoligonoGeometria>();

            if (esPoligono)
            {
                var poligono = ParsearPoligonoGeoJson(coordenadas, errores);
                if (poligono == null)
                    return null;

                poligonos.Add(poligono);
                return poligonos;
            }

            foreach (var elemento in coordenadas.EnumerateArray())
            {
                if (elemento.ValueKind != JsonValueKind.Array || elemento.GetArrayLength() == 0)
                {
                    errores.Add("Las coordenadas del polígono no son válidas.");
                    return null;
                }

                var poligono = ParsearPoligonoGeoJson(elemento, errores);
                if (poligono == null)
                    return null;

                poligonos.Add(poligono);
            }

            return poligonos;
        }

        private static PoligonoGeometria? ParsearPoligonoGeoJson(JsonElement anillos, List<string> errores)
        {
            var exterior = ParsearAnilloGeoJson(anillos[0], errores, esHueco: false);
            if (exterior == null)
                return null;

            var poligono = new PoligonoGeometria { Exterior = exterior };

            for (var i = 1; i < anillos.GetArrayLength(); i++)
            {
                var hueco = ParsearAnilloGeoJson(anillos[i], errores, esHueco: true);
                if (hueco == null)
                    return null;

                poligono.Huecos.Add(hueco);
            }

            return poligono;
        }

        private static List<(double Lon, double Lat)>? ParsearAnilloGeoJson(
            JsonElement anillo,
            List<string> errores,
            bool esHueco)
        {
            var etiqueta = esHueco ? "hueco" : "polígono";

            if (anillo.ValueKind != JsonValueKind.Array)
            {
                errores.Add($"Las coordenadas del {etiqueta} no son válidas.");
                return null;
            }

            var puntos = new List<(double Lon, double Lat)>();

            foreach (var punto in anillo.EnumerateArray())
            {
                if (punto.ValueKind != JsonValueKind.Array || punto.GetArrayLength() < 2)
                {
                    errores.Add($"Las coordenadas del {etiqueta} no son válidas.");
                    return null;
                }

                if (punto[0].ValueKind != JsonValueKind.Number
                    || punto[1].ValueKind != JsonValueKind.Number
                    || !punto[0].TryGetDouble(out var lon)
                    || !punto[1].TryGetDouble(out var lat)
                    || !double.IsFinite(lon)
                    || !double.IsFinite(lat))
                {
                    errores.Add($"Las coordenadas del {etiqueta} no son válidas.");
                    return null;
                }

                if (lon < -180 || lon > 180 || lat < -90 || lat > 90)
                {
                    errores.Add($"Las coordenadas del {etiqueta} están fuera de rango.");
                    return null;
                }

                puntos.Add((lon, lat));
            }

            return puntos;
        }

        private static string? ObtenerTextoPropiedad(JsonElement objeto, string nombre)
        {
            if (objeto.ValueKind == JsonValueKind.Object
                && objeto.TryGetProperty(nombre, out var valor)
                && valor.ValueKind == JsonValueKind.String)
            {
                return valor.GetString();
            }

            return null;
        }

        private static bool TryObtenerPropiedadCaseInsensitive(
            JsonElement objeto,
            out JsonElement valor,
            params string[] nombres)
        {
            foreach (var propiedad in objeto.EnumerateObject())
            {
                foreach (var nombre in nombres)
                {
                    if (string.Equals(propiedad.Name, nombre, StringComparison.OrdinalIgnoreCase))
                    {
                        valor = propiedad.Value;
                        return true;
                    }
                }
            }

            valor = default;
            return false;
        }

        private static string? ObtenerTextoPropiedadCaseInsensitive(JsonElement objeto, params string[] nombres)
        {
            if (!TryObtenerPropiedadCaseInsensitive(objeto, out var valor, nombres))
                return null;

            return valor.ValueKind == JsonValueKind.String ? valor.GetString()!.Trim() : null;
        }

        // ============================================================
        // Polígono: área aproximada, centroide, bounds y GeoJSON
        // ============================================================

        private static PoligonoImportado? ConstruirPoligono(
            List<PoligonoGeometria> poligonos,
            List<string> errores)
        {
            var normalizados = new List<PoligonoNormalizado>();
            double areaNetaTotal = 0;
            var tieneHuecos = false;

            foreach (var poligono in poligonos)
            {
                var exterior = NormalizarAnillo(poligono.Exterior, errores);
                if (exterior == null)
                    return null;

                var huecos = new List<List<(double Lon, double Lat)>>();
                foreach (var hueco in poligono.Huecos)
                {
                    var huecoNormalizado = NormalizarAnillo(hueco, errores);
                    if (huecoNormalizado == null)
                        return null;

                    huecos.Add(huecoNormalizado);
                }

                var areaExterior = CalcularAreaHa(exterior);
                if (areaExterior <= 0)
                {
                    errores.Add("El polígono no tiene una superficie válida.");
                    return null;
                }

                double areaHuecos = 0;
                foreach (var hueco in huecos)
                {
                    var areaHueco = CalcularAreaHa(hueco);
                    if (areaHueco <= 0)
                    {
                        errores.Add("El hueco no tiene una superficie válida.");
                        return null;
                    }

                    areaHuecos += areaHueco;
                }

                if (huecos.Count > 0)
                {
                    tieneHuecos = true;
                    if (areaExterior - areaHuecos <= 1e-9)
                    {
                        errores.Add("El hueco no puede superar la superficie del polígono.");
                        return null;
                    }
                }

                var areaNeta = areaExterior - areaHuecos;
                areaNetaTotal += areaNeta;
                normalizados.Add(new PoligonoNormalizado
                {
                    Exterior = exterior,
                    Huecos = huecos,
                    AreaNeta = areaNeta
                });
            }

            var areaHa = Math.Round((decimal)areaNetaTotal, 4, MidpointRounding.AwayFromZero);
            if (areaHa <= 0)
            {
                errores.Add(tieneHuecos
                    ? "El polígono con huecos no tiene una superficie válida."
                    : "El polígono no tiene una superficie válida.");
                return null;
            }

            if (areaHa > AreaMaximaHa)
            {
                errores.Add("El polígono supera la superficie máxima permitida.");
                return null;
            }

            var anillosPoligonos = normalizados
                .Select(p =>
                {
                    var anillos = new List<double[][]> { CerrarAnillo(p.Exterior) };
                    foreach (var hueco in p.Huecos)
                        anillos.Add(CerrarAnillo(hueco));
                    return anillos.ToArray();
                })
                .ToArray();

            string geoJson;
            if (normalizados.Count == 1)
            {
                geoJson = JsonSerializer.Serialize(new
                {
                    type = "Polygon",
                    coordinates = anillosPoligonos[0]
                });
            }
            else
            {
                geoJson = JsonSerializer.Serialize(new
                {
                    type = "MultiPolygon",
                    coordinates = anillosPoligonos
                });
            }

            var puntosExteriores = normalizados.SelectMany(p => p.Exterior).ToList();
            var centroLat = puntosExteriores.Average(p => p.Lat);
            var centroLng = puntosExteriores.Average(p => p.Lon);

            var boundsJson = JsonSerializer.Serialize(new
            {
                minLat = puntosExteriores.Min(p => p.Lat),
                maxLat = puntosExteriores.Max(p => p.Lat),
                minLon = puntosExteriores.Min(p => p.Lon),
                maxLon = puntosExteriores.Max(p => p.Lon)
            });

            var poligonoMayor = normalizados
                .OrderByDescending(p => p.AreaNeta)
                .First();

            var coordenadasCampoJson = JsonSerializer.Serialize(
                poligonoMayor.Exterior.Select(p => new { lat = p.Lat, lng = p.Lon }).ToList());

            return new PoligonoImportado
            {
                GeoJson = geoJson,
                CoordenadasCampoJson = coordenadasCampoJson,
                AreaHa = areaHa,
                CentroLat = centroLat,
                CentroLng = centroLng,
                BoundsJson = boundsJson
            };
        }

        private static List<(double Lon, double Lat)>? NormalizarAnillo(
            List<(double Lon, double Lat)> puntos,
            List<string> errores)
        {
            var abierto = new List<(double Lon, double Lat)>(puntos);

            while (abierto.Count > 1 && SonMismoPunto(abierto[0], abierto[^1]))
                abierto.RemoveAt(abierto.Count - 1);

            if (!TieneAlMenosTresPuntosDistintos(abierto))
            {
                errores.Add("El polígono debe tener al menos 3 puntos.");
                return null;
            }

            return abierto;
        }

        private static bool TieneAlMenosTresPuntosDistintos(List<(double Lon, double Lat)> puntos)
        {
            if (puntos.Count < 3)
                return false;

            var distintos = new List<(double Lon, double Lat)>(3);

            foreach (var punto in puntos)
            {
                if (distintos.Any(d => SonMismoPunto(d, punto)))
                    continue;

                distintos.Add(punto);
                if (distintos.Count == 3)
                    return true;
            }

            return false;
        }

        private static double[][] CerrarAnillo(List<(double Lon, double Lat)> abierto)
        {
            var cerrado = new List<(double Lon, double Lat)>(abierto) { abierto[0] };
            return cerrado.Select(p => new[] { p.Lon, p.Lat }).ToArray();
        }

        private static bool SonMismoPunto((double Lon, double Lat) a, (double Lon, double Lat) b)
        {
            return Math.Abs(a.Lon - b.Lon) < 1e-9 && Math.Abs(a.Lat - b.Lat) < 1e-9;
        }

        private static double CalcularAreaHa(List<(double Lon, double Lat)> anillo)
        {
            const double radioTierra = 6371000.0;
            var latMediaRadianes = anillo.Average(p => p.Lat) * Math.PI / 180.0;
            var factorLon = Math.Cos(latMediaRadianes) * radioTierra;

            double area = 0;

            for (var i = 0; i < anillo.Count; i++)
            {
                var actual = anillo[i];
                var siguiente = anillo[(i + 1) % anillo.Count];

                var x1 = actual.Lon * Math.PI / 180.0 * factorLon;
                var y1 = actual.Lat * Math.PI / 180.0 * radioTierra;
                var x2 = siguiente.Lon * Math.PI / 180.0 * factorLon;
                var y2 = siguiente.Lat * Math.PI / 180.0 * radioTierra;

                area += x1 * y2 - x2 * y1;
            }

            return Math.Abs(area) / 2.0 / 10000.0;
        }
    }
}
