using System.Globalization;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Fallback de importación de mapas de rinde en CSV (separador ';' o ','),
    /// ISOXML/XML y Shapefile (ZIP con .shp + .dbf). Acepta encabezado
    /// tolerante o filas posicionales, resuelve el lote por id o nombre dentro
    /// de la campaña activa (nunca por IDs externos) y persiste la importación
    /// y el resumen por lote en una única transacción.
    /// </summary>
    public partial class ImportacionMapaService : IImportacionMapaService
    {
        public const int MaxBytesPorDefecto = 2 * 1024 * 1024;
        public const int MaxBytesAbsoluto = 10 * 1024 * 1024;
        public const int MaxFilasPorDefecto = 5000;
        public const int MaxFilasAbsoluto = 50000;

        private const string FormatoCsv = "CSV";
        private const string FormatoIsoXml = "ISOXML";
        private const string FormatoShapefile = "Shapefile";
        private const string FormatoDesconocido = "DESCONOCIDO";

        private const string EstadoListo = "Listo";
        private const string EstadoError = "Error";
        private const string EstadoFilaImportada = "Importada";
        private const string EstadoFilaOmitida = "Omitida";
        private const string EstadoFilaError = "Error";
        private const int MaxColumnas = 32;
        private const int MaxCultivo = 100;
        private const int MaxObservacion = 500;
        private const int MaxNombreArchivo = 300;
        private const int MaxMensajeError = 1000;

        private static readonly Dictionary<string, string> AliasEncabezados = new(StringComparer.Ordinal)
        {
            ["lote"] = "lote",
            ["lotenombre"] = "lote",
            ["nombrelote"] = "lote",
            ["loteid"] = "lote",
            ["idlote"] = "lote",
            ["id"] = "lote",
            ["rendimiento"] = "rendimiento",
            ["rinde"] = "rendimiento",
            ["rendimientoha"] = "rendimiento",
            ["rindeha"] = "rendimiento",
            ["rendimientoporha"] = "rendimiento",
            ["rendimientokgha"] = "rendimiento",
            ["rendimientotnha"] = "rendimiento",
            ["superficie"] = "superficie",
            ["superficieha"] = "superficie",
            ["superficiehectareas"] = "superficie",
            ["superficiehectarea"] = "superficie",
            ["sup"] = "superficie",
            ["ha"] = "superficie",
            ["has"] = "superficie",
            ["hectareas"] = "superficie",
            ["cultivo"] = "cultivo",
            ["nombrecultivo"] = "cultivo",
            ["fecha"] = "fecha",
            ["fechamapa"] = "fecha",
            ["fechacosecha"] = "fecha",
            ["observacion"] = "observacion",
            ["observaciones"] = "observacion",
            ["obs"] = "observacion",
            ["nota"] = "observacion",
            ["detalle"] = "observacion",
            // Alias habituales en XML/ISOXML y atributos DBF de Shapefile
            ["nombre"] = "lote",
            ["name"] = "lote",
            ["partfield"] = "lote",
            ["partfieldname"] = "lote",
            ["yield"] = "rendimiento",
            ["yieldperha"] = "rendimiento",
            ["yieldvalue"] = "rendimiento",
            ["area"] = "superficie",
            ["crop"] = "cultivo",
            ["date"] = "fecha",
            ["note"] = "observacion"
        };

        private readonly IUnitOfWork _unitOfWork;
        private readonly IUserContext _userContext;
        private readonly ILogger<ImportacionMapaService> _logger;

        public int MaxBytes { get; }
        public int MaxFilas { get; }

        public ImportacionMapaService(
            IUnitOfWork unitOfWork,
            IUserContext userContext,
            IConfiguration configuration,
            ILogger<ImportacionMapaService> logger)
        {
            _unitOfWork = unitOfWork;
            _userContext = userContext;
            _logger = logger;

            MaxBytes = LeerLimite(
                configuration["ImportacionMapa:MaxBytes"],
                MaxBytesPorDefecto,
                1024,
                MaxBytesAbsoluto);
            MaxFilas = LeerLimite(
                configuration["ImportacionMapa:MaxFilas"],
                MaxFilasPorDefecto,
                1,
                MaxFilasAbsoluto);
        }

        private static int LeerLimite(string? valor, int porDefecto, int minimo, int maximo)
        {
            if (!int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero)
                || numero < minimo
                || numero > maximo)
            {
                return porDefecto;
            }

            return numero;
        }

        private sealed class FilaMapa
        {
            public int NumeroFila { get; init; }
            public string? Lote { get; init; }
            public string? Rendimiento { get; init; }
            public string? Superficie { get; init; }
            public string? Cultivo { get; init; }
            public string? Fecha { get; init; }
            public string? Observacion { get; init; }
        }

        private sealed class ResultadoParseoMapa
        {
            public string Formato { get; init; } = FormatoCsv;
            public List<FilaMapa> Filas { get; init; } = new();
        }

        private enum TipoArchivoMapa
        {
            Csv,
            IsoXml,
            Zip,
            Invalido
        }

        private sealed class LoteRef
        {
            public int Id { get; init; }
            public string Nombre { get; init; } = string.Empty;
        }

        public Task<OperationResult<ImportacionMapaResumenDto>> ProcesarCsvAsync(
            string nombreArchivo,
            byte[] contenido,
            CancellationToken cancellationToken = default)
            => ProcesarInternoAsync(nombreArchivo, contenido, soloCsv: true, cancellationToken);

        public Task<OperationResult<ImportacionMapaResumenDto>> ProcesarAsync(
            string nombreArchivo,
            byte[] contenido,
            CancellationToken cancellationToken = default)
            => ProcesarInternoAsync(nombreArchivo, contenido, soloCsv: false, cancellationToken);

        private async Task<OperationResult<ImportacionMapaResumenDto>> ProcesarInternoAsync(
            string nombreArchivo,
            byte[] contenido,
            bool soloCsv,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!_userContext.IdLicencia.HasValue)
                {
                    return OperationResult<ImportacionMapaResumenDto>.Failure(
                        "No hay una licencia activa para importar.", "NO_LICENSE");
                }

                var idCampania = _userContext.IdCampaña;
                if (!idCampania.HasValue)
                {
                    return OperationResult<ImportacionMapaResumenDto>.Failure(
                        "No hay una campaña activa para importar mapas.", "NO_CAMPAIGN");
                }

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == idCampania.Value, cancellationToken);
                if (campania == null)
                {
                    return OperationResult<ImportacionMapaResumenDto>.Failure(
                        "La campaña activa no existe o no pertenece a su licencia.", "NO_CAMPAIGN");
                }

                var nombre = NormalizarNombreArchivo(nombreArchivo);
                var extension = Path.GetExtension((nombreArchivo ?? string.Empty).Trim()).ToLowerInvariant();

                var deteccion = ValidarFormatoSolicitado(extension, soloCsv);
                if (deteccion.Error != null)
                {
                    await RegistrarErrorAsync(
                        campania.Id, deteccion.Formato, nombre, deteccion.Error, 0, cancellationToken);
                    return OperationResult<ImportacionMapaResumenDto>.Failure(
                        deteccion.Error, deteccion.Codigo ?? "FORMATO_NO_SOPORTADO");
                }

                var tipo = deteccion.Tipo;
                var formatoInicial = deteccion.Formato;

                if (contenido == null || contenido.Length == 0)
                {
                    const string mensajeVacio = "El archivo está vacío.";
                    await RegistrarErrorAsync(campania.Id, formatoInicial, nombre, mensajeVacio, 0, cancellationToken);
                    return OperationResult<ImportacionMapaResumenDto>.Failure(mensajeVacio, "ARCHIVO_VACIO");
                }

                if (contenido.Length > MaxBytes)
                {
                    var mensajeLimite = $"El archivo supera el tamaño máximo permitido ({MaxBytes} bytes).";
                    await RegistrarErrorAsync(campania.Id, formatoInicial, nombre, mensajeLimite, 0, cancellationToken);
                    return OperationResult<ImportacionMapaResumenDto>.Failure(mensajeLimite, "LIMITE_EXCEDIDO");
                }

                // Detección por magic bytes: extensión y contenido deben coincidir.
                if (!soloCsv && extension.Length == 0)
                {
                    if (EsZip(contenido))
                    {
                        tipo = TipoArchivoMapa.Zip;
                        formatoInicial = FormatoShapefile;
                    }
                    else if (PareceXml(contenido))
                    {
                        tipo = TipoArchivoMapa.IsoXml;
                        formatoInicial = FormatoIsoXml;
                    }
                }

                var errorMagic = ValidarMagicBytes(tipo, contenido);
                if (errorMagic != null)
                {
                    await RegistrarErrorAsync(
                        campania.Id, formatoInicial, nombre, errorMagic.Value.Mensaje, 0, cancellationToken);
                    return OperationResult<ImportacionMapaResumenDto>.Failure(
                        errorMagic.Value.Mensaje, errorMagic.Value.Codigo);
                }

                OperationResult<ResultadoParseoMapa> parseo = tipo switch
                {
                    TipoArchivoMapa.IsoXml => ParsearXmlMapa(contenido),
                    TipoArchivoMapa.Zip => ParsearZipMapa(contenido),
                    _ => Parsear(contenido)
                };

                if (!parseo.Success)
                {
                    await RegistrarErrorAsync(
                        campania.Id, formatoInicial, nombre, parseo.ErrorMessage, 0, cancellationToken);
                    return OperationResult<ImportacionMapaResumenDto>.Failure(
                        parseo.ErrorMessage, parseo.ErrorCode);
                }

                var formato = string.IsNullOrWhiteSpace(parseo.Data!.Formato)
                    ? formatoInicial
                    : parseo.Data.Formato;

                var lotes = await _unitOfWork.Repository<Lote>().Query()
                    .AsNoTracking()
                    .Where(l => l.IdCampania == campania.Id)
                    .Select(l => new { l.Id, l.Nombre })
                    .ToListAsync(cancellationToken);

                var lotesPorId = new Dictionary<int, LoteRef>();
                var lotesPorNombre = new Dictionary<string, LoteRef>(StringComparer.OrdinalIgnoreCase);
                foreach (var lote in lotes)
                {
                    var referencia = new LoteRef { Id = lote.Id, Nombre = lote.Nombre };
                    lotesPorId.TryAdd(referencia.Id, referencia);
                    var nombreLote = (referencia.Nombre ?? string.Empty).Trim();
                    if (nombreLote.Length > 0)
                        lotesPorNombre.TryAdd(nombreLote, referencia);
                }

                var filas = parseo.Data.Filas;
                var resumen = new ImportacionMapaResumenDto
                {
                    NombreArchivo = nombre,
                    Formato = formato,
                    FilasProcesadas = filas.Count
                };

                var resumenesEntidad = new List<MapaLoteResumen>();

                foreach (var fila in filas)
                {
                    var (dto, entidad, estado) = ProcesarFila(fila, lotesPorId, lotesPorNombre);
                    resumen.Filas.Add(dto);

                    if (estado == EstadoFilaImportada)
                    {
                        resumen.Importadas++;
                        resumenesEntidad.Add(entidad!);
                    }
                    else if (estado == EstadoFilaOmitida)
                    {
                        resumen.Omitidas++;
                    }
                    else
                    {
                        resumen.Errores++;
                    }
                }

                if (resumen.Importadas == 0)
                {
                    var mensaje = "No se importaron filas válidas.";
                    if (resumen.Omitidas > 0 || resumen.Errores > 0)
                        mensaje += $" Omitidas: {resumen.Omitidas}, con error: {resumen.Errores}.";

                    var guardadoError = await GuardarImportacionAsync(
                        campania.Id, formato, nombre, EstadoError, mensaje, filas.Count,
                        new List<MapaLoteResumen>(), cancellationToken);
                    if (!guardadoError.Success)
                    {
                        return OperationResult<ImportacionMapaResumenDto>.Failure(
                            guardadoError.ErrorMessage, guardadoError.ErrorCode);
                    }

                    resumen.IdImportacionMapa = guardadoError.Data!.Id;
                    resumen.Estado = EstadoError;
                    resumen.MensajeError = mensaje;
                    return OperationResult<ImportacionMapaResumenDto>.SuccessResult(resumen);
                }

                var guardado = await GuardarImportacionAsync(
                    campania.Id, formato, nombre, EstadoListo, null, filas.Count, resumenesEntidad, cancellationToken);
                if (!guardado.Success)
                {
                    return OperationResult<ImportacionMapaResumenDto>.Failure(
                        guardado.ErrorMessage, guardado.ErrorCode);
                }

                var importacion = guardado.Data!;
                resumen.IdImportacionMapa = importacion.Id;
                resumen.Estado = EstadoListo;
                resumen.MensajeError = null;
                resumen.Resumenes = importacion.Resumenes
                    .Select(r => MapearResumen(r, lotesPorId.TryGetValue(r.IdLote, out var lote) ? lote.Nombre : null))
                    .ToList();

                _logger.LogInformation(
                    "Importación de mapa {IdImportacion} lista: licencia={IdLicencia}, campaña={IdCampania}, formato={Formato}, filas={Filas}, importadas={Importadas}, omitidas={Omitidas}, errores={Errores}",
                    importacion.Id, _userContext.IdLicencia, campania.Id, formato, filas.Count,
                    resumen.Importadas, resumen.Omitidas, resumen.Errores);

                return OperationResult<ImportacionMapaResumenDto>.SuccessResult(resumen);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al procesar la importación de mapa");
                return OperationResult<ImportacionMapaResumenDto>.Failure(
                    "No se pudo procesar la importación de mapas.", "DATABASE_ERROR");
            }
        }

        private (TipoArchivoMapa Tipo, string Formato, string? Error, string? Codigo) ValidarFormatoSolicitado(
            string extension,
            bool soloCsv)
        {
            if (soloCsv)
            {
                if (extension.Length > 0 && extension != ".csv")
                {
                    return (TipoArchivoMapa.Invalido, FormatoCsv,
                        "Formato no soportado. Usá un archivo CSV.", "FORMATO_NO_SOPORTADO");
                }

                return (TipoArchivoMapa.Csv, FormatoCsv, null, null);
            }

            return extension switch
            {
                ".csv" => (TipoArchivoMapa.Csv, FormatoCsv, null, null),
                ".xml" => (TipoArchivoMapa.IsoXml, FormatoIsoXml, null, null),
                ".zip" => (TipoArchivoMapa.Zip, FormatoShapefile, null, null),
                ".shp" => (TipoArchivoMapa.Invalido, FormatoShapefile,
                    "Para importar un Shapefile subí un archivo ZIP con el .shp y el .dbf.", "FORMATO_NO_SOPORTADO"),
                "" => (TipoArchivoMapa.Csv, FormatoCsv, null, null),
                _ => (TipoArchivoMapa.Invalido, FormatoDesconocido,
                    "Formato no soportado. Usá un archivo CSV, XML (ISOXML) o ZIP (Shapefile).",
                    "FORMATO_NO_SOPORTADO")
            };
        }

        private static (string Mensaje, string Codigo)? ValidarMagicBytes(TipoArchivoMapa tipo, byte[] contenido)
        {
            return tipo switch
            {
                TipoArchivoMapa.Csv when EsZip(contenido) || PareceXml(contenido)
                    => ("El contenido del archivo no coincide con un CSV.", "FORMATO_INVALIDO"),
                TipoArchivoMapa.IsoXml when !PareceXml(contenido)
                    => ("El contenido del archivo no es un XML válido.", "FORMATO_INVALIDO"),
                TipoArchivoMapa.Zip when !EsZip(contenido)
                    => ("El contenido del archivo no es un ZIP válido.", "FORMATO_INVALIDO"),
                _ => null
            };
        }

        public async Task<OperationResult<List<ImportacionMapaDto>>> ListarAsync(
            int? idCampania = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!_userContext.IdLicencia.HasValue)
                {
                    return OperationResult<List<ImportacionMapaDto>>.Failure(
                        "No hay una licencia activa.", "NO_LICENSE");
                }

                if (idCampania.HasValue)
                {
                    if (idCampania.Value <= 0)
                    {
                        return OperationResult<List<ImportacionMapaDto>>.Failure(
                            "La campaña seleccionada no es válida.", "VALIDATION_ERROR");
                    }

                    var existe = await _unitOfWork.Repository<Campania>().Query()
                        .AsNoTracking()
                        .AnyAsync(c => c.Id == idCampania.Value, cancellationToken);
                    if (!existe)
                    {
                        return OperationResult<List<ImportacionMapaDto>>.Failure(
                            "La campaña no existe o no pertenece a su licencia.", "NOT_FOUND");
                    }
                }

                var filtroCampania = idCampania ?? _userContext.IdCampaña;
                var query = _unitOfWork.Repository<ImportacionMapa>().Query()
                    .AsNoTracking()
                    .Include(i => i.Resumenes)
                    .AsQueryable();

                if (filtroCampania.HasValue)
                    query = query.Where(i => i.IdCampania == filtroCampania.Value);

                var list = await query
                    .OrderByDescending(i => i.Id)
                    .ToListAsync(cancellationToken);

                return OperationResult<List<ImportacionMapaDto>>.SuccessResult(
                    await MapearListaAsync(list, cancellationToken));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar importaciones de mapas");
                return OperationResult<List<ImportacionMapaDto>>.Failure(
                    "No se pudieron obtener las importaciones de mapas.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ImportacionMapaDto>> ObtenerAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!_userContext.IdLicencia.HasValue)
                {
                    return OperationResult<ImportacionMapaDto>.Failure(
                        "No hay una licencia activa.", "NO_LICENSE");
                }

                var importacion = await _unitOfWork.Repository<ImportacionMapa>().Query()
                    .AsNoTracking()
                    .Include(i => i.Resumenes)
                    .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
                if (importacion == null)
                {
                    return OperationResult<ImportacionMapaDto>.Failure(
                        "No se encontró la importación de mapa.", "NOT_FOUND");
                }

                var lista = await MapearListaAsync(new List<ImportacionMapa> { importacion }, cancellationToken);
                return OperationResult<ImportacionMapaDto>.SuccessResult(lista[0]);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la importación de mapa {Id}", id);
                return OperationResult<ImportacionMapaDto>.Failure(
                    "No se pudo obtener la importación de mapa.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<ImportacionMapa>> GuardarImportacionAsync(
            int idCampania,
            string formato,
            string nombreArchivo,
            string estado,
            string? mensajeError,
            int filasProcesadas,
            List<MapaLoteResumen> resumenes,
            CancellationToken cancellationToken)
        {
            return await EfTransactionHelper.ExecuteAsync(_unitOfWork.Context, async () =>
            {
                var importacion = ConstruirImportacion(
                    idCampania, formato, nombreArchivo, estado, mensajeError, filasProcesadas);

                foreach (var resumen in resumenes)
                {
                    importacion.Resumenes.Add(new MapaLoteResumen
                    {
                        IdLote = resumen.IdLote,
                        RendimientoPorHa = resumen.RendimientoPorHa,
                        Superficie = resumen.Superficie,
                        Cultivo = resumen.Cultivo,
                        Fecha = resumen.Fecha,
                        Observacion = resumen.Observacion
                    });
                }

                await _unitOfWork.Repository<ImportacionMapa>().AddAsync(importacion);
                var saved = await _unitOfWork.SaveAsync();
                if (saved <= 0)
                {
                    return OperationResult<ImportacionMapa>.Failure(
                        "No se pudo guardar la importación de mapa.", "SAVE_FAILED");
                }

                return OperationResult<ImportacionMapa>.SuccessResult(importacion);
            }, cancellationToken);
        }

        private async Task RegistrarErrorAsync(
            int idCampania,
            string formato,
            string nombreArchivo,
            string mensaje,
            int filasProcesadas,
            CancellationToken cancellationToken)
        {
            try
            {
                var importacion = ConstruirImportacion(
                    idCampania, formato, nombreArchivo, EstadoError, mensaje, filasProcesadas);
                await _unitOfWork.Repository<ImportacionMapa>().AddAsync(importacion);
                await _unitOfWork.SaveAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo registrar la importación de mapa en estado Error");
            }
        }

        private ImportacionMapa ConstruirImportacion(
            int idCampania,
            string formato,
            string nombreArchivo,
            string estado,
            string? mensajeError,
            int filasProcesadas)
        {
            return new ImportacionMapa
            {
                IdCampania = idCampania,
                NombreArchivo = Truncar(nombreArchivo, MaxNombreArchivo) ?? string.Empty,
                Formato = Truncar(string.IsNullOrWhiteSpace(formato) ? FormatoCsv : formato, 20) ?? FormatoCsv,
                Estado = estado,
                MensajeError = Truncar(mensajeError, MaxMensajeError),
                IdUsuario = _userContext.IdUsuario,
                FilasProcesadas = filasProcesadas
            };
        }

        private async Task<List<ImportacionMapaDto>> MapearListaAsync(
            List<ImportacionMapa> importaciones,
            CancellationToken cancellationToken)
        {
            var idsLotes = importaciones
                .SelectMany(i => i.Resumenes)
                .Select(r => r.IdLote)
                .Distinct()
                .ToList();

            var nombres = new Dictionary<int, string>();
            if (idsLotes.Count > 0)
            {
                var lotes = await _unitOfWork.Repository<Lote>().Query()
                    .AsNoTracking()
                    .Where(l => idsLotes.Contains(l.Id))
                    .Select(l => new { l.Id, l.Nombre })
                    .ToListAsync(cancellationToken);
                foreach (var lote in lotes)
                    nombres[lote.Id] = lote.Nombre;
            }

            return importaciones
                .Select(i => new ImportacionMapaDto
                {
                    Id = i.Id,
                    IdCampania = i.IdCampania,
                    NombreArchivo = i.NombreArchivo,
                    Formato = i.Formato,
                    Estado = i.Estado,
                    MensajeError = i.MensajeError,
                    IdUsuario = i.IdUsuario,
                    FilasProcesadas = i.FilasProcesadas,
                    Fecha = i.RegistrationDate,
                    Resumenes = i.Resumenes
                        .OrderBy(r => r.Id)
                        .Select(r => MapearResumen(
                            r, nombres.TryGetValue(r.IdLote, out var nombre) ? nombre : null))
                        .ToList()
                })
                .ToList();
        }

        private static MapaLoteResumenDto MapearResumen(MapaLoteResumen r, string? lote)
            => new()
            {
                Id = r.Id,
                IdImportacionMapa = r.IdImportacionMapa,
                IdLote = r.IdLote,
                Lote = lote,
                RendimientoPorHa = r.RendimientoPorHa,
                Superficie = r.Superficie,
                Cultivo = r.Cultivo,
                Fecha = r.Fecha,
                Observacion = r.Observacion
            };

        private static (ImportacionMapaFilaDto Dto, MapaLoteResumen? Entidad, string Estado) ProcesarFila(
            FilaMapa fila,
            IReadOnlyDictionary<int, LoteRef> lotesPorId,
            IReadOnlyDictionary<string, LoteRef> lotesPorNombre)
        {
            var errores = new List<string>();
            var loteTexto = (fila.Lote ?? string.Empty).Trim();
            if (loteTexto.Length == 0)
                errores.Add("El lote es obligatorio.");

            decimal? rendimiento = null;
            var rendimientoTexto = (fila.Rendimiento ?? string.Empty).Trim();
            if (rendimientoTexto.Length > 0)
            {
                if (!TryParseDecimal(rendimientoTexto, out var valor))
                    errores.Add("El rendimiento no es un número válido.");
                else if (valor < 0)
                    errores.Add("El rendimiento no puede ser negativo.");
                else
                    rendimiento = valor;
            }

            decimal? superficie = null;
            var superficieTexto = (fila.Superficie ?? string.Empty).Trim();
            if (superficieTexto.Length > 0)
            {
                if (!TryParseDecimal(superficieTexto, out var valor))
                    errores.Add("La superficie no es un número válido.");
                else if (valor < 0)
                    errores.Add("La superficie no puede ser negativa.");
                else
                    superficie = valor;
            }

            var cultivo = (fila.Cultivo ?? string.Empty).Trim();
            if (cultivo.Length > MaxCultivo)
                errores.Add($"El cultivo no puede superar los {MaxCultivo} caracteres.");

            DateOnly? fecha = null;
            var fechaTexto = (fila.Fecha ?? string.Empty).Trim();
            if (fechaTexto.Length > 0)
            {
                if (!TryParseFecha(fechaTexto, out var valor))
                    errores.Add("La fecha no es válida (use dd/MM/yyyy o yyyy-MM-dd).");
                else
                    fecha = valor;
            }

            var observacion = (fila.Observacion ?? string.Empty).Trim();
            if (observacion.Length > MaxObservacion)
                errores.Add($"La observación no puede superar los {MaxObservacion} caracteres.");

            if (errores.Count > 0)
            {
                return (
                    new ImportacionMapaFilaDto
                    {
                        NumeroFila = fila.NumeroFila,
                        Lote = loteTexto,
                        Estado = EstadoFilaError,
                        Mensaje = string.Join(" ", errores)
                    },
                    null,
                    EstadoFilaError);
            }

            var lote = ResolverLote(loteTexto, lotesPorId, lotesPorNombre);
            if (lote == null)
            {
                return (
                    new ImportacionMapaFilaDto
                    {
                        NumeroFila = fila.NumeroFila,
                        Lote = loteTexto,
                        Estado = EstadoFilaOmitida,
                        Mensaje = "El lote no existe o no pertenece a la campaña seleccionada."
                    },
                    null,
                    EstadoFilaOmitida);
            }

            var entidad = new MapaLoteResumen
            {
                IdLote = lote.Id,
                RendimientoPorHa = rendimiento,
                Superficie = superficie,
                Cultivo = cultivo.Length > 0 ? cultivo : null,
                Fecha = fecha,
                Observacion = observacion.Length > 0 ? observacion : null
            };

            return (
                new ImportacionMapaFilaDto
                {
                    NumeroFila = fila.NumeroFila,
                    Lote = lote.Nombre,
                    IdLote = lote.Id,
                    Estado = EstadoFilaImportada,
                    Mensaje = "Importada."
                },
                entidad,
                EstadoFilaImportada);
        }

        private static LoteRef? ResolverLote(
            string loteTexto,
            IReadOnlyDictionary<int, LoteRef> lotesPorId,
            IReadOnlyDictionary<string, LoteRef> lotesPorNombre)
        {
            if (int.TryParse(loteTexto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                && lotesPorId.TryGetValue(id, out var porId))
            {
                return porId;
            }

            return lotesPorNombre.TryGetValue(loteTexto, out var porNombre) ? porNombre : null;
        }

        // ============================================================
        // Parser CSV
        // ============================================================

        private OperationResult<ResultadoParseoMapa> Parsear(byte[] contenido)
        {
            var texto = DecodificarTexto(contenido);
            var primeraLinea = ObtenerPrimeraLineaNoVacia(texto);
            var separador = DetectarSeparador(primeraLinea);
            var registros = ParsearRegistros(texto, separador, out var error, out var limite);

            if (limite)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");
            }

            if (error != null)
                return OperationResult<ResultadoParseoMapa>.Failure(error, "FORMATO_INVALIDO");

            if (registros.Count == 0)
                return OperationResult<ResultadoParseoMapa>.Failure("El archivo está vacío.", "ARCHIVO_VACIO");

            var indices = DetectarEncabezado(registros[0], out var esEncabezado, out var errorEncabezado);
            if (esEncabezado && errorEncabezado != null)
                return OperationResult<ResultadoParseoMapa>.Failure(errorEncabezado, "ENCABEZADO_INVALIDO");

            int inicio;
            if (esEncabezado)
            {
                if (!indices.ContainsKey("lote"))
                {
                    return OperationResult<ResultadoParseoMapa>.Failure(
                        "Falta la columna lote en el encabezado.", "ENCABEZADO_INVALIDO");
                }
                inicio = 1;
            }
            else
            {
                indices = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["lote"] = 0,
                    ["rendimiento"] = 1,
                    ["superficie"] = 2,
                    ["cultivo"] = 3,
                    ["fecha"] = 4,
                    ["observacion"] = 5
                };
                inicio = 0;
            }

            var resultado = new ResultadoParseoMapa { Formato = FormatoCsv };
            for (var i = inicio; i < registros.Count; i++)
                resultado.Filas.Add(CrearFilaMapa(registros[i], indices, i + 1));

            if (resultado.Filas.Count == 0)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    "El archivo no contiene filas para importar.", "ARCHIVO_VACIO");
            }

            if (resultado.Filas.Count > MaxFilas)
            {
                return OperationResult<ResultadoParseoMapa>.Failure(
                    $"El archivo supera el máximo de {MaxFilas} filas.", "LIMITE_FILAS");
            }

            return OperationResult<ResultadoParseoMapa>.SuccessResult(resultado);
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
            foreach (var linea in texto.Split(new[] { '\r', '\n' }, StringSplitOptions.None))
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
            }

            if (puntoYComas > 0 && puntoYComas >= comas)
                return ';';

            return ',';
        }

        private List<List<string>> ParsearRegistros(
            string texto,
            char separador,
            out string? error,
            out bool limite)
        {
            error = null;
            var limiteDetectado = false;
            var registros = new List<List<string>>();
            var campos = new List<string>();
            var actual = new StringBuilder();
            var enComillas = false;
            var filasNoVacias = 0;
            var i = 0;

            void AgregarCampo()
            {
                if (campos.Count >= MaxColumnas)
                    throw new FormatException("El archivo supera el máximo de columnas permitidas.");
                campos.Add(actual.ToString());
                actual.Clear();
            }

            bool CerrarRegistro()
            {
                if (campos.Count >= MaxColumnas)
                    throw new FormatException("El archivo supera el máximo de columnas permitidas.");
                campos.Add(actual.ToString());
                actual.Clear();

                if (campos.Any(c => !string.IsNullOrWhiteSpace(c)))
                {
                    filasNoVacias++;
                    if (filasNoVacias > MaxFilas + 1)
                    {
                        limiteDetectado = true;
                        return false;
                    }
                    registros.Add(campos);
                }

                campos = new List<string>();
                return true;
            }

            try
            {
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
                        AgregarCampo();
                        i++;
                        continue;
                    }

                    if (caracter == '\r' || caracter == '\n')
                    {
                        if (caracter == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                            i++;

                        if (!CerrarRegistro())
                            break;
                        i++;
                        continue;
                    }

                    actual.Append(caracter);
                    i++;
                }

                if (!limiteDetectado && (actual.Length > 0 || campos.Count > 0))
                {
                    CerrarRegistro();
                }

                if (!limiteDetectado && enComillas)
                    error = "El archivo tiene comillas sin cerrar.";
            }
            catch (FormatException ex)
            {
                error = ex.Message;
            }

            limite = limiteDetectado;
            return registros;
        }

        private static Dictionary<string, int> DetectarEncabezado(
            List<string> celdas,
            out bool esEncabezado,
            out string? error)
        {
            error = null;
            esEncabezado = false;
            var indices = new Dictionary<string, int>(StringComparer.Ordinal);

            for (var i = 0; i < celdas.Count; i++)
            {
                var canonico = CanonizarEncabezado(celdas[i]);
                if (canonico == null)
                    continue;

                if (indices.ContainsKey(canonico))
                {
                    esEncabezado = true;
                    error = $"El encabezado tiene una columna repetida: {celdas[i].Trim()}.";
                    return indices;
                }

                indices[canonico] = i;
            }

            // Una fila de datos puede contener una celda como "obs"; para
            // tratarla como encabezado exigimos la columna lote o al menos dos
            // columnas reconocidas.
            esEncabezado = indices.ContainsKey("lote") || indices.Count >= 2;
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

        private static FilaMapa CrearFilaMapa(
            List<string> registro,
            IReadOnlyDictionary<string, int> indices,
            int numeroFila)
        {
            string Valor(string clave)
            {
                if (indices.TryGetValue(clave, out var idx) && idx < registro.Count)
                    return registro[idx];
                return string.Empty;
            }

            return new FilaMapa
            {
                NumeroFila = numeroFila,
                Lote = Valor("lote"),
                Rendimiento = Valor("rendimiento"),
                Superficie = Valor("superficie"),
                Cultivo = Valor("cultivo"),
                Fecha = Valor("fecha"),
                Observacion = Valor("observacion")
            };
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
                    texto = texto.Replace(".", string.Empty).Replace(',', '.');
                else
                    texto = texto.Replace(",", string.Empty);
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

        private static bool TryParseFecha(string texto, out DateOnly fecha)
        {
            var formatos = new[]
            {
                "dd/MM/yyyy",
                "d/M/yyyy",
                "yyyy-MM-dd",
                "yyyy/M/d"
            };

            return DateOnly.TryParseExact(
                texto,
                formatos,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out fecha);
        }

        private static string NormalizarNombreArchivo(string? nombreArchivo)
        {
            var nombre = (nombreArchivo ?? string.Empty).Trim();
            if (nombre.Length == 0)
                nombre = "mapa.csv";

            nombre = Path.GetFileName(nombre);
            return nombre.Length > MaxNombreArchivo ? nombre[..MaxNombreArchivo] : nombre;
        }

        private static string? Truncar(string? valor, int maximo)
            => valor == null || valor.Length <= maximo ? valor : valor[..maximo];
    }
}
