using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Parsers tolerantes para ISOXML/XML y Shapefile (ZIP con .shp + .dbf)
    /// del fallback de importación de mapas. Todo el contenido se valida con
    /// límites de tamaño/filas y sin resolver entidades externas (XXE) ni
    /// extraer archivos del ZIP a disco.
    /// </summary>
    public partial class ImportacionMapaService
    {
        private const int MaxEntradasZip = 64;
        private const long MaxDescomprimidoZipAbsoluto = 64L * 1024 * 1024;
        private const int MaxCamposDbf = 64;
        private const int MaxPrjBytes = 16 * 1024;

        private static readonly HashSet<string> RaicesXmlReconocidas = new(StringComparer.OrdinalIgnoreCase)
        {
            "ISO11783_TaskData",
            "TaskData",
            "ISOXML",
            "MapaRinde",
            "Mapa",
            "MapaRendimiento"
        };

        private static readonly HashSet<string> ElementosRegistroXml = new(StringComparer.OrdinalIgnoreCase)
        {
            "Lote",
            "Registro",
            "Fila",
            "Record",
            "MapaLote"
        };

        private static readonly HashSet<byte> VersionesDbfValidas = new()
        {
            0x02, 0x03, 0x04, 0x05, 0x30, 0x31, 0x32, 0x43, 0x63, 0x83, 0x8B, 0x8E, 0xCB, 0xF5
        };

        private static readonly HashSet<int> TiposShapeValidos = new()
        {
            0, 1, 3, 5, 8, 11, 13, 15, 18, 21, 23, 25, 28
        };

        private sealed class CampoDbf
        {
            public string Canonico { get; init; } = string.Empty;
            public int Offset { get; init; }
            public int Longitud { get; init; }
            public char Tipo { get; init; }
        }

        // ============================================================
        // Detección por magic bytes
        // ============================================================

        private static bool EsZip(byte[] contenido)
            => contenido.Length >= 4
               && contenido[0] == 0x50
               && contenido[1] == 0x4B
               && contenido[2] == 0x03
               && contenido[3] == 0x04;

        private static bool PareceXml(byte[] contenido)
        {
            var inicio = 0;
            var utf16Le = false;
            var utf16Be = false;
            if (contenido.Length >= 3
                && contenido[0] == 0xEF && contenido[1] == 0xBB && contenido[2] == 0xBF)
            {
                inicio = 3;
            }
            else if (contenido.Length >= 2 && contenido[0] == 0xFF && contenido[1] == 0xFE)
            {
                inicio = 2;
                utf16Le = true;
            }
            else if (contenido.Length >= 2 && contenido[0] == 0xFE && contenido[1] == 0xFF)
            {
                inicio = 2;
                utf16Be = true;
            }

            if (utf16Le || utf16Be)
            {
                char LeerUnidad(int posicion) => utf16Le
                    ? (char)(contenido[posicion] | (contenido[posicion + 1] << 8))
                    : (char)((contenido[posicion] << 8) | contenido[posicion + 1]);

                while (inicio + 1 < contenido.Length)
                {
                    var actual = LeerUnidad(inicio);
                    if (actual == ' ' || actual == '\t' || actual == '\r' || actual == '\n')
                        inicio += 2;
                    else
                        break;
                }

                return inicio + 1 < contenido.Length && LeerUnidad(inicio) == '<';
            }

            while (inicio < contenido.Length
                   && (contenido[inicio] == (byte)' '
                       || contenido[inicio] == (byte)'\t'
                       || contenido[inicio] == (byte)'\r'
                       || contenido[inicio] == (byte)'\n'))
            {
                inicio++;
            }

            return inicio < contenido.Length && contenido[inicio] == (byte)'<';
        }

        // ============================================================
        // ISOXML / XML de mapas
        // ============================================================

        private OperationResult<ResultadoParseoMapa> ParsearXmlMapa(byte[] contenido)
        {
            try
            {
                using var stream = new MemoryStream(contenido);
                using var reader = XmlReader.Create(stream, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = Math.Max((long)MaxBytes * 2, 4096),
                    IgnoreComments = true,
                    IgnoreProcessingInstructions = true
                });
                var documento = XDocument.Load(reader);
                var raiz = documento.Root;
                if (raiz == null)
                    return OperationResult<ResultadoParseoMapa>.Failure(
                        "El archivo XML está vacío.", "ARCHIVO_VACIO");

                var registros = new List<XElement>();
                foreach (var elemento in documento.Descendants())
                {
                    if (!ElementosRegistroXml.Contains(elemento.Name.LocalName))
                        continue;
                    // Evita tratar un <Lote> hijo de otro registro como registro propio.
                    if (elemento.Ancestors().Any(a => ElementosRegistroXml.Contains(a.Name.LocalName)))
                        continue;
                    registros.Add(elemento);
                }

                if (registros.Count == 0)
                {
                    // ISO 11783 TaskData: tareas TSK con atributos/elementos de lote.
                    foreach (var tsk in documento.Descendants()
                                 .Where(e => string.Equals(e.Name.LocalName, "TSK", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (ObtenerCamposElemento(tsk).ContainsKey("lote"))
                            registros.Add(tsk);
                    }
                }

                if (registros.Count == 0)
                {
                    var mensaje = RaicesXmlReconocidas.Contains(raiz.Name.LocalName)
                        ? "El XML no contiene registros de lote para importar."
                        : "El XML no corresponde a ISOXML/TaskData ni a un mapa de rindes reconocido.";
                    return OperationResult<ResultadoParseoMapa>.Failure(mensaje, "FORMATO_INVALIDO");
                }

                if (registros.Count > MaxFilas)
                {
                    return OperationResult<ResultadoParseoMapa>.Failure(
                        $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");
                }

                var filas = new List<FilaMapa>(registros.Count);
                var conLote = false;
                for (var i = 0; i < registros.Count; i++)
                {
                    var campos = ObtenerCamposElemento(registros[i]);
                    if (!string.IsNullOrWhiteSpace(campos.GetValueOrDefault("lote")))
                        conLote = true;

                    filas.Add(new FilaMapa
                    {
                        NumeroFila = i + 1,
                        Lote = campos.GetValueOrDefault("lote"),
                        Rendimiento = campos.GetValueOrDefault("rendimiento"),
                        Superficie = campos.GetValueOrDefault("superficie"),
                        Cultivo = campos.GetValueOrDefault("cultivo"),
                        Fecha = campos.GetValueOrDefault("fecha"),
                        Observacion = campos.GetValueOrDefault("observacion")
                    });
                }

                if (!conLote)
                {
                    return OperationResult<ResultadoParseoMapa>.Failure(
                        "Falta el nombre de lote en los registros del XML.", "FORMATO_INVALIDO");
                }

                return OperationResult<ResultadoParseoMapa>.SuccessResult(new ResultadoParseoMapa
                {
                    Formato = FormatoIsoXml,
                    Filas = filas
                });
            }
            catch (XmlException)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El archivo XML no es válido.", "FORMATO_INVALIDO");
            }
            catch (Exception ex) when (ex is InvalidOperationException
                                       || ex is FormatException
                                       || ex is ArgumentException
                                       || ex is DecoderFallbackException)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El archivo XML no es válido.", "FORMATO_INVALIDO");
            }
        }

        private static Dictionary<string, string> ObtenerCamposElemento(XElement elemento)
        {
            var campos = new Dictionary<string, string>(StringComparer.Ordinal);

            void Agregar(string? nombreCrudo, string? valor)
            {
                var canonico = CanonizarEncabezado(nombreCrudo);
                if (canonico == null || campos.ContainsKey(canonico))
                    return;

                var texto = (valor ?? string.Empty).Trim();
                if (texto.Length > 0)
                    campos[canonico] = texto;
            }

            foreach (var atributo in elemento.Attributes())
            {
                if (atributo.IsNamespaceDeclaration)
                    continue;
                Agregar(atributo.Name.LocalName, atributo.Value);
            }

            foreach (var hijo in elemento.Elements())
            {
                if (hijo.HasElements)
                    continue;
                Agregar(hijo.Name.LocalName, hijo.Value);
            }

            return campos;
        }

        // ============================================================
        // ZIP: Shapefile (.shp + .dbf) o ISOXML (TASKDATA.XML)
        // ============================================================

        private OperationResult<ResultadoParseoMapa> ParsearZipMapa(byte[] contenido)
        {
            try
            {
                using var stream = new MemoryStream(contenido);
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

                if (zip.Entries.Count > MaxEntradasZip)
                {
                    return OperationResult<ResultadoParseoMapa>.Failure(
                        "El archivo ZIP contiene demasiadas entradas.", "LIMITE_EXCEDIDO");
                }

                var limiteDescomprimido = Math.Min((long)MaxBytes * 20, MaxDescomprimidoZipAbsoluto);
                long totalDeclarado = 0;

                foreach (var entrada in zip.Entries)
                {
                    if (!EsRutaZipValida(entrada.FullName))
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            "El archivo ZIP contiene rutas no permitidas.", "FORMATO_INVALIDO");
                    }

                    if (entrada.Length > limiteDescomprimido
                        || totalDeclarado > limiteDescomprimido - entrada.Length)
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            "El archivo ZIP supera el tamaño descomprimido permitido.", "LIMITE_EXCEDIDO");
                    }

                    totalDeclarado += entrada.Length;
                }

                var shp = zip.Entries.Where(e => TieneExtension(e.Name, ".shp")).ToList();
                var dbf = zip.Entries.Where(e => TieneExtension(e.Name, ".dbf")).ToList();
                var xml = zip.Entries.Where(e => TieneExtension(e.Name, ".xml")).ToList();
                var prj = zip.Entries.Where(e => TieneExtension(e.Name, ".prj")).ToList();

                if (shp.Count > 0 || dbf.Count > 0)
                {
                    if (shp.Count != 1 || dbf.Count != 1)
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            "El ZIP debe contener un Shapefile con un único .shp y un único .dbf.",
                            "FORMATO_INVALIDO");
                    }

                    if (!string.Equals(
                            Path.GetFileNameWithoutExtension(shp[0].Name),
                            Path.GetFileNameWithoutExtension(dbf[0].Name),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            "El .shp y el .dbf del ZIP deben corresponder al mismo Shapefile.",
                            "FORMATO_INVALIDO");
                    }

                    var shpLeido = LeerEntradaZip(shp[0], limiteDescomprimido);
                    if (!shpLeido.Success)
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            shpLeido.ErrorMessage, shpLeido.ErrorCode);
                    }

                    var dbfLeido = LeerEntradaZip(dbf[0], limiteDescomprimido);
                    if (!dbfLeido.Success)
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            dbfLeido.ErrorMessage, dbfLeido.ErrorCode);
                    }

                    if (prj.Count > 1)
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            "El ZIP contiene más de un archivo .prj.", "FORMATO_INVALIDO");
                    }

                    if (prj.Count == 1)
                    {
                        var prjLeido = LeerEntradaZip(prj[0], MaxPrjBytes);
                        if (!prjLeido.Success)
                        {
                            return OperationResult<ResultadoParseoMapa>.Failure(
                                prjLeido.ErrorMessage, prjLeido.ErrorCode);
                        }

                        if (!EsPrjValido(prjLeido.Data!))
                        {
                            return OperationResult<ResultadoParseoMapa>.Failure(
                                "El archivo .prj del Shapefile no es válido.", "FORMATO_INVALIDO");
                        }
                    }

                    var geometria = ValidarShapefile(shpLeido.Data!);
                    if (!geometria.Success)
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            geometria.ErrorMessage, geometria.ErrorCode);
                    }

                    return ParsearDbf(dbfLeido.Data!);
                }

                if (xml.Count > 0)
                {
                    var entradaXml = xml.FirstOrDefault(e =>
                                         string.Equals(e.Name, "TASKDATA.XML", StringComparison.OrdinalIgnoreCase))
                                     ?? xml[0];
                    var xmlLeido = LeerEntradaZip(entradaXml, MaxBytes);
                    if (!xmlLeido.Success)
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            xmlLeido.ErrorMessage, xmlLeido.ErrorCode);
                    }

                    if (!PareceXml(xmlLeido.Data!))
                    {
                        return OperationResult<ResultadoParseoMapa>.Failure(
                            "El archivo XML del ZIP no es válido.", "FORMATO_INVALIDO");
                    }

                    return ParsearXmlMapa(xmlLeido.Data!);
                }

                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El ZIP no contiene un Shapefile (.shp + .dbf) ni un archivo ISOXML (.xml).",
                    "FORMATO_INVALIDO");
            }
            catch (InvalidDataException)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El archivo ZIP no es válido.", "FORMATO_INVALIDO");
            }
            catch (Exception ex) when (ex is IOException || ex is NotSupportedException)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El archivo ZIP no es válido.", "FORMATO_INVALIDO");
            }
        }

        private static bool EsRutaZipValida(string? nombre)
        {
            if (string.IsNullOrWhiteSpace(nombre) || nombre.Contains('\0'))
                return false;

            var normalizado = nombre.Replace('\\', '/');
            if (normalizado.StartsWith('/') || normalizado.Contains(':'))
                return false;

            var segmentos = normalizado.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segmentos.Length == 0)
                return false;

            return segmentos.All(s => s != ".." && s != ".");
        }

        private static bool TieneExtension(string? nombre, string extension)
            => string.Equals(Path.GetExtension(nombre ?? string.Empty), extension, StringComparison.OrdinalIgnoreCase);

        private static OperationResult<byte[]> LeerEntradaZip(ZipArchiveEntry entrada, long limite)
        {
            if (entrada.Length > limite)
            {
                return OperationResult<byte[]>.Failure(
                    "El archivo ZIP supera el tamaño descomprimido permitido.", "LIMITE_EXCEDIDO");
            }

            using var origen = entrada.Open();
            using var memoria = new MemoryStream();
            var buffer = new byte[8192];
            long total = 0;
            int leidos;

            while ((leidos = origen.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += leidos;
                if (total > limite)
                {
                    return OperationResult<byte[]>.Failure(
                        "El archivo ZIP supera el tamaño descomprimido permitido.", "LIMITE_EXCEDIDO");
                }

                memoria.Write(buffer, 0, leidos);
            }

            if (total == 0)
            {
                return OperationResult<byte[]>.Failure(
                    "El archivo ZIP contiene una entrada vacía.", "ARCHIVO_VACIO");
            }

            return OperationResult<byte[]>.SuccessResult(memoria.ToArray());
        }

        private static bool EsPrjValido(byte[] contenido)
        {
            if (contenido.Length == 0 || contenido.Length > MaxPrjBytes)
                return false;

            var texto = DecodificarTexto(contenido).Trim();
            if (texto.Length == 0)
                return false;

            var mayusculas = texto.ToUpperInvariant();
            return mayusculas.Contains("PROJCS")
                   || mayusculas.Contains("GEOGCS")
                   || mayusculas.Contains("PROJCRS")
                   || mayusculas.Contains("GEOGCRS")
                   || mayusculas.Contains("LOCAL_CS")
                   || mayusculas.Contains("EPSG");
        }

        // ============================================================
        // Shapefile: validación básica de geometría (.shp)
        // ============================================================

        private OperationResult<bool> ValidarShapefile(byte[] shp)
        {
            static OperationResult<bool> Invalido(string mensaje)
                => OperationResult<bool>.Failure(mensaje, "FORMATO_INVALIDO");

            if (shp.Length < 100)
                return Invalido("El archivo .shp no es válido.");

            if (LeerInt32BigEndian(shp, 0) != 9994)
                return Invalido("El archivo .shp no es un Shapefile válido.");

            var longitudPalabras = LeerInt32BigEndian(shp, 24);
            if (longitudPalabras < 50)
                return Invalido("El archivo .shp no es válido.");

            var longitudDeclarada = (long)longitudPalabras * 2;
            if (longitudDeclarada > shp.Length)
                return Invalido("El archivo .shp está truncado.");

            if (LeerInt32LittleEndian(shp, 28) != 1000)
                return Invalido("La versión del archivo .shp no es válida.");

            var tipoCabecera = LeerInt32LittleEndian(shp, 32);
            if (!TiposShapeValidos.Contains(tipoCabecera))
                return Invalido("El tipo de geometría del archivo .shp no es válido.");

            var xmin = BinaryPrimitives.ReadDoubleLittleEndian(shp.AsSpan(36, 8));
            var ymin = BinaryPrimitives.ReadDoubleLittleEndian(shp.AsSpan(44, 8));
            var xmax = BinaryPrimitives.ReadDoubleLittleEndian(shp.AsSpan(52, 8));
            var ymax = BinaryPrimitives.ReadDoubleLittleEndian(shp.AsSpan(60, 8));
            if (!EsDoubleFinito(xmin) || !EsDoubleFinito(ymin) || !EsDoubleFinito(xmax) || !EsDoubleFinito(ymax))
                return Invalido("El encuadre del archivo .shp no es válido.");
            if (xmin > xmax || ymin > ymax)
                return Invalido("El encuadre del archivo .shp no es válido.");

            long posicion = 100;
            var registros = 0;
            while (posicion < longitudDeclarada)
            {
                if (posicion + 8 > longitudDeclarada)
                    return Invalido("El archivo .shp está truncado.");

                var contenidoPalabras = LeerInt32BigEndian(shp, (int)posicion + 4);
                if (contenidoPalabras < 2)
                    return Invalido("El archivo .shp contiene un registro inválido.");

                long contenidoBytes = (long)contenidoPalabras * 2;
                var inicioContenido = posicion + 8;
                if (contenidoBytes > longitudDeclarada - inicioContenido)
                    return Invalido("El archivo .shp está truncado.");

                var tipoRegistro = LeerInt32LittleEndian(shp, (int)inicioContenido);
                if (!TiposShapeValidos.Contains(tipoRegistro))
                    return Invalido("El tipo de geometría del archivo .shp no es válido.");
                if (tipoRegistro != 0 && tipoRegistro != tipoCabecera)
                    return Invalido("El archivo .shp tiene un registro con geometría inconsistente.");

                if (!ValidarRegistroShape(shp, (int)inicioContenido, (int)contenidoBytes, tipoRegistro))
                    return Invalido("El archivo .shp contiene una geometría inválida.");

                registros++;
                if (registros > MaxFilas)
                    return OperationResult<bool>.Failure(
                        $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");

                posicion = inicioContenido + contenidoBytes;
            }

            if (registros == 0)
                return Invalido("El archivo .shp no contiene geometrías.");

            return OperationResult<bool>.SuccessResult(true);
        }

        private static bool ValidarRegistroShape(byte[] datos, int inicio, int longitud, int tipo)
        {
            if (longitud < 4)
                return false;

            switch (tipo)
            {
                case 0:
                    return longitud == 4;

                case 1:
                case 11:
                case 21:
                    return longitud >= 20;

                case 8:
                case 18:
                case 28:
                {
                    if (longitud < 40)
                        return false;
                    var numPuntos = LeerInt32LittleEndian(datos, inicio + 36);
                    if (numPuntos < 0 || numPuntos > longitud / 16)
                        return false;
                    return true;
                }

                case 3:
                case 13:
                case 23:
                case 5:
                case 15:
                case 25:
                {
                    if (longitud < 44)
                        return false;

                    var numPartes = LeerInt32LittleEndian(datos, inicio + 36);
                    var numPuntos = LeerInt32LittleEndian(datos, inicio + 40);
                    if (numPartes < 1 || numPartes > longitud || numPuntos < 1 || numPuntos > longitud / 16)
                        return false;

                    long minimo = 44L + (long)numPartes * 4 + (long)numPuntos * 16;
                    if (minimo > longitud)
                        return false;

                    if (tipo == 5 && minimo != longitud)
                        return false;

                    var offsetPartes = inicio + 44;
                    var partes = new int[numPartes];
                    for (var i = 0; i < numPartes; i++)
                    {
                        var indice = LeerInt32LittleEndian(datos, offsetPartes + i * 4);
                        if (indice < 0 || indice >= numPuntos)
                            return false;
                        if (i == 0 && indice != 0)
                            return false;
                        if (i > 0 && indice <= partes[i - 1])
                            return false;
                        partes[i] = indice;
                    }

                    var offsetPuntos = offsetPartes + numPartes * 4;
                    for (var i = 0; i < numPartes; i++)
                    {
                        var desde = partes[i];
                        var hasta = (i + 1 < numPartes ? partes[i + 1] : numPuntos) - 1;
                        if (hasta - desde + 1 < 4)
                        {
                            if (tipo == 5 || tipo == 15 || tipo == 25)
                                return false;
                            continue;
                        }

                        if (tipo != 5)
                            continue;

                        var x0 = BinaryPrimitives.ReadDoubleLittleEndian(datos.AsSpan(offsetPuntos + desde * 16, 8));
                        var y0 = BinaryPrimitives.ReadDoubleLittleEndian(datos.AsSpan(offsetPuntos + desde * 16 + 8, 8));
                        var x1 = BinaryPrimitives.ReadDoubleLittleEndian(datos.AsSpan(offsetPuntos + hasta * 16, 8));
                        var y1 = BinaryPrimitives.ReadDoubleLittleEndian(datos.AsSpan(offsetPuntos + hasta * 16 + 8, 8));
                        if (!EsDoubleFinito(x0) || !EsDoubleFinito(y0) || !EsDoubleFinito(x1) || !EsDoubleFinito(y1))
                            return false;
                        if (Math.Abs(x0 - x1) > 1e-6 || Math.Abs(y0 - y1) > 1e-6)
                            return false;
                    }

                    return true;
                }

                default:
                    return false;
            }
        }

        private static bool EsDoubleFinito(double valor)
            => !double.IsNaN(valor) && !double.IsInfinity(valor);

        private static int LeerInt32BigEndian(byte[] datos, int offset)
            => (datos[offset] << 24)
               | (datos[offset + 1] << 16)
               | (datos[offset + 2] << 8)
               | datos[offset + 3];

        private static int LeerInt32LittleEndian(byte[] datos, int offset)
            => datos[offset]
               | (datos[offset + 1] << 8)
               | (datos[offset + 2] << 16)
               | (datos[offset + 3] << 24);

        private static ushort LeerUInt16LittleEndian(byte[] datos, int offset)
            => (ushort)(datos[offset] | (datos[offset + 1] << 8));

        private static uint LeerUInt32LittleEndian(byte[] datos, int offset)
            => (uint)(datos[offset]
                      | (datos[offset + 1] << 8)
                      | (datos[offset + 2] << 16)
                      | (datos[offset + 3] << 24));

        // ============================================================
        // DBF: atributos por lote
        // ============================================================

        private OperationResult<ResultadoParseoMapa> ParsearDbf(byte[] dbf)
        {
            static OperationResult<ResultadoParseoMapa> Invalido(string mensaje)
                => OperationResult<ResultadoParseoMapa>.Failure(mensaje, "FORMATO_INVALIDO");

            if (dbf.Length < 33)
                return Invalido("El archivo .dbf no es válido.");

            if (!VersionesDbfValidas.Contains(dbf[0]))
                return Invalido("El archivo .dbf no es válido.");

            var cantidadRegistros = LeerUInt32LittleEndian(dbf, 4);
            var longitudCabecera = LeerUInt16LittleEndian(dbf, 8);
            var longitudRegistro = LeerUInt16LittleEndian(dbf, 10);

            if (longitudCabecera < 33 || longitudRegistro < 1 || longitudCabecera > dbf.Length)
                return Invalido("El archivo .dbf no es válido.");

            var codificacionDbf = ObtenerCodificacionDbf(dbf[29]);

            if (cantidadRegistros > (uint)MaxFilas)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");
            }

            var campos = new List<CampoDbf>();
            var posicion = 32;
            var offsetCampo = 1;
            var encontroTerminador = false;
            var camposLeidos = 0;

            while (posicion + 32 <= longitudCabecera)
            {
                if (dbf[posicion] == 0x0D)
                {
                    encontroTerminador = true;
                    break;
                }

                if (camposLeidos >= MaxCamposDbf)
                    return Invalido("El archivo .dbf tiene demasiados campos.");

                camposLeidos++;
                var nombreCrudo = LeerTextoDbf(dbf, posicion, 11);
                var nombre = nombreCrudo.Split('\0')[0].Trim();
                var tipo = (char)dbf[posicion + 11];
                var longitud = (int)dbf[posicion + 16];
                if (nombre.Length == 0 || longitud <= 0)
                    return Invalido("El archivo .dbf no es válido.");

                var canonico = CanonizarEncabezado(nombre);
                if (canonico != null && campos.All(c => c.Canonico != canonico))
                {
                    campos.Add(new CampoDbf
                    {
                        Canonico = canonico,
                        Offset = offsetCampo,
                        Longitud = longitud,
                        Tipo = tipo
                    });
                }

                offsetCampo += longitud;
                posicion += 32;
            }

            if (!encontroTerminador && posicion < dbf.Length && dbf[posicion] == 0x0D)
                encontroTerminador = true;

            if (!encontroTerminador)
                return Invalido("El archivo .dbf no es válido.");

            if (longitudRegistro < offsetCampo)
                return Invalido("El archivo .dbf no es válido.");

            if (!campos.Any(c => c.Canonico == "lote"))
                return Invalido("El archivo .dbf no contiene una columna lote.");

            if (cantidadRegistros == 0)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El archivo .dbf no contiene registros.", "ARCHIVO_VACIO");
            }

            long inicioDatos = longitudCabecera;
            long totalDatos = (long)cantidadRegistros * longitudRegistro;
            if (inicioDatos + totalDatos > dbf.Length)
                return Invalido("El archivo .dbf está truncado.");

            var filas = new List<FilaMapa>((int)cantidadRegistros);
            for (var i = 0; i < (int)cantidadRegistros; i++)
            {
                var inicioRegistro = (int)inicioDatos + i * longitudRegistro;
                if (dbf[inicioRegistro] == 0x2A)
                    continue;

                string Valor(string canonico)
                {
                    var campo = campos.FirstOrDefault(c => c.Canonico == canonico);
                    if (campo == null)
                        return string.Empty;
                    return LeerValorCampoDbf(dbf, inicioRegistro + campo.Offset, campo.Longitud, campo.Tipo, codificacionDbf);
                }

                filas.Add(new FilaMapa
                {
                    NumeroFila = i + 1,
                    Lote = Valor("lote"),
                    Rendimiento = Valor("rendimiento"),
                    Superficie = Valor("superficie"),
                    Cultivo = Valor("cultivo"),
                    Fecha = Valor("fecha"),
                    Observacion = Valor("observacion")
                });
            }

            if (filas.Count == 0)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El archivo .dbf no contiene registros.", "ARCHIVO_VACIO");
            }

            return OperationResult<ResultadoParseoMapa>.SuccessResult(new ResultadoParseoMapa
            {
                Formato = FormatoShapefile,
                Filas = filas
            });
        }

        private static string LeerTextoDbf(byte[] datos, int offset, int longitud)
        {
            var texto = new StringBuilder(longitud);
            for (var i = 0; i < longitud; i++)
            {
                var byteActual = datos[offset + i];
                if (byteActual == 0)
                    break;
                texto.Append((char)byteActual);
            }

            return texto.ToString();
        }

        private static readonly Lazy<bool> _codePagesDbfRegistrado = new(() =>
        {
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return true;
            }
            catch
            {
                return false;
            }
        });

        /// <summary>
        /// Resuelve la codificación del DBF a partir del byte Language Driver
        /// (offset 29). Si no se reconoce o no está disponible el proveedor de
        /// code pages, devuelve null para conservar el fallback UTF-8/Latin1.
        /// </summary>
        private static Encoding? ObtenerCodificacionDbf(byte languageDriver)
        {
            int? codigo = languageDriver switch
            {
                0x01 => 437,
                0x02 => 850,
                0x03 or 0x57 or 0x58 or 0x59 => 1252,
                0x64 => 852,
                0x65 => 866,
                0x66 => 865,
                0x67 => 861,
                0x6A => 737,
                0x6B => 857,
                0xC8 => 1250,
                0xC9 => 1251,
                0xCA => 1254,
                0xCB => 1253,
                0xCC => 1257,
                _ => null
            };

            if (!codigo.HasValue || !_codePagesDbfRegistrado.Value)
                return null;

            try
            {
                return Encoding.GetEncoding(codigo.Value);
            }
            catch
            {
                return null;
            }
        }

        private string LeerValorCampoDbf(
            byte[] datos,
            int offset,
            int longitud,
            char tipo,
            Encoding? codificacionDbf = null)
        {
            if (offset < 0 || longitud <= 0 || offset + longitud > datos.Length)
                return string.Empty;

            switch (char.ToUpperInvariant(tipo))
            {
                case 'D':
                {
                    var fechaBruta = Encoding.ASCII.GetString(datos, offset, longitud)
                        .Trim('\0', ' ');
                    if (fechaBruta.Length == 8 && fechaBruta.All(char.IsDigit))
                        return $"{fechaBruta[..4]}-{fechaBruta[4..6]}-{fechaBruta[6..8]}";
                    return fechaBruta;
                }
                case 'N':
                case 'F':
                    return Encoding.ASCII.GetString(datos, offset, longitud)
                        .Replace('\0', ' ')
                        .Trim();
                case 'L':
                {
                    var valor = Encoding.ASCII.GetString(datos, offset, longitud)
                        .Trim('\0', ' ')
                        .ToUpperInvariant();
                    return valor is "T" or "Y" ? "true" : valor is "F" or "N" ? "false" : valor;
                }
                default:
                {
                    if (codificacionDbf != null)
                        return codificacionDbf.GetString(datos, offset, longitud)
                            .Replace("\0", string.Empty)
                            .Trim();

                    var bytes = new byte[longitud];
                    Array.Copy(datos, offset, bytes, 0, longitud);
                    return DecodificarTexto(bytes).Replace("\0", string.Empty).Trim();
                }
            }
        }
    }
}
