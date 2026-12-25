using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Almacenamiento MVP de fotos de operaciones offline en SQL
    /// (varbinary(max), JPEG máximo configurable, una foto por operación).
    /// La entidad es estricta de licencia: las consultas parten de
    /// <see cref="ServiceBase{T}.GetQuery"/> y los filtros de tenant/RLS
    /// aíslan cada licencia.
    /// </summary>
    public class AdjuntoOperacionService : ServiceBase<AdjuntoOperacion>, IAdjuntoOperacionService
    {
        public const int LimiteBytesPorDefecto = 307200; // 300 KB
        public const int LimiteBytesMaximoConfigurable = 1024 * 1024; // 1 MB
        // 2 MB de request: 1 MB de archivo máximo + margen para el multipart.
        public const int LimiteBytesSolicitud = 2 * 1024 * 1024;
        public const int MaxDimensionLadoPorDefecto = 1280;
        public const int MaxDimensionLadoMinimo = 1;
        public const int MaxDimensionLadoMaximo = 4096;
        public const int LongitudMaximaNombreArchivo = 255;
        public const string ContentTypeJpeg = "image/jpeg";
        public const string ClaveConfigLimite = "Adjuntos:MaxBytesPorOperacion";
        public const string ClaveConfigMaxDimensionLado = "Adjuntos:MaxDimensionLado";

        private const string MensajeTipoInvalido = "El tipo de operación del adjunto no es válido.";
        private const string MensajeOperacionInvalida = "La operación indicada no es válida.";
        private const string MensajeArchivoVacio = "El archivo está vacío.";
        private const string MensajeFormatoInvalido = "El formato de la foto debe ser JPEG.";
        private const string MensajeFirmaInvalida = "El contenido del archivo no es una imagen JPEG válida.";
        private const string MensajeOperacionNoEncontrada = "La operación no existe o no pertenece a su licencia.";
        private const string MensajeAdjuntoNoEncontrado = "El adjunto no existe o no pertenece a su licencia.";

        private static readonly byte[] MarcadoresSof =
        {
            0xC0, 0xC1, 0xC2, 0xC3, 0xC5, 0xC6, 0xC7,
            0xC9, 0xCA, 0xCB, 0xCD, 0xCE, 0xCF
        };

        private readonly IConfiguration? _configuration;

        public AdjuntoOperacionService(
            IUnitOfWork unitOfWork,
            ILogger<AdjuntoOperacionService> logger,
            IUserContext userContext,
            IConfiguration? configuration = null)
            : base(unitOfWork, logger, userContext)
        {
            _configuration = configuration;
        }

        public async Task<OperationResult<AdjuntoOperacionDto>> SubirAsync(
            string tipo,
            int idEntidad,
            string nombreArchivo,
            string contentType,
            Stream contenido,
            long tamanoBytes,
            CancellationToken ct = default)
        {
            var tipoNormalizado = NormalizarTipo(tipo);
            if (!TiposAdjuntoOperacion.EsValido(tipoNormalizado))
                return OperationResult<AdjuntoOperacionDto>.Failure(MensajeTipoInvalido, "VALIDATION_ERROR");

            if (idEntidad <= 0)
                return OperationResult<AdjuntoOperacionDto>.Failure(MensajeOperacionInvalida, "VALIDATION_ERROR");

            var limite = ObtenerLimiteBytes();
            if (tamanoBytes <= 0)
                return OperationResult<AdjuntoOperacionDto>.Failure(MensajeArchivoVacio, "VALIDATION_ERROR");

            if (tamanoBytes > limite)
            {
                return OperationResult<AdjuntoOperacionDto>.Failure(
                    $"El archivo supera el tamaño máximo permitido ({FormatearLimite(limite)}).",
                    "VALIDATION_ERROR");
            }

            var contentTypeNormalizado = (contentType ?? string.Empty)
                .Split(';')[0]
                .Trim()
                .ToLowerInvariant();
            if (!string.Equals(contentTypeNormalizado, ContentTypeJpeg, StringComparison.Ordinal))
                return OperationResult<AdjuntoOperacionDto>.Failure(MensajeFormatoInvalido, "VALIDATION_ERROR");

            if (contenido == null)
            {
                return OperationResult<AdjuntoOperacionDto>.Failure(
                    "No se recibió el contenido del archivo.", "VALIDATION_ERROR");
            }

            OperationResult<byte[]> lectura;
            try
            {
                lectura = await LeerContenidoValidadoAsync(contenido, tamanoBytes, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer el contenido del adjunto");
                return OperationResult<AdjuntoOperacionDto>.Failure(
                    "No se pudo leer el archivo.", "VALIDATION_ERROR");
            }

            if (!lectura.Success)
                return OperationResult<AdjuntoOperacionDto>.Failure(lectura.ErrorMessage, lectura.ErrorCode);

            var bytes = lectura.Data!;
            if (bytes.Length < 3 || bytes[0] != 0xFF || bytes[1] != 0xD8 || bytes[2] != 0xFF)
                return OperationResult<AdjuntoOperacionDto>.Failure(MensajeFirmaInvalida, "VALIDATION_ERROR");

            var dimensiones = ObtenerDimensionesJpeg(bytes);
            if (!dimensiones.HasValue)
                return OperationResult<AdjuntoOperacionDto>.Failure(MensajeFirmaInvalida, "VALIDATION_ERROR");

            var maxDimensionLado = ObtenerMaxDimensionLado();
            if (dimensiones.Value.Ancho > maxDimensionLado || dimensiones.Value.Alto > maxDimensionLado)
            {
                return OperationResult<AdjuntoOperacionDto>.Failure(
                    $"La foto supera el máximo de {maxDimensionLado} px por lado.",
                    "VALIDATION_ERROR");
            }

            try
            {
                var existe = await ExisteOperacionAsync(tipoNormalizado, idEntidad, _userContext.IdCampaña, ct);
                if (!existe)
                {
                    return OperationResult<AdjuntoOperacionDto>.Failure(
                        MensajeOperacionNoEncontrada, "NOT_FOUND");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar la operación {Tipo}/{IdEntidad} para adjunto",
                    tipoNormalizado, idEntidad);
                return OperationResult<AdjuntoOperacionDto>.Failure(
                    "No se pudo guardar el adjunto.", "DATABASE_ERROR");
            }

            var nombreSaneado = SanearNombreArchivo(nombreArchivo);
            var tamano = (int)tamanoBytes;

            try
            {
                var existente = await GetQuery()
                    .FirstOrDefaultAsync(a => a.TipoEntidad == tipoNormalizado && a.IdEntidad == idEntidad, ct);

                if (existente != null)
                {
                    existente.NombreArchivo = nombreSaneado;
                    existente.ContentType = ContentTypeJpeg;
                    existente.TamanoBytes = tamano;
                    existente.Contenido = bytes;
                    await _unitOfWork.SaveAsync();
                    return OperationResult<AdjuntoOperacionDto>.SuccessResult(MapDto(existente));
                }

                var nuevo = new AdjuntoOperacion
                {
                    TipoEntidad = tipoNormalizado,
                    IdEntidad = idEntidad,
                    NombreArchivo = nombreSaneado,
                    ContentType = ContentTypeJpeg,
                    TamanoBytes = tamano,
                    Contenido = bytes
                };
                await _repository.AddAsync(nuevo);
                var guardados = await _unitOfWork.SaveAsync();
                if (guardados <= 0)
                {
                    return OperationResult<AdjuntoOperacionDto>.Failure(
                        "No se pudo guardar el adjunto.", "SAVE_FAILED");
                }

                return OperationResult<AdjuntoOperacionDto>.SuccessResult(MapDto(nuevo));
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Conflicto al guardar adjunto de {Tipo}/{IdEntidad}",
                    tipoNormalizado, idEntidad);
                return OperationResult<AdjuntoOperacionDto>.Failure(
                    "No se pudo guardar el adjunto; intentá nuevamente.", "CONCURRENCY_ERROR");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al guardar adjunto de {Tipo}/{IdEntidad}",
                    tipoNormalizado, idEntidad);
                return OperationResult<AdjuntoOperacionDto>.Failure(
                    "No se pudo guardar el adjunto.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<AdjuntoOperacionDto?>> ObtenerPorOperacionAsync(
            string tipo,
            int idEntidad,
            CancellationToken ct = default)
        {
            var tipoNormalizado = NormalizarTipo(tipo);
            if (!TiposAdjuntoOperacion.EsValido(tipoNormalizado))
            {
                return OperationResult<AdjuntoOperacionDto?>.Failure(
                    MensajeTipoInvalido, "VALIDATION_ERROR");
            }

            try
            {
                var dto = await GetQuery()
                    .AsNoTracking()
                    .Where(a => a.TipoEntidad == tipoNormalizado && a.IdEntidad == idEntidad)
                    .Select(a => new AdjuntoOperacionDto
                    {
                        Id = a.Id,
                        TipoEntidad = a.TipoEntidad,
                        IdEntidad = a.IdEntidad,
                        NombreArchivo = a.NombreArchivo,
                        ContentType = a.ContentType,
                        TamanoBytes = a.TamanoBytes
                    })
                    .FirstOrDefaultAsync(ct);

                if (dto == null)
                    return OperationResult<AdjuntoOperacionDto?>.SuccessResult(null);

                var existeOperacion = await ExisteOperacionAsync(
                    tipoNormalizado, dto.IdEntidad, idCampania: null, ct);
                return OperationResult<AdjuntoOperacionDto?>.SuccessResult(existeOperacion ? dto : null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener adjunto de {Tipo}/{IdEntidad}",
                    tipoNormalizado, idEntidad);
                return OperationResult<AdjuntoOperacionDto?>.Failure(
                    "No se pudo obtener el adjunto.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<AdjuntoOperacionDescargaDto>> DescargarAsync(
            int id,
            CancellationToken ct = default)
        {
            try
            {
                var entidad = await GetQuery()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == id, ct);

                if (entidad == null)
                {
                    return OperationResult<AdjuntoOperacionDescargaDto>.Failure(
                        MensajeAdjuntoNoEncontrado, "NOT_FOUND");
                }

                var existeOperacion = await ExisteOperacionAsync(
                    entidad.TipoEntidad, entidad.IdEntidad, idCampania: null, ct);
                if (!existeOperacion)
                {
                    return OperationResult<AdjuntoOperacionDescargaDto>.Failure(
                        MensajeAdjuntoNoEncontrado, "NOT_FOUND");
                }

                return OperationResult<AdjuntoOperacionDescargaDto>.SuccessResult(
                    new AdjuntoOperacionDescargaDto
                    {
                        Id = entidad.Id,
                        TipoEntidad = entidad.TipoEntidad,
                        IdEntidad = entidad.IdEntidad,
                        NombreArchivo = entidad.NombreArchivo,
                        ContentType = entidad.ContentType,
                        TamanoBytes = entidad.TamanoBytes,
                        Contenido = entidad.Contenido
                    });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al descargar adjunto con ID {Id}", id);
                return OperationResult<AdjuntoOperacionDescargaDto>.Failure(
                    "No se pudo obtener el adjunto.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> EliminarAsync(int id, CancellationToken ct = default)
        {
            try
            {
                var entidad = await GetQuery().FirstOrDefaultAsync(a => a.Id == id, ct);
                if (entidad == null)
                    return OperationResult.Failure(MensajeAdjuntoNoEncontrado, "NOT_FOUND");

                await _repository.DeleteAsync(entidad);
                var guardados = await _unitOfWork.SaveAsync();
                if (guardados <= 0)
                    return OperationResult.Failure("No se pudo eliminar el adjunto.", "SAVE_FAILED");

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar adjunto con ID {Id}", id);
                return OperationResult.Failure("No se pudo eliminar el adjunto.", "DATABASE_ERROR");
            }
        }

        private static string NormalizarTipo(string? tipo)
            => (tipo ?? string.Empty).Trim().ToLowerInvariant();

        private int ObtenerLimiteBytes()
        {
            var valor = _configuration?[ClaveConfigLimite];
            return int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var configurado)
                   && configurado > 0
                ? Math.Min(configurado, LimiteBytesMaximoConfigurable)
                : LimiteBytesPorDefecto;
        }

        private int ObtenerMaxDimensionLado()
        {
            var valor = _configuration?[ClaveConfigMaxDimensionLado];
            if (!int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var configurado))
                return MaxDimensionLadoPorDefecto;

            return Math.Clamp(configurado, MaxDimensionLadoMinimo, MaxDimensionLadoMaximo);
        }

        private static bool EsSof(byte marcador)
            => Array.IndexOf(MarcadoresSof, marcador) >= 0;

        /// <summary>
        /// Recorre los segmentos JPEG hasta el marcador SOF para obtener ancho y
        /// alto. Devuelve null si el archivo no tiene un SOF válido.
        /// </summary>
        private static (int Ancho, int Alto)? ObtenerDimensionesJpeg(byte[] bytes)
        {
            if (bytes.Length < 4)
                return null;

            var i = 2;
            while (i < bytes.Length)
            {
                if (bytes[i] != 0xFF)
                    return null;

                while (i < bytes.Length && bytes[i] == 0xFF)
                    i++;
                if (i >= bytes.Length)
                    return null;

                var marcador = bytes[i++];
                if (marcador == 0x00 || marcador == 0x01 || (marcador >= 0xD0 && marcador <= 0xD7))
                    continue;
                if (marcador == 0xD9 || marcador == 0xDA)
                    return null;
                if (i + 2 > bytes.Length)
                    return null;

                var longitud = (bytes[i] << 8) | bytes[i + 1];
                if (longitud < 2 || i + longitud > bytes.Length)
                    return null;

                if (EsSof(marcador))
                {
                    if (longitud < 7)
                        return null;

                    var alto = (bytes[i + 3] << 8) | bytes[i + 4];
                    var ancho = (bytes[i + 5] << 8) | bytes[i + 6];
                    return ancho > 0 && alto > 0 ? (ancho, alto) : null;
                }

                i += longitud;
            }

            return null;
        }

        private static string FormatearLimite(int bytes)
            => bytes % 1024 == 0 ? $"{bytes / 1024} KB" : $"{bytes} bytes";

        private static async Task<OperationResult<byte[]>> LeerContenidoValidadoAsync(
            Stream contenido,
            long tamanoBytes,
            CancellationToken ct)
        {
            var buffer = new byte[(int)tamanoBytes];
            var leidos = 0;
            while (leidos < buffer.Length)
            {
                var cantidad = await contenido.ReadAsync(buffer.AsMemory(leidos, buffer.Length - leidos), ct);
                if (cantidad == 0)
                {
                    return OperationResult<byte[]>.Failure(
                        "El archivo está incompleto.", "VALIDATION_ERROR");
                }

                leidos += cantidad;
            }

            var extra = new byte[1];
            if (await contenido.ReadAsync(extra.AsMemory(0, 1), ct) > 0)
            {
                return OperationResult<byte[]>.Failure(
                    "El tamaño del archivo no coincide con el contenido.", "VALIDATION_ERROR");
            }

            return OperationResult<byte[]>.SuccessResult(buffer);
        }

        private async Task<bool> ExisteOperacionAsync(
            string tipo,
            int idEntidad,
            int? idCampania,
            CancellationToken ct)
        {
            if (!_userContext.IdLicencia.HasValue)
                return false;

            switch (tipo)
            {
                case TiposAdjuntoOperacion.Siembra:
                    return await _unitOfWork.Repository<Siembra>().Query()
                        .AnyAsync(s => s.Id == idEntidad
                            && (!idCampania.HasValue || s.IdCampania == idCampania.Value), ct);

                case TiposAdjuntoOperacion.Pulverizacion:
                    return await _unitOfWork.Repository<Pulverizacion>().Query()
                        .AnyAsync(p => p.Id == idEntidad
                            && (!idCampania.HasValue || p.IdCampania == idCampania.Value), ct);

                case TiposAdjuntoOperacion.Fertilizacion:
                    return await _unitOfWork.Repository<Fertilizacion>().Query()
                        .AnyAsync(f => f.Id == idEntidad
                            && (!idCampania.HasValue || f.IdCampania == idCampania.Value), ct);

                case TiposAdjuntoOperacion.Cosecha:
                    return await _unitOfWork.Repository<Cosecha>().Query()
                        .AnyAsync(c => c.Id == idEntidad
                            && (!idCampania.HasValue || c.IdCampania == idCampania.Value), ct);

                default:
                case TiposAdjuntoOperacion.Gasto:
                    return await _unitOfWork.Repository<Gasto>().Query()
                        .AnyAsync(g => g.Id == idEntidad
                            && (!idCampania.HasValue || g.IdCampania == idCampania.Value), ct);
            }
        }

        private static string SanearNombreArchivo(string? nombreArchivo)
        {
            var nombre = (nombreArchivo ?? string.Empty).Replace('\\', '/').Trim();
            var indice = nombre.LastIndexOf('/');
            if (indice >= 0)
                nombre = nombre[(indice + 1)..];

            var invalidos = Path.GetInvalidFileNameChars();
            nombre = new string(nombre
                .Where(c => !char.IsControl(c) && !invalidos.Contains(c))
                .ToArray()).Trim();

            if (string.IsNullOrWhiteSpace(nombre))
                nombre = "foto.jpg";

            if (nombre.Length > LongitudMaximaNombreArchivo)
                nombre = nombre[..LongitudMaximaNombreArchivo];

            return nombre;
        }

        private static AdjuntoOperacionDto MapDto(AdjuntoOperacion entidad) => new()
        {
            Id = entidad.Id,
            TipoEntidad = entidad.TipoEntidad,
            IdEntidad = entidad.IdEntidad,
            NombreArchivo = entidad.NombreArchivo,
            ContentType = entidad.ContentType,
            TamanoBytes = entidad.TamanoBytes
        };
    }
}
