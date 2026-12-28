using System.Collections.Concurrent;
using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Adjuntos binarios de órdenes de trabajo (croquis, remito, foto u otro)
    /// almacenados en SQL Server. Es una entidad estricta de licencia: las
    /// consultas parten de <see cref="ServiceBase{T}.GetQuery"/>, la orden
    /// padre se valida dentro de la licencia/campaña activa y el contenido se
    /// verifica por tamaño máximo, extensión, content type y magic bytes.
    /// </summary>
    public class OrdenTrabajoAdjuntoService
        : ServiceBase<AdjuntoOrdenTrabajo>, IOrdenTrabajoAdjuntoService
    {
        public const int LimiteBytesPorDefecto = 2 * 1024 * 1024; // 2 MB
        public const int LimiteBytesMaximoConfigurable = 5 * 1024 * 1024; // 5 MB
        // 5 MB de archivo máximo + margen para el multipart.
        public const int LimiteBytesSolicitud = 6 * 1024 * 1024;
        public const int MaxAdjuntosPorDefecto = 10;
        public const int MaxDimensionLadoPorDefecto = ImagenDimensionValidator.MaxDimensionPorDefecto;
        public const int LongitudMaximaNombreArchivo = 255;
        public const string ClaveConfigLimite = "OrdenTrabajo:AdjuntoMaxBytes";
        public const string ClaveConfigMaxAdjuntos = "OrdenTrabajo:MaxAdjuntosPorOrden";
        public const string ClaveConfigMaxDimensionLado = "OrdenTrabajo:AdjuntoMaxDimensionLado";

        private const string MensajeTipoInvalido = "El tipo de adjunto no es válido.";
        private const string MensajeOrdenNoEncontrada = "La orden de trabajo no existe o no pertenece a su licencia.";
        private const string MensajeAdjuntoNoEncontrado = "El adjunto no existe o no pertenece a su licencia.";
        private const string MensajeArchivoVacio = "El archivo está vacío.";
        private const string MensajeFormatoNoPermitido = "El formato del archivo no está permitido. Se aceptan JPEG, PNG, WebP o PDF.";

        private static readonly string[] ContentTypesPermitidos =
        {
            "image/jpeg", "image/png", "image/webp", "application/pdf"
        };

        private static readonly ConcurrentDictionary<int, SemaphoreSlim> AdjuntoLocks = new();

        private readonly IConfiguration? _configuration;

        public OrdenTrabajoAdjuntoService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<AdjuntoOrdenTrabajo>> logger,
            IUserContext userContext,
            IConfiguration? configuration = null)
            : base(unitOfWork, logger, userContext)
        {
            _configuration = configuration;
        }

        public async Task<OperationResult<OrdenTrabajoAdjuntoDto>> SubirAsync(
            int idOrdenTrabajo,
            string tipo,
            string nombreArchivo,
            string contentType,
            Stream contenido,
            long tamanoBytes,
            CancellationToken ct = default)
        {
            var tipoNormalizado = NormalizarTipo(tipo);
            if (!TiposAdjuntoOrdenTrabajo.EsValido(tipoNormalizado))
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(MensajeTipoInvalido, "VALIDATION_ERROR");

            int? idLicenciaOrden;
            try
            {
                idLicenciaOrden = await ObtenerIdLicenciaOrdenAsync(idOrdenTrabajo, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar la orden de trabajo {Id} para adjunto", idOrdenTrabajo);
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "No se pudo guardar el adjunto.", "DATABASE_ERROR");
            }

            if (!idLicenciaOrden.HasValue)
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(MensajeOrdenNoEncontrada, "NOT_FOUND");

            var limite = ObtenerLimiteBytes();
            if (tamanoBytes <= 0)
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(MensajeArchivoVacio, "VALIDATION_ERROR");

            if (tamanoBytes > limite)
            {
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    $"El archivo supera el tamaño máximo permitido ({FormatearLimite(limite)}).",
                    "VALIDATION_ERROR");
            }

            if (contenido == null)
            {
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "No se recibió el contenido del archivo.", "VALIDATION_ERROR");
            }

            var contentTypeNormalizado = NormalizarContentType(contentType);
            if (!ContentTypesPermitidos.Contains(contentTypeNormalizado, StringComparer.Ordinal))
            {
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    MensajeFormatoNoPermitido, "VALIDATION_ERROR");
            }

            OperationResult<byte[]> lectura;
            try
            {
                lectura = await LeerContenidoValidadoAsync(contenido, tamanoBytes, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer el contenido del adjunto de orden de trabajo {Id}", idOrdenTrabajo);
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "No se pudo leer el archivo.", "VALIDATION_ERROR");
            }

            if (!lectura.Success)
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(lectura.ErrorMessage, lectura.ErrorCode);

            var bytes = lectura.Data!;
            if (!TryDetectarFormato(bytes, out var contentTypeDetectado, out var extensiones))
            {
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "El contenido del archivo no es una imagen o PDF válido.", "VALIDATION_ERROR");
            }

            if (!string.Equals(contentTypeDetectado, contentTypeNormalizado, StringComparison.Ordinal))
            {
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "El tipo de archivo declarado no coincide con su contenido.", "VALIDATION_ERROR");
            }

            if (contentTypeDetectado is "image/jpeg" or "image/png" or "image/webp")
            {
                var maxDimensionLado = ObtenerMaxDimensionLado();
                if (!ImagenDimensionValidator.TryValidarDimensiones(
                        bytes, contentTypeDetectado, maxDimensionLado, out _, out _))
                {
                    return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                        $"Las dimensiones de la imagen no son válidas o superan el máximo permitido ({maxDimensionLado} px por lado).",
                        "VALIDATION_ERROR");
                }
            }

            var nombreSaneado = SanearNombreArchivo(nombreArchivo);
            if (string.IsNullOrWhiteSpace(nombreSaneado))
                nombreSaneado = "adjunto" + extensiones[0];

            var extension = Path.GetExtension(nombreSaneado).ToLowerInvariant();
            if (!extensiones.Contains(extension, StringComparer.Ordinal))
            {
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "La extensión del archivo no coincide con su contenido.", "VALIDATION_ERROR");
            }

            var maximo = ObtenerMaxAdjuntos();
            var semaforo = AdjuntoLocks.GetOrAdd(idOrdenTrabajo, _ => new SemaphoreSlim(1, 1));
            await semaforo.WaitAsync(ct);
            try
            {
                return await EfTransactionHelper.ExecuteAsync<OrdenTrabajoAdjuntoDto>(
                    _unitOfWork.Context,
                    async () =>
                    {
                        if (_unitOfWork.Context.Database.IsRelational())
                        {
                            await _unitOfWork.Context.Database.SqlQueryRaw<int>(
                                    "SELECT Id AS Value FROM dbo.OrdenesTrabajo WITH (UPDLOCK, HOLDLOCK) WHERE Id = {0} AND IdLicencia = {1}",
                                    idOrdenTrabajo,
                                    idLicenciaOrden.Value)
                                .ToListAsync(ct);
                        }

                        var cantidad = await _repository.Query()
                            .CountAsync(a => a.IdOrdenTrabajo == idOrdenTrabajo, ct);
                        if (cantidad >= maximo)
                        {
                            return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                                $"La orden de trabajo alcanzó el máximo de {maximo} adjuntos.",
                                "VALIDATION_ERROR");
                        }

                        var entidad = new AdjuntoOrdenTrabajo
                        {
                            IdOrdenTrabajo = idOrdenTrabajo,
                            Tipo = tipoNormalizado,
                            NombreArchivo = nombreSaneado,
                            ContentType = contentTypeDetectado,
                            TamanoBytes = bytes.Length,
                            Contenido = bytes
                        };

                        await _repository.AddAsync(entidad);
                        int guardados;
                        try
                        {
                            guardados = await _unitOfWork.SaveAsync();
                        }
                        catch
                        {
                            DesprenderEntidad(entidad);
                            throw;
                        }

                        if (guardados <= 0)
                        {
                            DesprenderEntidad(entidad);
                            return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                                "No se pudo guardar el adjunto.", "SAVE_FAILED");
                        }

                        return OperationResult<OrdenTrabajoAdjuntoDto>.SuccessResult(MapDto(entidad));
                    });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al guardar adjunto de la orden de trabajo {Id}", idOrdenTrabajo);
                return OperationResult<OrdenTrabajoAdjuntoDto>.Failure(
                    "No se pudo guardar el adjunto.", "DATABASE_ERROR");
            }
            finally
            {
                semaforo.Release();
            }
        }

        public async Task<OperationResult<List<OrdenTrabajoAdjuntoDto>>> ListarAsync(
            int idOrdenTrabajo,
            CancellationToken ct = default)
        {
            try
            {
                if (!await OrdenExisteAsync(idOrdenTrabajo, ct))
                {
                    return OperationResult<List<OrdenTrabajoAdjuntoDto>>.Failure(
                        MensajeOrdenNoEncontrada, "NOT_FOUND");
                }

                var lista = await GetQuery()
                    .AsNoTracking()
                    .Where(a => a.IdOrdenTrabajo == idOrdenTrabajo)
                    .OrderBy(a => a.Id)
                    .Select(a => new OrdenTrabajoAdjuntoDto
                    {
                        Id = a.Id,
                        IdOrdenTrabajo = a.IdOrdenTrabajo,
                        Tipo = a.Tipo,
                        NombreArchivo = a.NombreArchivo,
                        ContentType = a.ContentType,
                        TamanoBytes = a.TamanoBytes,
                        FechaCreacion = a.RegistrationDate,
                        CreadoPor = a.RegistrationUser
                    })
                    .ToListAsync(ct);

                return OperationResult<List<OrdenTrabajoAdjuntoDto>>.SuccessResult(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar adjuntos de la orden de trabajo {Id}", idOrdenTrabajo);
                return OperationResult<List<OrdenTrabajoAdjuntoDto>>.Failure(
                    "No se pudieron leer los adjuntos de la orden de trabajo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OrdenTrabajoAdjuntoDescargaDto>> DescargarAsync(
            int idAdjunto,
            CancellationToken ct = default)
        {
            try
            {
                var entidad = await GetQuery()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == idAdjunto, ct);
                if (entidad == null)
                {
                    return OperationResult<OrdenTrabajoAdjuntoDescargaDto>.Failure(
                        MensajeAdjuntoNoEncontrado, "NOT_FOUND");
                }

                if (!await OrdenExisteAsync(entidad.IdOrdenTrabajo, ct))
                {
                    return OperationResult<OrdenTrabajoAdjuntoDescargaDto>.Failure(
                        MensajeAdjuntoNoEncontrado, "NOT_FOUND");
                }

                return OperationResult<OrdenTrabajoAdjuntoDescargaDto>.SuccessResult(
                    new OrdenTrabajoAdjuntoDescargaDto
                    {
                        Id = entidad.Id,
                        IdOrdenTrabajo = entidad.IdOrdenTrabajo,
                        Tipo = entidad.Tipo,
                        NombreArchivo = entidad.NombreArchivo,
                        ContentType = entidad.ContentType,
                        TamanoBytes = entidad.TamanoBytes,
                        Contenido = entidad.Contenido
                    });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al descargar adjunto de orden de trabajo {Id}", idAdjunto);
                return OperationResult<OrdenTrabajoAdjuntoDescargaDto>.Failure(
                    "No se pudo obtener el adjunto.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> EliminarAsync(
            int idAdjunto,
            CancellationToken ct = default)
        {
            try
            {
                var entidad = await GetQuery().FirstOrDefaultAsync(a => a.Id == idAdjunto, ct);
                if (entidad == null)
                    return OperationResult.Failure(MensajeAdjuntoNoEncontrado, "NOT_FOUND");

                if (!await OrdenExisteAsync(entidad.IdOrdenTrabajo, ct))
                    return OperationResult.Failure(MensajeAdjuntoNoEncontrado, "NOT_FOUND");

                await _repository.DeleteAsync(entidad);
                var guardados = await _unitOfWork.SaveAsync();
                if (guardados <= 0)
                    return OperationResult.Failure("No se pudo eliminar el adjunto.", "SAVE_FAILED");

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar adjunto de orden de trabajo {Id}", idAdjunto);
                return OperationResult.Failure("No se pudo eliminar el adjunto.", "DATABASE_ERROR");
            }
        }

        private async Task<bool> OrdenExisteAsync(int idOrdenTrabajo, CancellationToken ct)
            => await ObtenerIdLicenciaOrdenAsync(idOrdenTrabajo, ct) != null;

        private async Task<int?> ObtenerIdLicenciaOrdenAsync(int idOrdenTrabajo, CancellationToken ct)
        {
            if (idOrdenTrabajo <= 0)
                return null;

            var query = _unitOfWork.Repository<OrdenTrabajo>().Query().AsNoTracking();
            if (_userContext.IdCampaña.HasValue)
                query = query.Where(o => o.IdCampania == _userContext.IdCampaña.Value);

            return await query
                .Where(o => o.Id == idOrdenTrabajo)
                .Select(o => o.IdLicencia)
                .FirstOrDefaultAsync(ct);
        }

        private void DesprenderEntidad(AdjuntoOrdenTrabajo entidad)
        {
            try
            {
                var entry = _unitOfWork.Context.Entry(entidad);
                if (entry.State != EntityState.Detached)
                    entry.State = EntityState.Detached;
            }
            catch (Exception)
            {
                // El contexto puede estar dispuesto o la entidad ya no estar trackeada.
            }
        }

        private int ObtenerMaxDimensionLado()
        {
            var valor = _configuration?[ClaveConfigMaxDimensionLado];
            if (!int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var configurado))
                return MaxDimensionLadoPorDefecto;

            return ImagenDimensionValidator.NormalizarMaxDimension(configurado);
        }

        private static string NormalizarTipo(string? tipo)
            => (tipo ?? string.Empty).Trim().ToLowerInvariant();

        private static string NormalizarContentType(string? contentType)
        {
            var normalizado = (contentType ?? string.Empty)
                .Split(';')[0]
                .Trim()
                .ToLowerInvariant();
            // image/jpg es un alias histórico de image/jpeg.
            return normalizado == "image/jpg" ? "image/jpeg" : normalizado;
        }

        private int ObtenerLimiteBytes()
        {
            var valor = _configuration?[ClaveConfigLimite];
            return int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var configurado)
                   && configurado > 0
                ? Math.Min(configurado, LimiteBytesMaximoConfigurable)
                : LimiteBytesPorDefecto;
        }

        private int ObtenerMaxAdjuntos()
        {
            var valor = _configuration?[ClaveConfigMaxAdjuntos];
            return int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var configurado)
                   && configurado > 0
                ? configurado
                : MaxAdjuntosPorDefecto;
        }

        private static bool TryDetectarFormato(
            byte[] bytes,
            out string contentType,
            out string[] extensiones)
        {
            contentType = string.Empty;
            extensiones = Array.Empty<string>();

            if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            {
                contentType = "image/jpeg";
                extensiones = new[] { ".jpg", ".jpeg" };
                return true;
            }

            if (bytes.Length >= 8
                && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            {
                contentType = "image/png";
                extensiones = new[] { ".png" };
                return true;
            }

            if (bytes.Length >= 12
                && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F'
                && bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P')
            {
                contentType = "image/webp";
                extensiones = new[] { ".webp" };
                return true;
            }

            if (bytes.Length >= 5
                && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F' && bytes[4] == '-')
            {
                contentType = "application/pdf";
                extensiones = new[] { ".pdf" };
                return true;
            }

            return false;
        }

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

            if (nombre.Length > LongitudMaximaNombreArchivo)
            {
                var extension = Path.GetExtension(nombre);
                var nombreBase = Path.GetFileNameWithoutExtension(nombre);
                if (!string.IsNullOrEmpty(extension) && extension.Length < LongitudMaximaNombreArchivo)
                {
                    var maxBase = LongitudMaximaNombreArchivo - extension.Length;
                    nombre = (nombreBase.Length > maxBase ? nombreBase[..maxBase] : nombreBase) + extension;
                }
                else
                {
                    nombre = nombre[..LongitudMaximaNombreArchivo];
                }
            }

            return nombre;
        }

        private static string FormatearLimite(int bytes)
        {
            if (bytes % (1024 * 1024) == 0)
                return $"{bytes / (1024 * 1024)} MB";
            if (bytes % 1024 == 0)
                return $"{bytes / 1024} KB";
            return $"{bytes} bytes";
        }

        private static OrdenTrabajoAdjuntoDto MapDto(AdjuntoOrdenTrabajo entidad) => new()
        {
            Id = entidad.Id,
            IdOrdenTrabajo = entidad.IdOrdenTrabajo,
            Tipo = entidad.Tipo,
            NombreArchivo = entidad.NombreArchivo,
            ContentType = entidad.ContentType,
            TamanoBytes = entidad.TamanoBytes,
            FechaCreacion = entidad.RegistrationDate,
            CreadoPor = entidad.RegistrationUser
        };
    }
}
