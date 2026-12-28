using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Lectura asistida de documentos (análisis de suelo y remitos). La subida
    /// valida tamaño/tipo/firma, guarda el documento y lo procesa con el
    /// proveedor IA para generar un borrador editable. NUNCA se crean entidades
    /// de negocio sin confirmación explícita; confirmar crea el AnalisisSuelo o
    /// la CompraProducto (con gasto y stock) dentro de una transacción.
    /// </summary>
    public class DocumentoExtraidoService : ServiceBase<DocumentoExtraido>, IDocumentoExtraidoService
    {
        private const int MaxNombreArchivo = 300;
        private const int MaxTextoGuardado = 10000;
        private const int MaxError = 1000;
        private const int ExpiracionHorasPorDefecto = 24;
        private const string MimeGenerico = "application/octet-stream";
        private static readonly ConcurrentDictionary<int, SemaphoreSlim> _confirmLocks = new();

        private static readonly string[] ExtensionesOrden =
        {
            ".pdf", ".png", ".jpg", ".jpeg", ".webp", ".txt", ".csv"
        };

        private static readonly Dictionary<string, string[]> MimesPermitidos = new(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = new[] { "application/pdf" },
            [".png"] = new[] { "image/png" },
            [".jpg"] = new[] { "image/jpeg" },
            [".jpeg"] = new[] { "image/jpeg" },
            [".webp"] = new[] { "image/webp" },
            [".txt"] = new[] { "text/plain" },
            [".csv"] = new[] { "text/csv", "text/plain", "application/csv", "application/vnd.ms-excel" }
        };

        private static readonly byte[] FirmaPng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] FirmaJpeg = { 0xFF, 0xD8, 0xFF };
        private static readonly byte[] FirmaPdf = { 0x25, 0x50, 0x44, 0x46 };

        private readonly IDocumentoIAProviderService _iaProvider;
        private readonly IActividadService _actividadService;
        private readonly ICicloCultivoService _cicloCultivoService;
        private readonly ICompraProductoService _compraProductoService;
        private readonly IConfiguration _configuration;
        private readonly ITenantScopeAccessor? _tenantAccessor;
        private readonly int _expiracionHoras;

        public DocumentoExtraidoService(
            IUnitOfWork unitOfWork,
            ILogger<DocumentoExtraidoService> logger,
            IUserContext userContext,
            IConfiguration configuration,
            IDocumentoIAProviderService iaProvider,
            IActividadService actividadService,
            ICicloCultivoService cicloCultivoService,
            ICompraProductoService compraProductoService,
            ITenantScopeAccessor? tenantAccessor = null)
            : base(unitOfWork, logger, userContext)
        {
            _iaProvider = iaProvider;
            _actividadService = actividadService;
            _cicloCultivoService = cicloCultivoService;
            _compraProductoService = compraProductoService;
            _configuration = configuration;
            _tenantAccessor = tenantAccessor;
            _expiracionHoras = LeerEnteroPositivo(configuration["DocumentoIA:ExpiracionHoras"], ExpiracionHorasPorDefecto);
        }

        public bool Habilitado => _iaProvider.Habilitado;
        public int MaxBytes => _iaProvider.MaxBytes;
        public string AcceptArchivo => string.Join(",", ExtensionesOrden);

        private sealed class ArchivoValidado
        {
            public string Nombre { get; init; } = string.Empty;
            public string Mime { get; init; } = string.Empty;
            public string Extension { get; init; } = string.Empty;
            public string? TipoSolicitado { get; init; }
            public string? TextoPlano { get; init; }
        }

        public async Task<OperationResult<DocumentoExtraidoDto>> SubirYProcesarAsync(
            string nombreArchivo,
            string? contentType,
            byte[] contenido,
            string? tipoDocumento,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Habilitado)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "La lectura de documentos está deshabilitada.", "DOCUMENTO_IA_DESHABILITADO");

                if (!_userContext.IdLicencia.HasValue)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No hay una licencia activa para operar.", "NO_LICENSE");

                var validacion = ValidarArchivo(nombreArchivo, contentType, contenido, tipoDocumento);
                if (!validacion.Success)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        validacion.ErrorMessage, validacion.ErrorCode);

                var archivo = validacion.Data;
                var periodo = PeriodoActual();
                var disponibilidad = await ValidarPlanDisponibleAsync(periodo, cancellationToken);
                if (!disponibilidad.Success)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        disponibilidad.ErrorMessage, disponibilidad.ErrorCode);

                var documento = new DocumentoExtraido
                {
                    IdUsuario = _userContext.IdUsuario,
                    NombreArchivo = archivo.Nombre,
                    TipoContenido = archivo.Mime,
                    TamanoBytes = contenido.Length,
                    TipoDocumento = archivo.TipoSolicitado ?? string.Empty,
                    Estado = EstadoDocumentoExtraido.Pendiente,
                    TextoExtraido = archivo.TextoPlano
                };

                await _repository.AddAsync(documento);
                var guardado = await _unitOfWork.SaveAsync();
                if (guardado <= 0)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se pudo guardar el documento.", "SAVE_FAILED");

                // Se procesa de forma síncrona: el documento queda Procesado o
                // Error, pero siempre persistido y sin crear entidades de negocio.
                await ProcesarConProveedorAsync(documento, contenido, archivo.Mime, archivo.TipoSolicitado, cancellationToken);

                return OperationResult<DocumentoExtraidoDto>.SuccessResult(MapearDto(documento));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al subir documento para extracción");
                return OperationResult<DocumentoExtraidoDto>.Failure(
                    "No se pudo subir el documento.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<DocumentoExtraidoDto>>> ListarAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                await MarcarPendientesExpiradosAsync(cancellationToken);
                var documentos = await _repository.Query()
                    .AsNoTracking()
                    .OrderByDescending(d => d.Id)
                    .ToListAsync(cancellationToken);
                return OperationResult<List<DocumentoExtraidoDto>>.SuccessResult(
                    documentos.Select(MapearDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar documentos extraídos");
                return OperationResult<List<DocumentoExtraidoDto>>.Failure(
                    "No se pudieron leer los documentos.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<DocumentoExtraidoDto>> ObtenerAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var documento = await _repository.Query()
                    .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
                if (documento == null)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se encontró el documento.", "NOT_FOUND");

                if (documento.Estado == EstadoDocumentoExtraido.Pendiente && EstaExpirado(documento))
                {
                    MarcarExpirado(documento);
                    await _unitOfWork.SaveAsync();
                }

                return OperationResult<DocumentoExtraidoDto>.SuccessResult(MapearDto(documento));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener documento extraído {Id}", id);
                return OperationResult<DocumentoExtraidoDto>.Failure(
                    "No se pudo leer el documento.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<DocumentoExtraidoDto>> ProcesarAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Habilitado)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "La lectura de documentos está deshabilitada.", "DOCUMENTO_IA_DESHABILITADO");

                var documento = await _repository.Query()
                    .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
                if (documento == null)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se encontró el documento.", "NOT_FOUND");

                if (documento.Estado == EstadoDocumentoExtraido.Pendiente && EstaExpirado(documento))
                {
                    MarcarExpirado(documento);
                    await _unitOfWork.SaveAsync();
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "El documento expiró; volvé a subirlo.", "DOCUMENTO_EXPIRADO");
                }

                if (documento.Estado != EstadoDocumentoExtraido.Pendiente
                    && documento.Estado != EstadoDocumentoExtraido.Error)
                {
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "Solo se pueden procesar documentos pendientes o con error.", "VALIDATION_ERROR");
                }

                var disponibilidad = await ValidarPlanDisponibleAsync(PeriodoActual(), cancellationToken);
                if (!disponibilidad.Success)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        disponibilidad.ErrorMessage, disponibilidad.ErrorCode);

                if (string.IsNullOrWhiteSpace(documento.TextoExtraido))
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se puede reprocesar el documento porque no tiene texto guardado; volvé a subir el archivo.",
                        "SIN_TEXTO");

                return await ReprocesarDesdeTextoAsync(documento, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al procesar documento extraído {Id}", id);
                return OperationResult<DocumentoExtraidoDto>.Failure(
                    "No se pudo procesar el documento.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<DocumentoExtraidoDto>> ReintentarAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (!Habilitado)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "La lectura de documentos está deshabilitada.", "DOCUMENTO_IA_DESHABILITADO");

                var documento = await _repository.Query()
                    .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
                if (documento == null)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se encontró el documento.", "NOT_FOUND");

                if (documento.Estado == EstadoDocumentoExtraido.Pendiente && EstaExpirado(documento))
                {
                    MarcarExpirado(documento);
                    await _unitOfWork.SaveAsync();
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "El documento expiró; volvé a subirlo.", "DOCUMENTO_EXPIRADO");
                }

                if (documento.Estado != EstadoDocumentoExtraido.Error)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "Solo se pueden reintentar documentos con error.", "VALIDATION_ERROR");

                var disponibilidad = await ValidarPlanDisponibleAsync(PeriodoActual(), cancellationToken);
                if (!disponibilidad.Success)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        disponibilidad.ErrorMessage, disponibilidad.ErrorCode);

                if (string.IsNullOrWhiteSpace(documento.TextoExtraido))
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se puede reintentar el documento porque no tiene texto guardado; volvé a subir el archivo.",
                        "SIN_TEXTO");

                return await ReprocesarDesdeTextoAsync(documento, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al reintentar documento extraído {Id}", id);
                return OperationResult<DocumentoExtraidoDto>.Failure(
                    "No se pudo reintentar el documento.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<DocumentoConfirmacionDto>> ConfirmarAsync(
            int id,
            DocumentoBorradorDto borradorEditado,
            CancellationToken cancellationToken = default)
        {
            if (borradorEditado == null)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "El borrador es obligatorio.", "VALIDATION_ERROR");

            // Serializa confirmaciones concurrentes del mismo documento en el
            // proceso; en SQL Server se refuerza con UPDLOCK/HOLDLOCK dentro de la
            // transacción para múltiples instancias.
            var gate = _confirmLocks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                // La expiración se persiste ANTES de abrir la transacción para que
                // el rollback no la revierta.
                var previo = await _repository.Query()
                    .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
                if (previo == null)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "No se encontró el documento.", "NOT_FOUND");
                if (previo.Estado == EstadoDocumentoExtraido.Pendiente && EstaExpirado(previo))
                {
                    MarcarExpirado(previo);
                    await _unitOfWork.SaveAsync();
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "El documento expiró; volvé a subirlo.", "DOCUMENTO_EXPIRADO");
                }

                return await EfTransactionHelper.ExecuteAsync<DocumentoConfirmacionDto>(
                    _unitOfWork.Context,
                    async () =>
                    {
                        DocumentoExtraido? documento;
                        if (_unitOfWork.Context.Database.IsRelational())
                        {
                            documento = await _unitOfWork.Context.Set<DocumentoExtraido>()
                                .FromSqlInterpolated(
                                    $"SELECT * FROM dbo.DocumentosExtraidos WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}")
                                .FirstOrDefaultAsync(cancellationToken);
                        }
                        else
                        {
                            documento = await _repository.Query()
                                .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
                        }

                        if (documento == null)
                            return OperationResult<DocumentoConfirmacionDto>.Failure(
                                "No se encontró el documento.", "NOT_FOUND");

                        switch (documento.Estado)
                        {
                            case EstadoDocumentoExtraido.Confirmado:
                                return OperationResult<DocumentoConfirmacionDto>.Failure(
                                    "El documento ya fue confirmado.", "VALIDATION_ERROR");
                            case EstadoDocumentoExtraido.Cancelado:
                                return OperationResult<DocumentoConfirmacionDto>.Failure(
                                    "El documento está cancelado y no se puede confirmar.", "VALIDATION_ERROR");
                            case EstadoDocumentoExtraido.Error:
                                return OperationResult<DocumentoConfirmacionDto>.Failure(
                                    "El documento tiene un error de extracción; reintentá o cargá los datos manualmente.",
                                    "VALIDATION_ERROR");
                            case EstadoDocumentoExtraido.Pendiente:
                                return OperationResult<DocumentoConfirmacionDto>.Failure(
                                    "El documento todavía no fue procesado.", "VALIDATION_ERROR");
                        }

                        var tipo = borradorEditado.TipoDocumento;
                        if (!Fase2DocumentoTipos.TryNormalizarTipoDocumento(tipo, permitirVacio: true, out var tipoNormalizado))
                            return OperationResult<DocumentoConfirmacionDto>.Failure(
                                "El tipo de documento es inválido.", "VALIDATION_ERROR");

                        tipoNormalizado ??= Fase2DocumentoTipos.TryNormalizarTipoDocumento(
                            documento.TipoDocumento, permitirVacio: true, out var tipoDoc)
                            ? tipoDoc
                            : null;

                        if (tipoNormalizado == null)
                            return OperationResult<DocumentoConfirmacionDto>.Failure(
                                "El tipo de documento es inválido.", "VALIDATION_ERROR");

                        borradorEditado.TipoDocumento = tipoNormalizado;

                        return tipoNormalizado == Fase2DocumentoTipos.AnalisisSuelo
                            ? await ConfirmarAnalisisAsync(documento, borradorEditado, cancellationToken)
                            : await ConfirmarRemitoAsync(documento, borradorEditado, cancellationToken);
                    },
                    cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al confirmar documento extraído {Id}", id);
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "No se pudo confirmar el documento.", "DATABASE_ERROR");
            }
            finally
            {
                gate.Release();
            }
        }

        public async Task<OperationResult<DocumentoExtraidoDto>> CancelarAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var documento = await _repository.Query()
                    .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
                if (documento == null)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se encontró el documento.", "NOT_FOUND");

                if (documento.Estado == EstadoDocumentoExtraido.Confirmado)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "No se puede cancelar un documento confirmado.", "VALIDATION_ERROR");

                if (documento.Estado == EstadoDocumentoExtraido.Cancelado)
                    return OperationResult<DocumentoExtraidoDto>.Failure(
                        "El documento ya está cancelado.", "VALIDATION_ERROR");

                documento.Estado = EstadoDocumentoExtraido.Cancelado;
                documento.Error = null;
                await _unitOfWork.SaveAsync();
                return OperationResult<DocumentoExtraidoDto>.SuccessResult(MapearDto(documento));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cancelar documento extraído {Id}", id);
                return OperationResult<DocumentoExtraidoDto>.Failure(
                    "No se pudo cancelar el documento.", "DATABASE_ERROR");
            }
        }

        private OperationResult<ArchivoValidado> ValidarArchivo(
            string nombreArchivo,
            string? contentType,
            byte[] contenido,
            string? tipoDocumento)
        {
            if (contenido == null || contenido.Length == 0)
                return OperationResult<ArchivoValidado>.Failure(
                    "Seleccioná un archivo para subir.", "ARCHIVO_VACIO");

            if (contenido.Length > MaxBytes)
                return OperationResult<ArchivoValidado>.Failure(
                    $"El archivo supera el tamaño máximo permitido ({FormatearTamano(MaxBytes)}).",
                    "LIMITE_EXCEDIDO");

            var nombre = Path.GetFileName((nombreArchivo ?? string.Empty).Trim());
            if (string.IsNullOrWhiteSpace(nombre))
                nombre = "documento";
            if (nombre.Length > MaxNombreArchivo)
                return OperationResult<ArchivoValidado>.Failure(
                    $"El nombre del archivo no puede superar los {MaxNombreArchivo} caracteres.", "VALIDATION_ERROR");

            var extension = Path.GetExtension(nombre).ToLowerInvariant();
            if (!MimesPermitidos.TryGetValue(extension, out var mimesExtension))
                return OperationResult<ArchivoValidado>.Failure(
                    "Formato no soportado. Usá PDF, PNG, JPG, WEBP, TXT o CSV.", "FORMATO_NO_SOPORTADO");

            var tipoDeclarado = (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
            if (tipoDeclarado.Length > 0
                && !string.Equals(tipoDeclarado, MimeGenerico, StringComparison.OrdinalIgnoreCase)
                && !mimesExtension.Contains(tipoDeclarado, StringComparer.OrdinalIgnoreCase))
            {
                return OperationResult<ArchivoValidado>.Failure(
                    "El tipo de archivo no es válido para la extensión.", "FORMATO_NO_SOPORTADO");
            }

            if (!CoincideFirma(extension, contenido))
                return OperationResult<ArchivoValidado>.Failure(
                    "El contenido del archivo no coincide con el formato declarado.", "FORMATO_INVALIDO");

            if (!Fase2DocumentoTipos.TryNormalizarTipoDocumento(tipoDocumento, permitirVacio: true, out var tipoSolicitado))
                return OperationResult<ArchivoValidado>.Failure(
                    "El tipo de documento debe ser AnalisisSuelo o Remito.", "VALIDATION_ERROR");

            string? textoPlano = null;
            if (extension is ".txt" or ".csv")
            {
                try
                {
                    textoPlano = Recortar(
                        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                            .GetString(contenido),
                        MaxTextoGuardado);
                }
                catch (DecoderFallbackException)
                {
                    return OperationResult<ArchivoValidado>.Failure(
                        "El archivo de texto no está en UTF-8 válido.", "ARCHIVO_INVALIDO");
                }
            }

            return OperationResult<ArchivoValidado>.SuccessResult(new ArchivoValidado
            {
                Nombre = nombre,
                Mime = mimesExtension[0],
                Extension = extension,
                TipoSolicitado = tipoSolicitado,
                TextoPlano = textoPlano
            });
        }

        private static bool CoincideFirma(string extension, byte[] contenido)
        {
            switch (extension)
            {
                case ".pdf":
                    return IniciaCon(contenido, FirmaPdf);
                case ".png":
                    return IniciaCon(contenido, FirmaPng);
                case ".jpg":
                case ".jpeg":
                    return IniciaCon(contenido, FirmaJpeg);
                case ".webp":
                    return contenido.Length >= 12
                        && contenido.AsSpan(0, 4).SequenceEqual("RIFF"u8)
                        && contenido.AsSpan(8, 4).SequenceEqual("WEBP"u8);
                default:
                    var limite = Math.Min(contenido.Length, 1024);
                    for (var i = 0; i < limite; i++)
                    {
                        if (contenido[i] == 0)
                            return false;
                    }
                    return true;
            }
        }

        private static bool IniciaCon(byte[] contenido, byte[] firma)
        {
            return contenido.Length >= firma.Length
                && contenido.AsSpan(0, firma.Length).SequenceEqual(firma);
        }

        private async Task<OperationResult> ValidarPlanDisponibleAsync(string periodo, CancellationToken cancellationToken)
        {
            var idLicencia = _userContext.IdLicencia;
            if (!idLicencia.HasValue)
                return OperationResult.Failure("No hay una licencia activa para operar.", "NO_LICENSE");

            var licencia = await _unitOfWork.Repository<Licencia>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == idLicencia.Value, cancellationToken);
            return await Fase2ConsumoIA.ValidarDisponibleAsync(
                _unitOfWork, licencia, periodo, cancellationToken,
                configuration: _configuration, tenantAccessor: _tenantAccessor);
        }

        private async Task<OperationResult<DocumentoExtraidoDto>> ProcesarConProveedorAsync(
            DocumentoExtraido documento,
            byte[] contenido,
            string mime,
            string? tipoSolicitado,
            CancellationToken cancellationToken)
        {
            OperationResult<ResultadoExtraccionDocumentoDto> extraccion;
            UsoIAServicio? uso = null;
            try
            {
                if (_iaProvider is IDocumentoIAProviderConUso conUso)
                {
                    var resultado = await conUso.ExtraerConUsoAsync(
                        documento.NombreArchivo, mime, contenido, tipoSolicitado, cancellationToken);
                    uso = resultado.Data?.Uso;
                    if (resultado.Success && resultado.Data != null)
                    {
                        extraccion = resultado.Data.Exito
                            ? OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(resultado.Data.Resultado)
                            : OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                                resultado.Data.ErrorMessage ?? "La respuesta del proveedor de IA es inválida.",
                                resultado.Data.ErrorCode ?? "RESPUESTA_IA_INVALIDA");
                    }
                    else
                    {
                        extraccion = OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                            resultado.ErrorMessage, resultado.ErrorCode);
                    }
                }
                else
                {
                    extraccion = await _iaProvider.ExtraerAsync(
                        documento.NombreArchivo, mime, contenido, tipoSolicitado, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error invocando proveedor de IA para documento {Id}", documento.Id);
                extraccion = OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                    "El proveedor de IA falló al procesar el documento.", "PROVEEDOR_ERROR");
            }

            return await AplicarExtraccionAsync(documento, extraccion, uso, cancellationToken);
        }

        private async Task<OperationResult<DocumentoExtraidoDto>> ReprocesarDesdeTextoAsync(
            DocumentoExtraido documento,
            CancellationToken cancellationToken)
        {
            OperationResult<ResultadoExtraccionDocumentoDto> extraccion;
            UsoIAServicio? uso = null;
            try
            {
                var tipo = string.IsNullOrWhiteSpace(documento.TipoDocumento) ? null : documento.TipoDocumento;
                if (_iaProvider is IDocumentoIAProviderConUso conUso)
                {
                    var resultado = await conUso.ExtraerDesdeTextoConUsoAsync(
                        documento.TextoExtraido ?? string.Empty, tipo, cancellationToken);
                    uso = resultado.Data?.Uso;
                    if (resultado.Success && resultado.Data != null)
                    {
                        extraccion = resultado.Data.Exito
                            ? OperationResult<ResultadoExtraccionDocumentoDto>.SuccessResult(resultado.Data.Resultado)
                            : OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                                resultado.Data.ErrorMessage ?? "La respuesta del proveedor de IA es inválida.",
                                resultado.Data.ErrorCode ?? "RESPUESTA_IA_INVALIDA");
                    }
                    else
                    {
                        extraccion = OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                            resultado.ErrorMessage, resultado.ErrorCode);
                    }
                }
                else
                {
                    extraccion = await _iaProvider.ExtraerDesdeTextoAsync(
                        documento.TextoExtraido ?? string.Empty, tipo, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error invocando proveedor de IA al reprocesar documento {Id}", documento.Id);
                extraccion = OperationResult<ResultadoExtraccionDocumentoDto>.Failure(
                    "El proveedor de IA falló al procesar el documento.", "PROVEEDOR_ERROR");
            }

            return await AplicarExtraccionAsync(documento, extraccion, uso, cancellationToken);
        }

        private async Task<OperationResult<DocumentoExtraidoDto>> AplicarExtraccionAsync(
            DocumentoExtraido documento,
            OperationResult<ResultadoExtraccionDocumentoDto> extraccion,
            UsoIAServicio? uso,
            CancellationToken cancellationToken)
        {
            // El consumo se registra siempre que hubo una llamada al proveedor
            // (éxito o fallo posterior de parseo/validación), antes de cualquier
            // retorno temprano, para que no se pueda evadir cupo/presupuesto.
            if (uso != null || extraccion.Success)
            {
                await Fase2ConsumoIA.RegistrarAsync(
                    _unitOfWork,
                    Fase2ConsumoIA.ServicioDocumentoIA,
                    PeriodoActual(),
                    cancellationToken,
                    tokensEntrada: uso?.TokensEntrada ?? 0,
                    tokensSalida: uso?.TokensSalida ?? 0,
                    costoEstimadoUsd: uso?.CostoEstimadoUsd ?? 0m,
                    logger: _logger,
                    configuration: _configuration,
                    tenantAccessor: _tenantAccessor,
                    idLicencia: _userContext.IdLicencia);

                // En SQL Server el registro del consumo abre una transacción y
                // limpia el change tracker (EfTransactionHelper); se vuelve a
                // adjuntar el documento para persistir el resultado en la misma
                // instancia que el llamador mapea al finalizar.
                if (_unitOfWork.Context.Database.IsRelational())
                {
                    var entry = _unitOfWork.Context.Entry(documento);
                    if (entry.State == EntityState.Detached)
                        entry.State = EntityState.Modified;
                }
            }

            if (!extraccion.Success || extraccion.Data == null)
            {
                var mensaje = string.IsNullOrWhiteSpace(extraccion.ErrorMessage)
                    ? "No se pudo procesar el documento."
                    : extraccion.ErrorMessage;
                var codigo = string.IsNullOrWhiteSpace(extraccion.ErrorCode)
                    ? "PROCESO_FALLIDO"
                    : extraccion.ErrorCode;
                documento.Estado = EstadoDocumentoExtraido.Error;
                documento.Error = Recortar(mensaje, MaxError);
                await _unitOfWork.SaveAsync();
                return OperationResult<DocumentoExtraidoDto>.Failure(mensaje, codigo);
            }

            var datos = extraccion.Data;
            if (!Fase2DocumentoTipos.TryNormalizarTipoDocumento(datos.TipoDocumento, permitirVacio: true, out var tipo)
                || tipo == null)
            {
                documento.Estado = EstadoDocumentoExtraido.Error;
                documento.Error = "La respuesta de IA no indicó un tipo de documento válido.";
                await _unitOfWork.SaveAsync();
                return OperationResult<DocumentoExtraidoDto>.Failure(documento.Error, "RESPUESTA_IA_INVALIDA");
            }

            var borrador = datos.Borrador ?? new DocumentoBorradorDto();
            borrador.TipoDocumento = tipo;
            if (!Fase2DocumentoTipos.TieneDatosMinimos(borrador))
            {
                documento.Estado = EstadoDocumentoExtraido.Error;
                documento.Error = "No se pudieron extraer campos reconocidos del documento.";
                await _unitOfWork.SaveAsync();
                return OperationResult<DocumentoExtraidoDto>.Failure(documento.Error, "EXTRACCION_SIN_DATOS");
            }

            documento.TipoDocumento = tipo;
            documento.TextoExtraido = string.IsNullOrWhiteSpace(datos.TextoExtraido)
                ? documento.TextoExtraido
                : Recortar(datos.TextoExtraido, MaxTextoGuardado);
            documento.BorradorJson = JsonSerializer.Serialize(borrador);
            documento.Estado = EstadoDocumentoExtraido.Procesado;
            documento.Error = null;
            documento.IdEntidadResultado = null;
            await _unitOfWork.SaveAsync();

            return OperationResult<DocumentoExtraidoDto>.SuccessResult(MapearDto(documento));
        }

        private async Task<OperationResult<DocumentoConfirmacionDto>> ConfirmarAnalisisAsync(
            DocumentoExtraido documento,
            DocumentoBorradorDto borrador,
            CancellationToken cancellationToken)
        {
            var tieneDatos = borrador.PH.HasValue
                || borrador.MateriaOrganica.HasValue
                || borrador.Nitrogeno.HasValue
                || borrador.Fosforo.HasValue
                || borrador.Potasio.HasValue
                || borrador.ConductividadElectrica.HasValue
                || borrador.CIC.HasValue
                || !string.IsNullOrWhiteSpace(borrador.Textura);
            if (!tieneDatos)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "Cargá al menos un parámetro del análisis (pH, materia orgánica, textura, etc.).",
                    "VALIDATION_ERROR");

            if (borrador.PH.HasValue && (borrador.PH.Value < 0m || borrador.PH.Value > 14m))
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "El pH debe estar entre 0 y 14.", "VALIDATION_ERROR");

            if ((borrador.MateriaOrganica ?? 0m) < 0m
                || (borrador.Nitrogeno ?? 0m) < 0m
                || (borrador.Fosforo ?? 0m) < 0m
                || (borrador.Potasio ?? 0m) < 0m
                || (borrador.ConductividadElectrica ?? 0m) < 0m
                || (borrador.CIC ?? 0m) < 0m
                || (borrador.ProfundidadCm ?? 0m) < 0m)
            {
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "Los valores del análisis no pueden ser negativos.", "VALIDATION_ERROR");
            }

            if (!string.IsNullOrWhiteSpace(borrador.Textura) && borrador.Textura.Trim().Length > 50)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "La textura no puede superar los 50 caracteres.", "VALIDATION_ERROR");

            var idCampania = _userContext.IdCampaña;
            if (!idCampania.HasValue)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "No hay una campaña activa para confirmar el análisis.", "VALIDATION_ERROR");

            var campania = await _unitOfWork.Repository<Campania>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == idCampania.Value, cancellationToken);
            if (campania == null)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "La campaña activa no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

            if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                || campania.EstadosCampania == EstadosCamapaña.Cancelada)
            {
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "La campaña activa está finalizada o cancelada; no se pueden cargar labores.", "VALIDATION_ERROR");
            }

            var lotes = await _unitOfWork.Repository<Lote>().Query()
                .AsNoTracking()
                .Where(l => l.IdCampania == idCampania.Value)
                .ToListAsync(cancellationToken);

            Lote? lote;
            if (borrador.IdLote.HasValue && borrador.IdLote.Value > 0)
            {
                lote = lotes.FirstOrDefault(l => l.Id == borrador.IdLote.Value);
                if (lote == null)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "El lote seleccionado no existe en la campaña activa o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
            }
            else if (!string.IsNullOrWhiteSpace(borrador.LoteNombre))
            {
                var buscado = Fase2DocumentoTipos.NormalizarTexto(borrador.LoteNombre);
                var coincidencias = lotes.Where(l =>
                {
                    var nombre = Fase2DocumentoTipos.NormalizarTexto(l.Nombre);
                    return nombre == buscado || nombre.Contains(buscado, StringComparison.Ordinal);
                }).ToList();

                if (coincidencias.Count == 0)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "No se encontró el lote indicado en la campaña activa. Seleccioná un lote válido.",
                        "VALIDATION_ERROR");
                if (coincidencias.Count > 1)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "Hay más de un lote con ese nombre en la campaña; seleccioná el lote exacto.",
                        "VALIDATION_ERROR");
                lote = coincidencias[0];
            }
            else
            {
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "Seleccioná un lote para el análisis de suelo.", "VALIDATION_ERROR");
            }

            var cicloResult = await _cicloCultivoService.ObtenerCicloActivoAsync(lote.Id);
            if (!cicloResult.Success || cicloResult.Data == null)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "El lote no tiene un ciclo de cultivo activo en la campaña; cargá una siembra o creá el ciclo antes de confirmar.",
                    "VALIDATION_ERROR");

            var tiposActividad = await _unitOfWork.Repository<TipoActividad>().Query()
                .AsNoTracking()
                .ToListAsync(cancellationToken);
            var tipoActividad = tiposActividad.FirstOrDefault(t => t.Id == (int)TipoActividadEnum.AnalisisSuelo)
                ?? tiposActividad.FirstOrDefault(t =>
                    Fase2DocumentoTipos.NormalizarTexto(t.Nombre).Contains("analisis", StringComparison.Ordinal));
            if (tipoActividad == null)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "No está configurado el tipo de actividad Análisis de suelo.", "VALIDATION_ERROR");

            int? idLaboratorio = null;
            var observacion = (borrador.Observacion ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(borrador.Laboratorio))
            {
                var laboratorioTexto = borrador.Laboratorio.Trim();
                var catalogos = await _unitOfWork.Repository<Catalogo>().Query()
                    .AsNoTracking()
                    .Where(c => c.Tipo == TipoCatalogoEnum.Laboratorio)
                    .ToListAsync(cancellationToken);
                var buscadoLab = Fase2DocumentoTipos.NormalizarTexto(laboratorioTexto);
                var coincidenciaLab = catalogos
                    .Where(c => Fase2DocumentoTipos.NormalizarTexto(c.Nombre) == buscadoLab)
                    .ToList();
                if (coincidenciaLab.Count == 0)
                {
                    coincidenciaLab = catalogos
                        .Where(c => Fase2DocumentoTipos.NormalizarTexto(c.Nombre).Contains(buscadoLab, StringComparison.Ordinal))
                        .ToList();
                }

                if (coincidenciaLab.Count == 1)
                {
                    idLaboratorio = coincidenciaLab[0].Id;
                }
                else
                {
                    var prefijo = $"Laboratorio: {laboratorioTexto}";
                    observacion = string.IsNullOrEmpty(observacion)
                        ? prefijo
                        : $"{prefijo} - {observacion}";
                }
            }

            if (observacion.Length > 4000)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "La observación no puede superar los 4000 caracteres.", "VALIDATION_ERROR");

            var idMoneda = (int)_userContext.User.Moneda;
            if (idMoneda != (int)Monedas.Peso && idMoneda != (int)Monedas.DolarOficial)
                idMoneda = (int)Monedas.Peso;

            var fecha = borrador.Fecha.HasValue
                ? borrador.Fecha.Value.ToDateTime(TimeOnly.MinValue)
                : TimeHelper.GetArgentinaTime();

            var analisis = new AnalisisSuelo
            {
                ProfundidadCm = borrador.ProfundidadCm,
                PH = borrador.PH,
                MateriaOrganica = borrador.MateriaOrganica,
                Nitrogeno = borrador.Nitrogeno,
                Fosforo = borrador.Fosforo,
                Potasio = borrador.Potasio,
                ConductividadElectrica = borrador.ConductividadElectrica,
                CIC = borrador.CIC,
                Textura = borrador.Textura?.Trim() ?? string.Empty,
                IdLaboratorio = idLaboratorio,
                Fecha = fecha,
                Observacion = observacion,
                IdLote = lote.Id,
                IdCampania = campania.Id,
                IdTipoActividad = tipoActividad.Id,
                IdCicloCultivo = cicloResult.Data.Id,
                IdMoneda = idMoneda,
                IdUsuario = _userContext.IdUsuario > 0 ? _userContext.IdUsuario : null
            };

            var guardado = await _actividadService.SaveActividadAsync(new List<ILabor> { analisis });
            if (!guardado.Success)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    guardado.ErrorMessage, string.IsNullOrWhiteSpace(guardado.ErrorCode) ? "SAVE_FAILED" : guardado.ErrorCode);

            if (analisis.Id <= 0)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "No se pudo confirmar el análisis de suelo.", "SAVE_FAILED");

            documento.Estado = EstadoDocumentoExtraido.Confirmado;
            documento.IdEntidadResultado = analisis.Id;
            documento.BorradorJson = JsonSerializer.Serialize(borrador);
            documento.Error = null;
            await _unitOfWork.SaveAsync();

            return OperationResult<DocumentoConfirmacionDto>.SuccessResult(new DocumentoConfirmacionDto
            {
                IdDocumento = documento.Id,
                TipoDocumento = Fase2DocumentoTipos.AnalisisSuelo,
                Estado = EstadoDocumentoExtraido.Confirmado.ToString(),
                IdEntidadResultado = analisis.Id
            });
        }

        private async Task<OperationResult<DocumentoConfirmacionDto>> ConfirmarRemitoAsync(
            DocumentoExtraido documento,
            DocumentoBorradorDto borrador,
            CancellationToken cancellationToken)
        {
            var productos = await _unitOfWork.Repository<Producto>().Query()
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            int idProducto;
            if (borrador.IdProducto.HasValue)
            {
                var producto = productos.FirstOrDefault(p => p.Id == borrador.IdProducto.Value);
                if (producto == null)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "El producto seleccionado no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                idProducto = producto.Id;
            }
            else if (!string.IsNullOrWhiteSpace(borrador.ProductoTexto))
            {
                var buscado = Fase2DocumentoTipos.NormalizarTexto(borrador.ProductoTexto);
                var coincidencias = productos.Where(p =>
                {
                    var nombre = Fase2DocumentoTipos.NormalizarTexto(p.Nombre);
                    return nombre == buscado || nombre.Contains(buscado, StringComparison.Ordinal);
                }).ToList();
                if (coincidencias.Count == 0)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "No se encontró el producto indicado. Seleccioná un producto antes de confirmar.",
                        "VALIDATION_ERROR");
                if (coincidencias.Count > 1)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "Hay varios productos que coinciden con el texto; seleccioná uno antes de confirmar.",
                        "VALIDATION_ERROR");
                idProducto = coincidencias[0].Id;
            }
            else
            {
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "Seleccioná un producto antes de confirmar.", "VALIDATION_ERROR");
            }

            var cantidad = borrador.Cantidad ?? 0m;
            if (cantidad <= 0m)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "La cantidad debe ser mayor a cero.", "VALIDATION_ERROR");

            decimal precioUnitario;
            if (borrador.PrecioUnitario.HasValue)
            {
                if (borrador.PrecioUnitario.Value <= 0m)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "El precio unitario debe ser mayor a cero.", "VALIDATION_ERROR");
                precioUnitario = borrador.PrecioUnitario.Value;
            }
            else if (borrador.Total.HasValue && borrador.Total.Value > 0m)
            {
                precioUnitario = Math.Round(borrador.Total.Value / cantidad, 4);
            }
            else
            {
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "El precio unitario debe ser mayor a cero.", "VALIDATION_ERROR");
            }

            int idMoneda;
            var monedaNormalizada = Fase2DocumentoTipos.NormalizarTexto(borrador.Moneda);
            if (monedaNormalizada is "" or "ars" or "peso" or "pesos" or "$")
                idMoneda = (int)Monedas.Peso;
            else if (monedaNormalizada is "usd" or "u$s" or "dolar" or "dolares" or "us$")
                idMoneda = (int)Monedas.DolarOficial;
            else
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "La moneda debe ser ARS o USD.", "VALIDATION_ERROR");

            var depositos = await _unitOfWork.Repository<Deposito>().Query()
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            Deposito? deposito;
            if (borrador.IdDeposito.HasValue)
            {
                deposito = depositos.FirstOrDefault(d => d.Id == borrador.IdDeposito.Value);
                if (deposito == null)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "El depósito seleccionado no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
            }
            else
            {
                deposito = depositos.FirstOrDefault(d => d.EsPredeterminado && d.Activo)
                    ?? (depositos.Count == 1 && depositos[0].Activo ? depositos[0] : null);
                if (deposito == null)
                    return OperationResult<DocumentoConfirmacionDto>.Failure(
                        "Seleccioná un depósito para la compra.", "VALIDATION_ERROR");
            }

            var proveedor = string.IsNullOrWhiteSpace(borrador.Proveedor) ? null : borrador.Proveedor.Trim();
            if (proveedor != null && proveedor.Length > 200)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "El proveedor no puede superar los 200 caracteres.", "VALIDATION_ERROR");

            var numeroRemito = string.IsNullOrWhiteSpace(borrador.NumeroRemito) ? null : borrador.NumeroRemito.Trim();
            if (numeroRemito != null && numeroRemito.Length > 100)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "El número de remito no puede superar los 100 caracteres.", "VALIDATION_ERROR");

            var numeroComprobante = string.IsNullOrWhiteSpace(borrador.NumeroComprobante)
                ? null
                : borrador.NumeroComprobante.Trim();
            if (numeroComprobante != null && numeroComprobante.Length > 100)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "El número de comprobante no puede superar los 100 caracteres.", "VALIDATION_ERROR");

            var observacion = string.IsNullOrWhiteSpace(borrador.Observacion) ? null : borrador.Observacion.Trim();
            if (observacion != null && observacion.Length > 500)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "La observación no puede superar los 500 caracteres.", "VALIDATION_ERROR");

            var fecha = borrador.Fecha ?? DateOnly.FromDateTime(TimeHelper.GetArgentinaTime());

            var compra = new CompraProducto
            {
                Fecha = fecha,
                Proveedor = proveedor,
                NumeroRemito = numeroRemito,
                FechaRemito = numeroRemito == null ? null : fecha,
                NumeroComprobante = numeroComprobante,
                Observacion = observacion,
                IdMoneda = idMoneda,
                IdDeposito = deposito.Id,
                Detalles = new List<CompraProductoDetalle>
                {
                    new()
                    {
                        IdProducto = idProducto,
                        Cantidad = cantidad,
                        PrecioUnitario = precioUnitario
                    }
                }
            };

            var creada = await _compraProductoService.CreateAsync(compra);
            if (!creada.Success)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    creada.ErrorMessage, string.IsNullOrWhiteSpace(creada.ErrorCode) ? "SAVE_FAILED" : creada.ErrorCode);
            if (creada.Data == null || creada.Data.Id <= 0)
                return OperationResult<DocumentoConfirmacionDto>.Failure(
                    "No se pudo registrar la compra del remito.", "SAVE_FAILED");

            documento.Estado = EstadoDocumentoExtraido.Confirmado;
            documento.IdEntidadResultado = creada.Data.Id;
            documento.BorradorJson = JsonSerializer.Serialize(borrador);
            documento.Error = null;
            await _unitOfWork.SaveAsync();

            return OperationResult<DocumentoConfirmacionDto>.SuccessResult(new DocumentoConfirmacionDto
            {
                IdDocumento = documento.Id,
                TipoDocumento = Fase2DocumentoTipos.Remito,
                Estado = EstadoDocumentoExtraido.Confirmado.ToString(),
                IdEntidadResultado = creada.Data.Id,
                IdGasto = creada.Data.IdGasto
            });
        }

        private async Task MarcarPendientesExpiradosAsync(CancellationToken cancellationToken)
        {
            var limite = TimeHelper.GetArgentinaTime().AddHours(-_expiracionHoras);
            var expirados = await _repository.Query()
                .Where(d => d.Estado == EstadoDocumentoExtraido.Pendiente
                    && d.RegistrationDate != null
                    && d.RegistrationDate < limite)
                .ToListAsync(cancellationToken);
            if (expirados.Count == 0)
                return;

            foreach (var documento in expirados)
                MarcarExpirado(documento);

            await _unitOfWork.SaveAsync();
        }

        private bool EstaExpirado(DocumentoExtraido documento)
        {
            return documento.Estado == EstadoDocumentoExtraido.Pendiente
                && documento.RegistrationDate.HasValue
                && TimeHelper.GetArgentinaTime() - documento.RegistrationDate.Value
                    > TimeSpan.FromHours(_expiracionHoras);
        }

        private static void MarcarExpirado(DocumentoExtraido documento)
        {
            documento.Estado = EstadoDocumentoExtraido.Error;
            documento.Error = "El documento expiró; volvé a subirlo.";
        }

        private static DocumentoExtraidoDto MapearDto(DocumentoExtraido documento)
        {
            DocumentoBorradorDto? borrador = null;
            if (!string.IsNullOrWhiteSpace(documento.BorradorJson))
            {
                try
                {
                    borrador = JsonSerializer.Deserialize<DocumentoBorradorDto>(documento.BorradorJson);
                }
                catch (JsonException)
                {
                    borrador = null;
                }
            }

            return new DocumentoExtraidoDto
            {
                Id = documento.Id,
                NombreArchivo = documento.NombreArchivo,
                TipoContenido = documento.TipoContenido,
                TamanoBytes = documento.TamanoBytes,
                TipoDocumento = documento.TipoDocumento,
                Estado = documento.Estado.ToString(),
                TextoExtraido = documento.TextoExtraido,
                BorradorJson = documento.BorradorJson,
                Borrador = borrador,
                IdEntidadResultado = documento.IdEntidadResultado,
                Error = documento.Error,
                FechaCreacion = documento.RegistrationDate
            };
        }

        private static string PeriodoActual()
            => TimeHelper.GetArgentinaTime().ToString("yyyyMM", CultureInfo.InvariantCulture);

        private static string Recortar(string valor, int max)
        {
            if (string.IsNullOrEmpty(valor))
                return string.Empty;
            return valor.Length > max ? valor[..max] : valor;
        }

        private static string FormatearTamano(int bytes)
        {
            if (bytes >= 1024 * 1024)
                return (bytes / (1024m * 1024m)).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
            return Math.Max(1, bytes / 1024) + " KB";
        }

        private static int LeerEnteroPositivo(string? valor, int porDefecto)
        {
            return int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero) && numero > 0
                ? numero
                : porDefecto;
        }
    }
}
