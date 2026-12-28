using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Business.Externos.WhatsApp;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Vinculación de teléfonos con WhatsApp y procesamiento del webhook
    /// entrante (texto/audio/imagen) con IA + confirmación diferida.
    /// No escribe entidades de negocio: solo crea CapturaEntrante en estado
    /// pendiente/error y responde por WhatsApp.
    /// </summary>
    public class WhatsAppService : IWhatsAppService
    {
        private const int MaxTurnosAclaracion = 3;
        private const int MaxCodigosPorVentana = 5;
        private static readonly TimeSpan VentanaCodigos = TimeSpan.FromMinutes(10);

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<WhatsAppService> _logger;
        private readonly IUserContext _userContext;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly WhatsAppSettings _settings;
        private readonly IWhatsAppCloudClient _whatsAppClient;
        private readonly ITranscripcionAudioService _transcriptorAudio;
        private readonly IExtraccionLaborIAService _extractorLabor;
        private readonly IConsumoServicioService _consumoServicio;
        private readonly IMemoryCache? _memoryCache;
        private readonly string _publicBaseUrl;
        private readonly int _webhookMaxIntentos;
        private readonly int _webhookProcesandoTimeoutSegundos;
        private readonly int _webhookBackoffSegundos;
        private static readonly SemaphoreSlim _colaWebhookGate = new(1, 1);

        public WhatsAppService(
            IUnitOfWork unitOfWork,
            ILogger<WhatsAppService> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            IConfiguration configuration,
            IWhatsAppCloudClient whatsAppClient,
            ITranscripcionAudioService transcriptorAudio,
            IExtraccionLaborIAService extractorLabor,
            IConsumoServicioService consumoServicio,
            IMemoryCache? memoryCache = null)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _tenantAccessor = tenantAccessor;
            _settings = WhatsAppSettings.From(configuration);
            _whatsAppClient = whatsAppClient;
            _transcriptorAudio = transcriptorAudio;
            _extractorLabor = extractorLabor;
            _consumoServicio = consumoServicio;
            _memoryCache = memoryCache;
            _publicBaseUrl = configuration?["App:PublicBaseUrl"]?.Trim() ?? string.Empty;
            _webhookMaxIntentos = LeerEnteroAcotado(configuration?["WhatsApp:WebhookMaxIntentos"], 5, 1, 20);
            _webhookProcesandoTimeoutSegundos = LeerEnteroAcotado(
                configuration?["WhatsApp:WebhookProcesandoTimeoutSegundos"], 120, 10, 3600);
            _webhookBackoffSegundos = LeerEnteroAcotado(configuration?["WhatsApp:WebhookBackoffSegundos"], 30, 1, 3600);
        }

        private static int LeerEnteroAcotado(string? valor, int porDefecto, int minimo, int maximo)
            => int.TryParse(valor, out var numero)
                ? Math.Clamp(numero, minimo, maximo)
                : porDefecto;

        public static string? NormalizarTelefono(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor))
                return null;

            var texto = valor.Trim();
            if (texto.StartsWith("00", StringComparison.Ordinal))
                texto = texto[2..];

            var digitos = new string(texto.Where(char.IsDigit).ToArray());
            if (digitos.Length < 8 || digitos.Length > 15)
                return null;

            return digitos;
        }

        public static string HashCodigo(string codigo)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(codigo.Trim()))).ToLowerInvariant();

        public async Task<OperationResult<WhatsAppEstadoDto>> ObtenerEstadoAsync()
        {
            if (!_userContext.IdLicencia.HasValue)
                return OperationResult<WhatsAppEstadoDto>.Failure("No hay una licencia activa.", "NO_LICENSE");

            try
            {
                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == _userContext.IdLicencia.Value);

                var vinculos = await _unitOfWork.Repository<VinculoWhatsApp>().Query()
                    .AsNoTracking()
                    .Where(v => v.IdUsuario == _userContext.IdUsuario)
                    .ToListAsync();

                var vinculo = vinculos
                    .OrderByDescending(v => v.Activo)
                    .ThenByDescending(v => v.Estado == EstadoVinculoWhatsApp.Verificado)
                    .ThenByDescending(v => v.Id)
                    .FirstOrDefault();

                var permiteWhatsApp = await PlanCapacidades.PermiteWhatsAppAsync(_unitOfWork, licencia);
                var permiteIA = await PlanCapacidades.PermiteIAAsync(_unitOfWork, licencia);
                var cupoWhatsApp = await PlanCapacidades.CupoWhatsAppMesAsync(_unitOfWork, licencia);
                var cupoIA = await PlanCapacidades.CupoIAMesAsync(_unitOfWork, licencia);

                var ahora = TimeHelper.GetArgentinaTime();
                var consumoWhatsApp = await _consumoServicio.ObtenerConsumoAsync("WhatsApp", ahora);
                var consumoIA = await _consumoServicio.ObtenerConsumoAsync("IA", ahora);

                return OperationResult<WhatsAppEstadoDto>.SuccessResult(new WhatsAppEstadoDto
                {
                    Vinculado = vinculo != null
                        && vinculo.Activo
                        && vinculo.Estado == EstadoVinculoWhatsApp.Verificado,
                    TelefonoNormalizado = vinculo?.TelefonoNormalizado,
                    Estado = vinculo == null ? "SinVinculo" : vinculo.Estado.ToString(),
                    Activo = vinculo?.Activo ?? false,
                    FechaVerificacion = vinculo?.FechaVerificacion,
                    CodigoExpira = vinculo?.CodigoExpira,
                    Configurado = _settings.Configurado,
                    PermiteWhatsApp = permiteWhatsApp,
                    PermiteIA = permiteIA,
                    CupoWhatsAppMes = cupoWhatsApp,
                    CupoIAMes = cupoIA,
                    ConsumoWhatsAppMes = consumoWhatsApp.Success ? consumoWhatsApp.Data.Cantidad : 0,
                    ConsumoIAMes = consumoIA.Success ? consumoIA.Data.Cantidad : 0,
                    Periodo = ConsumoServicioService.ObtenerPeriodo(ahora)
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el estado de WhatsApp.");
                return OperationResult<WhatsAppEstadoDto>.Failure(
                    "No se pudo obtener el estado de WhatsApp.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<GenerarCodigoResultadoDto>> GenerarCodigoAsync(string? telefono)
        {
            if (!_userContext.IdLicencia.HasValue)
                return OperationResult<GenerarCodigoResultadoDto>.Failure("No hay una licencia activa.", "NO_LICENSE");

            var telefonoNormalizado = NormalizarTelefono(telefono);
            if (telefonoNormalizado == null)
                return OperationResult<GenerarCodigoResultadoDto>.Failure(
                    "Ingresá un teléfono válido (solo números, con código de país).", "VALIDATION_ERROR");

            try
            {
                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == _userContext.IdLicencia.Value);
                if (licencia == null)
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "No se encontró la licencia activa.", "NO_LICENSE");
                if (!licencia.Activo)
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "La licencia no está activa.", "PLAN_NOT_ALLOWED");

                if (!await PlanCapacidades.PermiteWhatsAppAsync(_unitOfWork, licencia))
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "Tu plan no incluye captura por WhatsApp.", "PLAN_NOT_ALLOWED");

                if (!PermitirGeneracionCodigo(telefonoNormalizado))
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "Demasiados intentos de vinculación. Esperá unos minutos antes de volver a intentar.",
                        "RATE_LIMITED");

                var globales = await BuscarVinculosActivosPorTelefonoAsync(telefonoNormalizado);
                if (globales.Any(v => v.IdLicencia != _userContext.IdLicencia.Value))
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "El teléfono no está disponible para vinculación.", "PHONE_IN_USE");

                var repo = _unitOfWork.Repository<VinculoWhatsApp>();
                var existentes = await repo.Query()
                    .Where(v => v.Activo && v.TelefonoNormalizado == telefonoNormalizado)
                    .ToListAsync();
                var existente = existentes.FirstOrDefault(v => v.IdUsuario == _userContext.IdUsuario);
                if (existente == null && existentes.Any(v => v.IdUsuario != _userContext.IdUsuario))
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "El teléfono no está disponible para vinculación.", "PHONE_IN_USE");

                var codigo = GenerarCodigo();
                var ahora = TimeHelper.GetArgentinaTime();
                var expira = ahora.AddMinutes(_settings.CodigoExpiracionMinutos);
                var esNuevo = existente == null;
                var vinculo = existente ?? new VinculoWhatsApp();
                vinculo.IdUsuario = _userContext.IdUsuario;
                vinculo.TelefonoNormalizado = telefonoNormalizado;
                vinculo.Estado = EstadoVinculoWhatsApp.Pendiente;
                vinculo.CodigoVerificacionHash = HashCodigo(codigo);
                vinculo.CodigoExpira = expira;
                vinculo.FechaVerificacion = null;
                vinculo.Activo = true;

                if (esNuevo)
                    await repo.AddAsync(vinculo);

                try
                {
                    await _unitOfWork.SaveAsync();
                }
                catch (DbUpdateException ex) when (EsColisionTelefono(ex))
                {
                    _unitOfWork.Context.ChangeTracker.Clear();
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "El teléfono ya tiene un vínculo activo.", "PHONE_IN_USE");
                }

                var minutos = _settings.CodigoExpiracionMinutos;
                var envio = await _whatsAppClient.EnviarTextoAsync(
                    telefonoNormalizado,
                    $"Tu código de verificación de RindeCampo es {codigo}. Vence en {minutos} minutos. Si no lo pediste, ignorá este mensaje.");

                if (!envio.Success)
                {
                    vinculo.Activo = false;
                    vinculo.Estado = EstadoVinculoWhatsApp.Revocado;
                    vinculo.CodigoVerificacionHash = null;
                    vinculo.CodigoExpira = null;
                    await _unitOfWork.SaveAsync();
                    _logger.LogWarning("No se pudo enviar el código de vinculación por WhatsApp ({Codigo}).", envio.ErrorCode);
                    return OperationResult<GenerarCodigoResultadoDto>.Failure(
                        "No se pudo enviar el código por WhatsApp. Intentá nuevamente más tarde.",
                        "WHATSAPP_SEND_FAILED");
                }

                return OperationResult<GenerarCodigoResultadoDto>.SuccessResult(new GenerarCodigoResultadoDto
                {
                    IdVinculo = vinculo.Id,
                    TelefonoNormalizado = telefonoNormalizado,
                    Expira = expira,
                    Mensaje = "Te enviamos un código de verificación por WhatsApp."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al generar el código de verificación de WhatsApp.");
                return OperationResult<GenerarCodigoResultadoDto>.Failure(
                    "No se pudo generar el código de verificación.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<VerificarCodigoResultadoDto>> VerificarCodigoAsync(string? telefono, string? codigo)
        {
            if (!_userContext.IdLicencia.HasValue)
                return OperationResult<VerificarCodigoResultadoDto>.Failure("No hay una licencia activa.", "NO_LICENSE");

            var telefonoNormalizado = NormalizarTelefono(telefono);
            if (telefonoNormalizado == null)
                return OperationResult<VerificarCodigoResultadoDto>.Failure(
                    "Ingresá un teléfono válido (solo números, con código de país).", "VALIDATION_ERROR");

            if (string.IsNullOrWhiteSpace(codigo))
                return OperationResult<VerificarCodigoResultadoDto>.Failure(
                    "Ingresá el código de verificación.", "VALIDATION_ERROR");

            try
            {
                var repo = _unitOfWork.Repository<VinculoWhatsApp>();
                var vinculos = await repo.Query()
                    .Where(v => v.Activo && v.TelefonoNormalizado == telefonoNormalizado)
                    .ToListAsync();
                var vinculo = vinculos.FirstOrDefault(v => v.IdUsuario == _userContext.IdUsuario)
                    ?? (EsAdministrador() ? vinculos.FirstOrDefault() : null);

                if (vinculo == null)
                    return OperationResult<VerificarCodigoResultadoDto>.Failure(
                        "No hay un vínculo pendiente para ese teléfono.", "NOT_FOUND");

                if (vinculo.Estado == EstadoVinculoWhatsApp.Verificado)
                    return OperationResult<VerificarCodigoResultadoDto>.Failure(
                        "El código ya fue utilizado.", "CODE_USED");

                if (vinculo.Estado != EstadoVinculoWhatsApp.Pendiente)
                    return OperationResult<VerificarCodigoResultadoDto>.Failure(
                        "El vínculo no está pendiente de verificación.", "INVALID_STATE");

                var ahora = TimeHelper.GetArgentinaTime();
                if (!vinculo.CodigoExpira.HasValue || ahora > vinculo.CodigoExpira.Value)
                    return OperationResult<VerificarCodigoResultadoDto>.Failure(
                        "El código expiró. Generá uno nuevo.", "CODE_EXPIRED");

                if (string.IsNullOrWhiteSpace(vinculo.CodigoVerificacionHash)
                    || !CodigoCoincide(codigo, vinculo.CodigoVerificacionHash))
                    return OperationResult<VerificarCodigoResultadoDto>.Failure(
                        "El código de verificación es inválido.", "INVALID_CODE");

                var globales = await BuscarVinculosActivosPorTelefonoAsync(telefonoNormalizado);
                if (globales.Any(v => v.Id != vinculo.Id
                    && v.IdLicencia != _userContext.IdLicencia.Value
                    && v.Activo))
                    return OperationResult<VerificarCodigoResultadoDto>.Failure(
                        "El teléfono no está disponible para vinculación.", "PHONE_IN_USE");

                vinculo.Estado = EstadoVinculoWhatsApp.Verificado;
                vinculo.FechaVerificacion = ahora;
                vinculo.CodigoVerificacionHash = null;
                vinculo.CodigoExpira = null;
                vinculo.Activo = true;
                await _unitOfWork.SaveAsync();

                return OperationResult<VerificarCodigoResultadoDto>.SuccessResult(new VerificarCodigoResultadoDto
                {
                    IdVinculo = vinculo.Id,
                    TelefonoNormalizado = vinculo.TelefonoNormalizado,
                    Estado = vinculo.Estado.ToString(),
                    FechaVerificacion = vinculo.FechaVerificacion
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al verificar el código de WhatsApp.");
                return OperationResult<VerificarCodigoResultadoDto>.Failure(
                    "No se pudo verificar el código.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> DesvincularAsync(int? id, string? telefono)
        {
            if (!_userContext.IdLicencia.HasValue)
                return OperationResult.Failure("No hay una licencia activa.", "NO_LICENSE");

            string? telefonoNormalizado = null;
            if (!id.HasValue)
            {
                if (string.IsNullOrWhiteSpace(telefono))
                    return OperationResult.Failure(
                        "Indicá el teléfono o el vínculo a desvincular.", "VALIDATION_ERROR");
                telefonoNormalizado = NormalizarTelefono(telefono);
                if (telefonoNormalizado == null)
                    return OperationResult.Failure(
                        "Ingresá un teléfono válido (solo números, con código de país).", "VALIDATION_ERROR");
            }

            try
            {
                var repo = _unitOfWork.Repository<VinculoWhatsApp>();
                VinculoWhatsApp? vinculo;
                if (id.HasValue)
                {
                    vinculo = await repo.Query().FirstOrDefaultAsync(v => v.Id == id.Value);
                }
                else
                {
                    vinculo = (await repo.Query()
                        .Where(v => v.TelefonoNormalizado == telefonoNormalizado)
                        .ToListAsync())
                        .OrderByDescending(v => v.Activo)
                        .FirstOrDefault();
                }

                if (vinculo == null)
                    return OperationResult.Failure("No se encontró el vínculo de WhatsApp.", "NOT_FOUND");

                if (vinculo.IdUsuario != _userContext.IdUsuario && !EsAdministrador())
                    return OperationResult.Failure("No se encontró el vínculo de WhatsApp.", "NOT_FOUND");

                if (vinculo.Estado == EstadoVinculoWhatsApp.Revocado && !vinculo.Activo)
                    return OperationResult.SuccessResult();

                vinculo.Estado = EstadoVinculoWhatsApp.Revocado;
                vinculo.Activo = false;
                vinculo.CodigoVerificacionHash = null;
                vinculo.CodigoExpira = null;
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al desvincular el teléfono de WhatsApp.");
                return OperationResult.Failure(
                    "No se pudo desvincular el teléfono.", "DATABASE_ERROR");
            }
        }

        /// <summary>
        /// Única búsqueda cross-tenant de vinculos por teléfono (necesaria
        /// porque el webhook es anónimo y el teléfono es la clave de ruteo).
        /// Abre un system scope acotado solo a esta lectura.
        /// </summary>
        private async Task<List<VinculoWhatsApp>> BuscarVinculosActivosPorTelefonoAsync(string telefonoNormalizado)
        {
            using var _ = _tenantAccessor.BeginSystemScope("búsqueda global de vínculo WhatsApp por teléfono");
            return await _unitOfWork.Repository<VinculoWhatsApp>().Query()
                .AsNoTracking()
                .Where(v => v.Activo && v.TelefonoNormalizado == telefonoNormalizado)
                .ToListAsync();
        }

        public async Task<OperationResult<ResultadoWebhookDto>> ProcesarWebhookAsync(
            string payloadJson,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(payloadJson))
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "El payload del webhook está vacío.", "INVALID_PAYLOAD");

            List<MensajeEntrante> mensajes;
            try
            {
                mensajes = ExtraerMensajes(payloadJson);
            }
            catch (JsonException)
            {
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "El payload del webhook no es JSON válido.", "INVALID_PAYLOAD");
            }
            catch (InvalidOperationException)
            {
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "El payload del webhook tiene una estructura inválida.", "INVALID_PAYLOAD");
            }

            var resultado = new ResultadoWebhookDto { MensajesRecibidos = mensajes.Count };
            foreach (var mensaje in mensajes)
            {
                try
                {
                    var procesamiento = await ProcesarMensajeAsync(mensaje, cancellationToken);
                    switch (procesamiento)
                    {
                        case ResultadoMensaje.Procesado:
                            resultado.Procesados++;
                            break;
                        case ResultadoMensaje.Duplicado:
                            resultado.Duplicados++;
                            break;
                        default:
                            resultado.Omitidos++;
                            break;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al procesar mensaje de WhatsApp {MessageId}.", mensaje.Id);
                    resultado.Omitidos++;
                }
            }

            return OperationResult<ResultadoWebhookDto>.SuccessResult(resultado);
        }

        /// <summary>
        /// Valida el payload y encola cada mensaje en la tabla persistente
        /// MensajesWebhookWhatsApp para responder rápido al proveedor. La cola
        /// es global y sólo se accede dentro de un system scope acotado.
        /// </summary>
        public async Task<OperationResult<ResultadoWebhookDto>> EncolarWebhookAsync(
            string payloadJson,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(payloadJson))
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "El payload del webhook est\u00e1 vac\u00edo.", "INVALID_PAYLOAD");

            List<MensajeEntrante> mensajes;
            try
            {
                mensajes = ExtraerMensajes(payloadJson);
            }
            catch (JsonException)
            {
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "El payload del webhook no es JSON v\u00e1lido.", "INVALID_PAYLOAD");
            }
            catch (InvalidOperationException)
            {
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "El payload del webhook tiene una estructura inv\u00e1lida.", "INVALID_PAYLOAD");
            }

            var resultado = new ResultadoWebhookDto { MensajesRecibidos = mensajes.Count };
            var ahora = TimeHelper.GetArgentinaTime();
            var limiteStale = ahora.AddSeconds(-_webhookProcesandoTimeoutSegundos);

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("encolar mensajes webhook WhatsApp");
                var repo = _unitOfWork.Repository<MensajeWebhookWhatsApp>();

                foreach (var mensaje in mensajes)
                {
                    try
                    {
                        var existente = await repo.Query()
                            .FirstOrDefaultAsync(m => m.ProveedorMessageId == mensaje.Id, cancellationToken);

                        if (existente == null)
                        {
                            await repo.AddAsync(new MensajeWebhookWhatsApp
                            {
                                ProveedorMessageId = mensaje.Id,
                                Telefono = mensaje.From,
                                TipoMensaje = mensaje.Tipo,
                                Texto = CapturaTextoHelper.Truncar(mensaje.Texto, 4000),
                                MediaId = mensaje.MediaId,
                                MimeType = mensaje.MimeType,
                                Estado = EstadoMensajeWebhookWhatsApp.Pendiente,
                                Intentos = 0,
                                ProximoIntento = ahora
                            });
                            await _unitOfWork.SaveAsync();
                            resultado.Encolados++;
                            continue;
                        }

                        var esReintentoValido = existente.Estado == EstadoMensajeWebhookWhatsApp.Error
                            && existente.Intentos < _webhookMaxIntentos;
                        var esProcesandoVencido = existente.Estado == EstadoMensajeWebhookWhatsApp.Procesando
                            && (!existente.FechaInicioProcesamiento.HasValue
                                || existente.FechaInicioProcesamiento.Value <= limiteStale);

                        if (esReintentoValido || esProcesandoVencido)
                        {
                            existente.Estado = EstadoMensajeWebhookWhatsApp.Pendiente;
                            existente.ProximoIntento = ahora;
                            existente.FechaInicioProcesamiento = null;
                            existente.FechaFinProcesamiento = null;
                            existente.Error = null;
                            await _unitOfWork.SaveAsync();
                            resultado.Encolados++;
                        }
                        else
                        {
                            resultado.Duplicados++;
                        }
                    }
                    catch (DbUpdateException ex) when (EsColisionColaWebhook(ex))
                    {
                        _unitOfWork.Context.ChangeTracker.Clear();
                        resultado.Duplicados++;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudieron encolar los mensajes del webhook de WhatsApp.");
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "No se pudieron encolar los mensajes del webhook.", "DATABASE_ERROR");
            }

            return OperationResult<ResultadoWebhookDto>.SuccessResult(resultado);
        }

        /// <summary>
        /// Procesa la cola persistente del webhook. Toma cada fila con una
        /// actualización condicional (UPDLOCK/ExecuteUpdate en SQL) para que dos
        /// instancias no procesen el mismo mensaje. Los errores transitorios se
        /// reintentan con backoff; al agotar intentos quedan en Error con mensaje.
        /// </summary>
        public async Task<OperationResult<ResultadoWebhookDto>> ProcesarPendientesAsync(
            int maxMensajes = 20,
            CancellationToken cancellationToken = default)
        {
            maxMensajes = Math.Clamp(maxMensajes, 1, 100);
            var resultado = new ResultadoWebhookDto();

            await _colaWebhookGate.WaitAsync(cancellationToken);
            try
            {
                var ahora = TimeHelper.GetArgentinaTime();
                var candidatos = await LeerCandidatosColaAsync(ahora, maxMensajes, cancellationToken);
                resultado.MensajesRecibidos = candidatos.Count;

                foreach (var fila in candidatos)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var intentos = fila.Intentos + 1;

                    if (fila.Intentos >= _webhookMaxIntentos)
                    {
                        await ActualizarColaConScopeAsync(
                            fila.Id,
                            EstadoMensajeWebhookWhatsApp.Error,
                            fila.Intentos,
                            ahora,
                            null,
                            "Se alcanz\u00f3 el m\u00e1ximo de intentos.",
                            null,
                            CancellationToken.None);
                        resultado.Errores++;
                        resultado.Omitidos++;
                        continue;
                    }

                    if (!await TomarMensajeColaAsync(fila.Id, ahora, cancellationToken))
                    {
                        resultado.Duplicados++;
                        continue;
                    }

                    var mensaje = new MensajeEntrante(
                        fila.ProveedorMessageId,
                        fila.Telefono,
                        fila.TipoMensaje,
                        fila.Texto,
                        fila.MediaId,
                        fila.MimeType);

                    try
                    {
                        // El procesamiento tenant-scoped debe correr FUERA del
                        // system scope de la cola para usar la conexión de app.
                        var procesamiento = await ProcesarMensajeAsync(mensaje, CancellationToken.None);
                        var captura = await LeerCapturaColaAsync(fila.ProveedorMessageId, CancellationToken.None);

                        if (captura != null && captura.Estado == EstadoCaptura.Error)
                        {
                            var error = string.IsNullOrWhiteSpace(captura.Error)
                                ? "No se pudo procesar el mensaje."
                                : captura.Error;
                            await ActualizarColaConScopeAsync(
                                fila.Id,
                                EstadoMensajeWebhookWhatsApp.Error,
                                intentos,
                                ahora,
                                null,
                                error,
                                captura.Id,
                                CancellationToken.None);
                            resultado.Errores++;
                            switch (procesamiento)
                            {
                                case ResultadoMensaje.Procesado:
                                    resultado.Procesados++;
                                    break;
                                case ResultadoMensaje.Duplicado:
                                    resultado.Duplicados++;
                                    break;
                                default:
                                    resultado.Omitidos++;
                                    break;
                            }
                            continue;
                        }

                        await ActualizarColaConScopeAsync(
                            fila.Id,
                            EstadoMensajeWebhookWhatsApp.Procesado,
                            intentos,
                            ahora,
                            null,
                            null,
                            captura?.Id,
                            CancellationToken.None);

                        switch (procesamiento)
                        {
                            case ResultadoMensaje.Procesado:
                                resultado.Procesados++;
                                break;
                            case ResultadoMensaje.Duplicado:
                                resultado.Duplicados++;
                                break;
                            default:
                                resultado.Omitidos++;
                                break;
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        await ActualizarColaConScopeAsync(
                            fila.Id,
                            EstadoMensajeWebhookWhatsApp.Pendiente,
                            intentos,
                            null,
                            ahora,
                            "Procesamiento cancelado; se reintenta.",
                            null,
                            CancellationToken.None);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al procesar un mensaje encolado del webhook de WhatsApp.");
                        var error = "No se pudo procesar el mensaje.";
                        if (intentos >= _webhookMaxIntentos)
                        {
                            await ActualizarColaConScopeAsync(
                                fila.Id,
                                EstadoMensajeWebhookWhatsApp.Error,
                                intentos,
                                ahora,
                                null,
                                error,
                                null,
                                CancellationToken.None);
                            resultado.Errores++;
                            resultado.Omitidos++;
                        }
                        else
                        {
                            var proximo = ahora.AddSeconds(CalcularBackoff(intentos));
                            await ActualizarColaConScopeAsync(
                                fila.Id,
                                EstadoMensajeWebhookWhatsApp.Pendiente,
                                intentos,
                                null,
                                proximo,
                                error,
                                null,
                                CancellationToken.None);
                            resultado.Errores++;
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al procesar la cola del webhook de WhatsApp.");
                return OperationResult<ResultadoWebhookDto>.Failure(
                    "No se pudo procesar la cola del webhook.", "DATABASE_ERROR");
            }
            finally
            {
                _colaWebhookGate.Release();
            }

            return OperationResult<ResultadoWebhookDto>.SuccessResult(resultado);
        }

        private async Task<List<MensajeWebhookWhatsApp>> LeerCandidatosColaAsync(
            DateTime ahora,
            int maxMensajes,
            CancellationToken cancellationToken)
        {
            using var _ = _tenantAccessor.BeginSystemScope("leer cola webhook WhatsApp");
            var limiteStale = ahora.AddSeconds(-_webhookProcesandoTimeoutSegundos);
            var repo = _unitOfWork.Repository<MensajeWebhookWhatsApp>();

            var vencidos = await repo.Query()
                .Where(m => m.Estado == EstadoMensajeWebhookWhatsApp.Procesando
                    && (!m.FechaInicioProcesamiento.HasValue
                        || m.FechaInicioProcesamiento.Value <= limiteStale))
                .ToListAsync(cancellationToken);
            if (vencidos.Count > 0)
            {
                foreach (var vencido in vencidos)
                {
                    vencido.Estado = EstadoMensajeWebhookWhatsApp.Pendiente;
                    vencido.ProximoIntento = ahora;
                    vencido.FechaInicioProcesamiento = null;
                    vencido.Error = "Procesamiento interrumpido; se reintenta.";
                }
                await _unitOfWork.SaveAsync();
                _unitOfWork.Context.ChangeTracker.Clear();
            }

            var candidatos = await repo.Query()
                .AsNoTracking()
                .Where(m => m.Estado == EstadoMensajeWebhookWhatsApp.Pendiente
                    && (m.ProximoIntento == null || m.ProximoIntento <= ahora))
                .OrderBy(m => m.Id)
                .Take(maxMensajes)
                .ToListAsync(cancellationToken);
            _unitOfWork.Context.ChangeTracker.Clear();
            return candidatos;
        }

        private async Task<bool> TomarMensajeColaAsync(
            int id,
            DateTime ahora,
            CancellationToken cancellationToken)
        {
            using var _ = _tenantAccessor.BeginSystemScope("tomar mensaje cola webhook WhatsApp");
            var tomado = await TomarParaProcesarAsync(id, ahora, cancellationToken);
            _unitOfWork.Context.ChangeTracker.Clear();
            return tomado;
        }

        private async Task<CapturaEntrante?> LeerCapturaColaAsync(
            string proveedorMessageId,
            CancellationToken cancellationToken)
        {
            using var _ = _tenantAccessor.BeginSystemScope("leer captura cola webhook WhatsApp");
            var captura = await _unitOfWork.Repository<CapturaEntrante>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    c => c.ProveedorMessageId == proveedorMessageId,
                    cancellationToken);
            _unitOfWork.Context.ChangeTracker.Clear();
            return captura;
        }

        private async Task ActualizarColaConScopeAsync(
            int id,
            EstadoMensajeWebhookWhatsApp estado,
            int intentos,
            DateTime? fechaFin,
            DateTime? proximo,
            string? error,
            int? idCaptura,
            CancellationToken cancellationToken)
        {
            using var _ = _tenantAccessor.BeginSystemScope("actualizar cola webhook WhatsApp");
            await ActualizarColaAsync(
                id, estado, intentos, fechaFin, proximo, error, idCaptura, cancellationToken);
            _unitOfWork.Context.ChangeTracker.Clear();
        }

        private async Task<bool> TomarParaProcesarAsync(int id, DateTime ahora, CancellationToken cancellationToken)
        {
            var ctx = _unitOfWork.Context;
            if (ctx.Database.IsRelational())
            {
                var actualizadas = await ctx.Set<MensajeWebhookWhatsApp>()
                    .Where(m => m.Id == id
                        && m.Estado == EstadoMensajeWebhookWhatsApp.Pendiente
                        && m.Intentos < _webhookMaxIntentos
                        && (m.ProximoIntento == null || m.ProximoIntento <= ahora))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(m => m.Estado, EstadoMensajeWebhookWhatsApp.Procesando)
                        .SetProperty(m => m.Intentos, m => m.Intentos + 1)
                        .SetProperty(m => m.FechaInicioProcesamiento, ahora)
                        .SetProperty(m => m.ProximoIntento, (DateTime?)null)
                        .SetProperty(m => m.Error, (string?)null), cancellationToken);
                _unitOfWork.Context.ChangeTracker.Clear();
                return actualizadas == 1;
            }

            var entidad = await ctx.Set<MensajeWebhookWhatsApp>()
                .FirstOrDefaultAsync(m => m.Id == id
                    && m.Estado == EstadoMensajeWebhookWhatsApp.Pendiente
                    && m.Intentos < _webhookMaxIntentos
                    && (m.ProximoIntento == null || m.ProximoIntento <= ahora), cancellationToken);
            if (entidad == null)
                return false;

            entidad.Estado = EstadoMensajeWebhookWhatsApp.Procesando;
            entidad.Intentos += 1;
            entidad.FechaInicioProcesamiento = ahora;
            entidad.ProximoIntento = null;
            entidad.Error = null;
            await ctx.SaveChangesAsync(cancellationToken);
            return true;
        }

        private async Task ActualizarColaAsync(
            int id,
            EstadoMensajeWebhookWhatsApp estado,
            int intentos,
            DateTime? fechaFin,
            DateTime? proximo,
            string? error,
            int? idCaptura,
            CancellationToken cancellationToken)
        {
            var errorSeguro = string.IsNullOrWhiteSpace(error)
                ? null
                : CapturaTextoHelper.Truncar(error, 1000);
            var ctx = _unitOfWork.Context;

            if (ctx.Database.IsRelational())
            {
                await ctx.Set<MensajeWebhookWhatsApp>()
                    .Where(m => m.Id == id)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(m => m.Estado, estado)
                        .SetProperty(m => m.Intentos, intentos)
                        .SetProperty(m => m.FechaFinProcesamiento, fechaFin)
                        .SetProperty(m => m.ProximoIntento, proximo)
                        .SetProperty(m => m.Error, errorSeguro)
                        .SetProperty(m => m.IdCapturaEntrante, idCaptura)
                        .SetProperty(m => m.FechaInicioProcesamiento, (DateTime?)null), cancellationToken);
                return;
            }

            var entidad = await ctx.Set<MensajeWebhookWhatsApp>()
                .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
            if (entidad == null)
                return;

            entidad.Estado = estado;
            entidad.Intentos = intentos;
            entidad.FechaFinProcesamiento = fechaFin;
            entidad.ProximoIntento = proximo;
            entidad.Error = errorSeguro;
            entidad.IdCapturaEntrante = idCaptura;
            if (estado != EstadoMensajeWebhookWhatsApp.Procesando)
                entidad.FechaInicioProcesamiento = null;
            await ctx.SaveChangesAsync(cancellationToken);
        }

        private int CalcularBackoff(int intentos)
        {
            var exponente = Math.Clamp(intentos - 1, 0, 5);
            var segundos = _webhookBackoffSegundos * Math.Pow(2, exponente);
            return (int)Math.Min(segundos, 3600);
        }

        private static bool EsColisionColaWebhook(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_MensajesWebhookWhatsApp", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private enum ResultadoMensaje
        {
            Procesado = 1,
            Duplicado = 2,
            Omitido = 3
        }

        private sealed record MensajeEntrante(
            string Id,
            string From,
            TipoMensajeCaptura Tipo,
            string? Texto,
            string? MediaId,
            string? MimeType);

        private static List<MensajeEntrante> ExtraerMensajes(string payloadJson)
        {
            var lista = new List<MensajeEntrante>();
            using var doc = JsonDocument.Parse(payloadJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("payload");

            if (!root.TryGetProperty("entry", out var entries))
                return lista;
            if (entries.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("entry");

            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object
                    || !entry.TryGetProperty("changes", out var changes)
                    || changes.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var change in changes.EnumerateArray())
                {
                    if (change.ValueKind != JsonValueKind.Object
                        || !change.TryGetProperty("value", out var value)
                        || value.ValueKind != JsonValueKind.Object
                        || !value.TryGetProperty("messages", out var messages)
                        || messages.ValueKind != JsonValueKind.Array)
                        continue;

                    foreach (var message in messages.EnumerateArray())
                    {
                        if (message.ValueKind != JsonValueKind.Object)
                            continue;
                        var id = LeerTexto(message, "id");
                        var from = LeerTexto(message, "from");
                        var tipo = LeerTexto(message, "type");
                        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(tipo))
                            continue;

                        TipoMensajeCaptura? tipoMensaje = tipo switch
                        {
                            "text" => TipoMensajeCaptura.Texto,
                            "audio" => TipoMensajeCaptura.Audio,
                            "image" => TipoMensajeCaptura.Imagen,
                            _ => null
                        };
                        if (!tipoMensaje.HasValue)
                            continue;

                        string? texto = null;
                        string? mediaId = null;
                        string? mime = null;

                        if (tipoMensaje == TipoMensajeCaptura.Texto)
                        {
                            if (message.TryGetProperty("text", out var textObj) && textObj.ValueKind == JsonValueKind.Object)
                                texto = LeerTexto(textObj, "body");
                        }
                        else if (tipoMensaje == TipoMensajeCaptura.Audio)
                        {
                            if (message.TryGetProperty("audio", out var audioObj) && audioObj.ValueKind == JsonValueKind.Object)
                            {
                                mediaId = LeerTexto(audioObj, "id");
                                mime = LeerTexto(audioObj, "mime_type");
                            }
                        }
                        else
                        {
                            if (message.TryGetProperty("image", out var imageObj) && imageObj.ValueKind == JsonValueKind.Object)
                            {
                                mediaId = LeerTexto(imageObj, "id");
                                mime = LeerTexto(imageObj, "mime_type");
                                texto = LeerTexto(imageObj, "caption");
                            }
                        }

                        lista.Add(new MensajeEntrante(id!, from!, tipoMensaje.Value, texto, mediaId, mime));
                    }
                }
            }

            return lista;
        }

        private async Task<ResultadoMensaje> ProcesarMensajeAsync(MensajeEntrante mensaje, CancellationToken cancellationToken)
        {
            var telefono = NormalizarTelefono(mensaje.From);
            if (telefono == null)
                return ResultadoMensaje.Omitido;

            var vinculos = await BuscarVinculosActivosPorTelefonoAsync(telefono);
            if (vinculos.Count == 0)
            {
                await ResponderAsync(telefono,
                    "No encontramos tu número vinculado a RindeCampo. Vinculalo desde la aplicación web y volvé a intentar.",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            if (vinculos.Count > 1)
            {
                _logger.LogWarning("Teléfono con más de un vínculo activo entre licencias; se rechaza el mensaje.");
                await ResponderAsync(telefono,
                    "Tu número tiene más de un vínculo activo. Desvinculalo desde la aplicación web y volvé a vincularlo.",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            var vinculo = vinculos[0];
            if (!vinculo.Activo || vinculo.Estado != EstadoVinculoWhatsApp.Verificado)
            {
                await ResponderAsync(telefono,
                    "Tu número está pendiente de verificación. Completá la vinculación con el código desde la aplicación web.",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            if (!vinculo.IdLicencia.HasValue)
                return ResultadoMensaje.Omitido;

            var idLicencia = vinculo.IdLicencia.Value;
            var idUsuario = vinculo.IdUsuario;
            const string userName = "whatsapp";
            using var scope = _tenantAccessor.BeginScope(new TenantScope(
                idLicencia,
                idCampania: null,
                idUsuario,
                userName,
                esSuperAdmin: false));

            var repoCapturas = _unitOfWork.Repository<CapturaEntrante>();
            var existente = await repoCapturas.Query()
                .FirstOrDefaultAsync(c => c.ProveedorMessageId == mensaje.Id, cancellationToken);
            if (existente != null)
            {
                // Un reintento sólo reprocesa capturas que quedaron en Error (p. ej.
                // fallo de IA/red o una ejecución anterior cancelada). Las capturas
                // procesadas/pendientes/confirmadas se consideran duplicadas.
                if (existente.Estado != EstadoCaptura.Error)
                    return ResultadoMensaje.Duplicado;

                _unitOfWork.Context.Remove(existente);
                await _unitOfWork.SaveAsync();
            }

            var licencia = await _unitOfWork.Repository<Licencia>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.Id == idLicencia, cancellationToken);
            if (licencia == null)
                return ResultadoMensaje.Omitido;

            if (!licencia.Activo)
            {
                await CrearCapturaErrorAsync(mensaje, idUsuario,
                    "La cuenta no está activa.", "Tu cuenta no está activa. Contactá al administrador.",
                    cancellationToken, previous: null);
                return ResultadoMensaje.Omitido;
            }

            var ahora = TimeHelper.GetArgentinaTime();
            var permiteWhatsApp = await PlanCapacidades.PermiteWhatsAppAsync(_unitOfWork, licencia);
            var permiteIA = await PlanCapacidades.PermiteIAAsync(_unitOfWork, licencia);
            var cupoWhatsApp = await PlanCapacidades.CupoWhatsAppMesAsync(_unitOfWork, licencia);
            var cupoIA = await PlanCapacidades.CupoIAMesAsync(_unitOfWork, licencia);
            var consumoWhatsApp = await _consumoServicio.ObtenerConsumoAsync("WhatsApp", ahora);
            var consumoIA = await _consumoServicio.ObtenerConsumoAsync("IA", ahora);
            var consumidoWhatsApp = consumoWhatsApp.Success ? consumoWhatsApp.Data.Cantidad : 0;
            var consumidoIA = consumoIA.Success ? consumoIA.Data.Cantidad : 0;

            var bloqueo = EvaluarBloqueo(
                permiteWhatsApp, permiteIA, cupoWhatsApp, cupoIA, consumidoWhatsApp, consumidoIA);
            if (bloqueo != null)
            {
                var respuesta = $"{bloqueo} Podés cargar la operación desde la web: {UrlCapturaWeb()}";
                await CrearCapturaErrorAsync(mensaje, idUsuario, bloqueo, respuesta, cancellationToken, previous: null);
                return ResultadoMensaje.Omitido;
            }

            var captura = new CapturaEntrante
            {
                IdUsuario = idUsuario,
                Canal = CanalCaptura.WhatsApp,
                ProveedorMessageId = mensaje.Id,
                TipoMensaje = mensaje.Tipo,
                Texto = CapturaTextoHelper.Truncar(mensaje.Texto, 4000),
                Estado = EstadoCaptura.Error,
                Error = "Procesando mensaje..."
            };

            try
            {
                await repoCapturas.AddAsync(captura);
                await _unitOfWork.SaveAsync();
            }
            catch (DbUpdateException ex) when (EsColisionMensaje(ex))
            {
                _unitOfWork.Context.ChangeTracker.Clear();
                return ResultadoMensaje.Duplicado;
            }

            var consumo = await _consumoServicio.RegistrarAsync("WhatsApp", 1, fecha: ahora);
            if (!consumo.Success)
            {
                await MarcarErrorAsync(captura, null, telefono,
                    "No se pudo registrar el consumo de WhatsApp.", "No se pudo procesar el mensaje.",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            string? texto = mensaje.Texto?.Trim();
            string? transcripcion = null;
            byte[]? imagen = null;
            string? imagenMime = mensaje.MimeType;
            long tokensEntrada = 0;
            long tokensSalida = 0;
            decimal costoEstimado = 0m;
            var consumoIARegistrado = false;
            var iaLlamada = false;
            long tokensEntradaRegistrados = 0;
            long tokensSalidaRegistrados = 0;
            decimal costoRegistrado = 0m;

            async Task<OperationResult> RegistrarConsumoIAAsync()
            {
                if (!iaLlamada
                    && tokensEntrada == 0
                    && tokensSalida == 0
                    && costoEstimado == 0m)
                {
                    return OperationResult.SuccessResult();
                }

                var deltaEntrada = tokensEntrada - tokensEntradaRegistrados;
                var deltaSalida = tokensSalida - tokensSalidaRegistrados;
                var deltaCosto = costoEstimado - costoRegistrado;
                var cantidad = consumoIARegistrado ? 0 : 1;
                if (consumoIARegistrado
                    && deltaEntrada == 0
                    && deltaSalida == 0
                    && deltaCosto == 0m)
                {
                    return OperationResult.SuccessResult();
                }

                var registro = await _consumoServicio.RegistrarAsync(
                    "IA", cantidad, deltaEntrada, deltaSalida, deltaCosto, ahora);
                if (!registro.Success)
                    return OperationResult.Failure(registro.ErrorMessage, registro.ErrorCode);
                consumoIARegistrado = true;
                tokensEntradaRegistrados += deltaEntrada;
                tokensSalidaRegistrados += deltaSalida;
                costoRegistrado += deltaCosto;
                return OperationResult.SuccessResult();
            }

            if (mensaje.Tipo == TipoMensajeCaptura.Audio)
            {
                if (string.IsNullOrWhiteSpace(mensaje.MediaId))
                {
                    await MarcarErrorAsync(captura, null, telefono,
                        "El audio no tiene identificador de archivo.",
                        $"No se pudo descargar el audio. Cargalo desde la web: {UrlCapturaWeb()}",
                        cancellationToken);
                    return ResultadoMensaje.Omitido;
                }

                var descarga = await _whatsAppClient.DescargarMediaAsync(mensaje.MediaId, esAudio: true, cancellationToken);
                if (!descarga.Success)
                {
                    await MarcarErrorAsync(captura, null, telefono,
                        "No se pudo descargar el audio.",
                        $"No se pudo descargar el audio. Cargalo desde la web: {UrlCapturaWeb()}",
                        cancellationToken);
                    return ResultadoMensaje.Omitido;
                }

                var transcripcionResultado = await _transcriptorAudio.TranscribirAsync(
                    descarga.Data.Contenido,
                    descarga.Data.ContentType,
                    cancellationToken);
                if (!transcripcionResultado.Success)
                {
                    if (transcripcionResultado.Data != null)
                    {
                        tokensEntrada += transcripcionResultado.Data.TokensEntrada;
                        tokensSalida += transcripcionResultado.Data.TokensSalida;
                        costoEstimado += transcripcionResultado.Data.CostoEstimadoUsd;
                        iaLlamada = true;
                        var registroFalloTranscripcion = await RegistrarConsumoIAAsync();
                        if (!registroFalloTranscripcion.Success)
                        {
                            await MarcarErrorAsync(captura, null, telefono,
                                "No se pudo registrar el consumo de IA.",
                                $"No se pudo procesar el mensaje. Cargalo desde la web: {UrlCapturaWeb()}",
                                cancellationToken);
                            return ResultadoMensaje.Omitido;
                        }
                    }
                    await MarcarErrorAsync(captura, null, telefono,
                        "No se pudo transcribir el audio.",
                        $"No se pudo transcribir el audio. Escribí el mensaje o cargalo desde la web: {UrlCapturaWeb()}",
                        cancellationToken);
                    return ResultadoMensaje.Omitido;
                }

                transcripcion = CapturaTextoHelper.Truncar(transcripcionResultado.Data.Texto, 4000);
                texto = transcripcion;
                tokensEntrada += transcripcionResultado.Data.TokensEntrada;
                tokensSalida += transcripcionResultado.Data.TokensSalida;
                costoEstimado += transcripcionResultado.Data.CostoEstimadoUsd;
                iaLlamada = true;
                captura.Transcripcion = transcripcion;

                // El consumo de la transcripción se persiste de inmediato para
                // que una falla posterior (catálogos, extracción, excepción) no
                // pierda el uso ya facturado por el proveedor.
                var registroTranscripcion = await RegistrarConsumoIAAsync();
                if (!registroTranscripcion.Success)
                {
                    await MarcarErrorAsync(captura, null, telefono,
                        "No se pudo registrar el consumo de IA.",
                        $"No se pudo procesar el mensaje. Cargalo desde la web: {UrlCapturaWeb()}",
                        cancellationToken);
                    return ResultadoMensaje.Omitido;
                }
            }
            else if (mensaje.Tipo == TipoMensajeCaptura.Imagen)
            {
                if (string.IsNullOrWhiteSpace(mensaje.MediaId))
                {
                    await MarcarErrorAsync(captura, null, telefono,
                        "La imagen no tiene identificador de archivo.",
                        $"No se pudo descargar la imagen. Cargala desde la web: {UrlCapturaWeb()}",
                        cancellationToken);
                    return ResultadoMensaje.Omitido;
                }

                var descarga = await _whatsAppClient.DescargarMediaAsync(mensaje.MediaId, esAudio: false, cancellationToken);
                if (!descarga.Success)
                {
                    await MarcarErrorAsync(captura, null, telefono,
                        "No se pudo descargar la imagen.",
                        $"No se pudo descargar la imagen. Cargala desde la web: {UrlCapturaWeb()}",
                        cancellationToken);
                    return ResultadoMensaje.Omitido;
                }

                imagen = descarga.Data.Contenido;
                imagenMime = descarga.Data.ContentType;
                captura.Texto = CapturaTextoHelper.Truncar(texto, 4000);
            }

            if (string.IsNullOrWhiteSpace(texto) && imagen == null)
            {
                await RegistrarConsumoIAAsync();
                await MarcarErrorAsync(captura, null, telefono,
                    "El mensaje está vacío.",
                    $"No recibimos contenido para interpretar. Escribí la labor o cargala desde la web: {UrlCapturaWeb()}",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            CapturaEntrante? anterior = null;
            BorradorCapturaDto? borradorAnterior = null;
            var turnos = 1;
            if (texto != null)
            {
                var desde = ahora.AddMinutes(-30);
                var recientes = await repoCapturas.Query()
                    .Where(c => c.IdUsuario == idUsuario
                             && c.Id != captura.Id
                             && c.Estado == EstadoCaptura.Error
                             && c.RegistrationDate >= desde)
                    .OrderByDescending(c => c.Id)
                    .Take(5)
                    .ToListAsync(cancellationToken);

                foreach (var candidata in recientes)
                {
                    var draft = CapturaBorradorJson.Deserializar(candidata.BorradorJson);
                    if (draft != null
                        && !string.IsNullOrWhiteSpace(draft.PreguntaAclaracion)
                        && draft.TurnosAclaracion > 0
                        && draft.TurnosAclaracion < MaxTurnosAclaracion)
                    {
                        anterior = candidata;
                        borradorAnterior = draft;
                        break;
                    }
                }
            }

            if (anterior != null && borradorAnterior != null)
            {
                turnos = borradorAnterior.TurnosAclaracion + 1;
                var textoPrevio = !string.IsNullOrWhiteSpace(anterior.Texto)
                    ? anterior.Texto
                    : anterior.Transcripcion;
                var combinado = $"{textoPrevio} {texto}".Trim();
                texto = CapturaTextoHelper.Truncar(combinado, 4000);
                captura.Texto = texto;
            }

            var snapshotResultado = await CapturaCatalogoHelper.CargarAsync(_unitOfWork, null, cancellationToken);
            if (!snapshotResultado.Success || snapshotResultado.Data.Campania == null)
            {
                await RegistrarConsumoIAAsync();
                await MarcarErrorAsync(captura, anterior, telefono,
                    "No hay una campaña activa para cargar la operación.",
                    $"No hay una campaña activa. Cargá la operación desde la web: {UrlCapturaWeb()}",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            var snapshot = snapshotResultado.Data;
            var request = new ExtraccionLaborRequest
            {
                Texto = texto,
                Imagen = imagen,
                ImagenContentType = imagenMime,
                FechaReferencia = ahora,
                Catalogos = snapshot.AExtraccionCatalogos()
            };

            var extraccion = await _extractorLabor.ExtraerAsync(request, cancellationToken);
            if (extraccion.Success || extraccion.Data != null)
                iaLlamada = true;
            if (extraccion.Data != null)
            {
                tokensEntrada += extraccion.Data.TokensEntrada;
                tokensSalida += extraccion.Data.TokensSalida;
                costoEstimado += extraccion.Data.CostoEstimadoUsd;
            }

            if (!extraccion.Success || extraccion.Data == null)
            {
                await RegistrarConsumoIAAsync();
                await MarcarErrorAsync(captura, anterior, telefono,
                    "No se pudo interpretar el mensaje.",
                    $"No se pudo interpretar el mensaje. Cargalo desde la web: {UrlCapturaWeb()}",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            var consumoIARegistradoResult = await RegistrarConsumoIAAsync();
            if (!consumoIARegistradoResult.Success)
            {
                await MarcarErrorAsync(captura, anterior, telefono,
                    "No se pudo registrar el consumo de IA.",
                    $"No se pudo procesar el mensaje. Cargalo desde la web: {UrlCapturaWeb()}",
                    cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            var borrador = extraccion.Data.Borrador ?? new BorradorCapturaDto();
            if (string.IsNullOrWhiteSpace(borrador.Observacion) && !string.IsNullOrWhiteSpace(texto))
                borrador.Observacion = CapturaTextoHelper.Truncar(texto, 500);
            borrador.TurnosAclaracion = turnos;
            borrador.ConsumoRegistrado = true;

            var validacion = CapturaBorradorValidador.Validar(borrador, snapshot);
            borrador = validacion.Borrador;
            borrador.ConsumoRegistrado = true;
            borrador.TurnosAclaracion = turnos;
            captura.BorradorJson = CapturaBorradorJson.Serializar(borrador);
            captura.Transcripcion = transcripcion;

            if (anterior != null)
                anterior.Estado = EstadoCaptura.Cancelada;

            if (validacion.Valido)
            {
                captura.Estado = EstadoCaptura.PendienteConfirmacion;
                captura.FechaExpira = ahora.AddHours(_settings.ExpiracionCapturaHoras);
                captura.Error = null;
                await GuardarCapturaAsync(captura, anterior);
                await ResponderAsync(telefono,
                    $"{borrador.Resumen} Confirmá o cancelá esta captura desde la web: {UrlCapturaWeb()}",
                    cancellationToken);
                return ResultadoMensaje.Procesado;
            }

            var pregunta = validacion.Mensaje ?? "Necesito más datos para interpretar el mensaje.";
            if (turnos >= MaxTurnosAclaracion)
            {
                var mensajeFinal = $"No pude interpretar el mensaje después de varios intentos. Cargalo desde la web: {UrlCapturaWeb()}";
                captura.Estado = EstadoCaptura.Error;
                captura.Error = CapturaTextoHelper.Truncar(mensajeFinal, 1000);
                captura.FechaExpira = null;
                await GuardarCapturaAsync(captura, anterior);
                await ResponderAsync(telefono, mensajeFinal, cancellationToken);
                return ResultadoMensaje.Omitido;
            }

            var respuestaAclaracion = $"{pregunta} (o cargalo desde la web: {UrlCapturaWeb()})";
            captura.Estado = EstadoCaptura.Error;
            captura.Error = CapturaTextoHelper.Truncar(pregunta, 1000);
            captura.FechaExpira = null;
            await GuardarCapturaAsync(captura, anterior);
            await ResponderAsync(telefono, respuestaAclaracion, cancellationToken);
            return ResultadoMensaje.Omitido;
        }

        private static string? EvaluarBloqueo(
            bool permiteWhatsApp,
            bool permiteIA,
            int? cupoWhatsApp,
            int? cupoIA,
            int consumidoWhatsApp,
            int consumidoIA)
        {
            if (!permiteWhatsApp)
                return "Tu plan no incluye captura por WhatsApp.";
            if (cupoWhatsApp == 0 || (cupoWhatsApp.HasValue && consumidoWhatsApp >= cupoWhatsApp.Value))
                return "Alcanzaste el cupo mensual de WhatsApp de tu plan.";
            if (!permiteIA)
                return "Tu plan no incluye IA para interpretar mensajes.";
            if (cupoIA == 0 || (cupoIA.HasValue && consumidoIA >= cupoIA.Value))
                return "Alcanzaste el cupo mensual de IA de tu plan.";
            return null;
        }

        private async Task CrearCapturaErrorAsync(
            MensajeEntrante mensaje,
            int idUsuario,
            string error,
            string respuesta,
            CancellationToken cancellationToken,
            CapturaEntrante? previous)
        {
            var repo = _unitOfWork.Repository<CapturaEntrante>();
            var captura = new CapturaEntrante
            {
                IdUsuario = idUsuario,
                Canal = CanalCaptura.WhatsApp,
                ProveedorMessageId = mensaje.Id,
                TipoMensaje = mensaje.Tipo,
                Texto = CapturaTextoHelper.Truncar(mensaje.Texto, 4000),
                Estado = EstadoCaptura.Error,
                Error = CapturaTextoHelper.Truncar(error, 1000)
            };

            try
            {
                await repo.AddAsync(captura);
                if (previous != null)
                    previous.Estado = EstadoCaptura.Cancelada;
                await _unitOfWork.SaveAsync();
            }
            catch (DbUpdateException ex) when (EsColisionMensaje(ex))
            {
                _unitOfWork.Context.ChangeTracker.Clear();
            }

            await ResponderAsync(NormalizarTelefono(mensaje.From) ?? mensaje.From, respuesta, cancellationToken);
        }

        private async Task MarcarErrorAsync(
            CapturaEntrante captura,
            CapturaEntrante? previous,
            string telefonoNormalizado,
            string error,
            string respuesta,
            CancellationToken cancellationToken)
        {
            captura.Estado = EstadoCaptura.Error;
            captura.Error = CapturaTextoHelper.Truncar(error, 1000);
            captura.FechaExpira = null;
            await GuardarCapturaAsync(captura, previous);
            await ResponderAsync(telefonoNormalizado, respuesta, cancellationToken);
        }

        /// <summary>
        /// Guarda una captura que pudo quedar detached tras las transacciones
        /// de consumo (EfTransactionHelper limpia el change tracker).
        /// </summary>
        private async Task GuardarCapturaAsync(CapturaEntrante captura, CapturaEntrante? previous = null)
        {
            var repo = _unitOfWork.Repository<CapturaEntrante>();
            var actual = await repo.Query().FirstOrDefaultAsync(c => c.Id == captura.Id);
            if (actual != null && !ReferenceEquals(actual, captura))
            {
                actual.Texto = captura.Texto;
                actual.Transcripcion = captura.Transcripcion;
                actual.BorradorJson = captura.BorradorJson;
                actual.Estado = captura.Estado;
                actual.FechaExpira = captura.FechaExpira;
                actual.Error = captura.Error;
                actual.IdOperacionResultado = captura.IdOperacionResultado;
            }

            if (previous != null)
            {
                var previa = await repo.Query().FirstOrDefaultAsync(c => c.Id == previous.Id);
                if (previa != null)
                    previa.Estado = EstadoCaptura.Cancelada;
            }

            await _unitOfWork.SaveAsync();
        }

        private async Task ResponderAsync(string telefonoNormalizado, string mensaje, CancellationToken cancellationToken)
        {
            try
            {
                var envio = await _whatsAppClient.EnviarTextoAsync(
                    telefonoNormalizado, CapturaTextoHelper.Truncar(mensaje, 4000) ?? string.Empty, cancellationToken);
                if (!envio.Success)
                    _logger.LogWarning("No se pudo responder por WhatsApp ({Codigo}).", envio.ErrorCode);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error al responder por WhatsApp.");
            }
        }

        public async Task<OperationResult<CapturaEntranteDto>> ReintentarExtraccionAsync(int idCaptura)
        {
            if (!_userContext.IdLicencia.HasValue)
                return OperationResult<CapturaEntranteDto>.Failure("No hay una licencia activa.", "NO_LICENSE");

            try
            {
                var captura = await _unitOfWork.Repository<CapturaEntrante>().Query()
                    .FirstOrDefaultAsync(c => c.Id == idCaptura);
                if (captura == null)
                    return OperationResult<CapturaEntranteDto>.Failure("No se encontró la captura.", "NOT_FOUND");

                if (captura.Estado == EstadoCaptura.Confirmada)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "La captura ya fue confirmada.", "INVALID_STATE");
                if (captura.Estado == EstadoCaptura.Cancelada)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "La captura fue cancelada.", "INVALID_STATE");
                if (captura.Estado == EstadoCaptura.Expirada)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "La captura expiró.", "INVALID_STATE");
                if (captura.Estado != EstadoCaptura.Error)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "La captura no tiene un error para reintentar.", "INVALID_STATE");

                var textoOrigen = !string.IsNullOrWhiteSpace(captura.Transcripcion)
                    ? captura.Transcripcion
                    : captura.Texto;
                if (string.IsNullOrWhiteSpace(textoOrigen))
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "No hay texto ni transcripción para reintentar; editá el borrador o cargala manualmente.",
                        "VALIDATION_ERROR");

                // Reintentar extracción también respeta plan y cupo de IA.
                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == _userContext.IdLicencia.Value);
                if (licencia == null || !licencia.Activo)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "La licencia no está activa.", "PLAN_NOT_ALLOWED");
                if (!await PlanCapacidades.PermiteIAAsync(_unitOfWork, licencia))
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "Tu plan no incluye asistencia de IA.", "PLAN_NOT_ALLOWED");
                var cupoIA = await PlanCapacidades.CupoIAMesAsync(_unitOfWork, licencia);
                if (cupoIA.HasValue)
                {
                    var consumoIA = await _consumoServicio.ObtenerConsumoAsync("IA");
                    var usadoIA = consumoIA.Success ? consumoIA.Data.Cantidad : 0;
                    if (usadoIA >= cupoIA.Value)
                        return OperationResult<CapturaEntranteDto>.Failure(
                            "Cupo mensual de IA agotado.", "CUPO_AGOTADO");
                }

                var snapshotResultado = await CapturaCatalogoHelper.CargarAsync(_unitOfWork, _userContext.IdCampaña);
                if (!snapshotResultado.Success || snapshotResultado.Data.Campania == null)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        snapshotResultado.ErrorMessage, snapshotResultado.ErrorCode);

                var snapshot = snapshotResultado.Data;
                var extraccion = await _extractorLabor.ExtraerAsync(new ExtraccionLaborRequest
                {
                    Texto = textoOrigen,
                    FechaReferencia = TimeHelper.GetArgentinaTime(),
                    Catalogos = snapshot.AExtraccionCatalogos()
                });

                if (!extraccion.Success || extraccion.Data == null)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "No se pudo reintentar la extracción.", "EXTRACTION_ERROR");

                var consumo = await _consumoServicio.RegistrarAsync(
                    "IA", 1, extraccion.Data.TokensEntrada, extraccion.Data.TokensSalida,
                    extraccion.Data.CostoEstimadoUsd);
                if (!consumo.Success)
                    return OperationResult<CapturaEntranteDto>.Failure(
                        "No se pudo registrar el consumo de IA.", "DATABASE_ERROR");

                var borrador = extraccion.Data.Borrador ?? new BorradorCapturaDto();
                if (string.IsNullOrWhiteSpace(borrador.Observacion))
                    borrador.Observacion = CapturaTextoHelper.Truncar(textoOrigen, 500);
                borrador.TurnosAclaracion = 0;
                borrador.ConsumoRegistrado = true;

                var validacion = CapturaBorradorValidador.Validar(borrador, snapshot);
                borrador = validacion.Borrador;
                borrador.ConsumoRegistrado = true;
                captura.BorradorJson = CapturaBorradorJson.Serializar(borrador);

                if (!validacion.Valido)
                {
                    captura.Estado = EstadoCaptura.Error;
                    captura.Error = CapturaTextoHelper.Truncar(
                        validacion.Mensaje ?? "Faltan datos para interpretar la captura.", 1000);
                    await GuardarCapturaAsync(captura);
                    return OperationResult<CapturaEntranteDto>.Failure(
                        validacion.Mensaje ?? "Faltan datos para interpretar la captura.", "VALIDATION_ERROR");
                }

                var ahora = TimeHelper.GetArgentinaTime();
                captura.Estado = EstadoCaptura.PendienteConfirmacion;
                captura.Error = null;
                captura.FechaExpira = ahora.AddHours(_settings.ExpiracionCapturaHoras);
                await GuardarCapturaAsync(captura);

                return OperationResult<CapturaEntranteDto>.SuccessResult(CapturaDtoMapper.ToDto(captura));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al reintentar la extracción de la captura {IdCaptura}.", idCaptura);
                return OperationResult<CapturaEntranteDto>.Failure(
                    "No se pudo reintentar la extracción.", "DATABASE_ERROR");
            }
        }

        private bool PermitirGeneracionCodigo(string telefonoNormalizado)
        {
            if (_memoryCache == null)
                return true;

            var clave = $"whatsapp_codigo:{_userContext.IdLicencia}:{_userContext.IdUsuario}:{telefonoNormalizado}";
            var cuenta = _memoryCache.TryGetValue(clave, out int actual) ? actual : 0;
            if (cuenta >= MaxCodigosPorVentana)
                return false;
            _memoryCache.Set(clave, cuenta + 1, VentanaCodigos);
            return true;
        }

        private string UrlCapturaWeb()
        {
            if (string.IsNullOrWhiteSpace(_publicBaseUrl))
                return "/Captura/Index";
            return _publicBaseUrl.TrimEnd('/') + "/Captura/Index";
        }

        private bool EsAdministrador()
            => _userContext.User.IdRol == Roles.Administrador || _userContext.User.IdRol == Roles.SuperAdmin;

        private static bool CodigoCoincide(string codigo, string hashGuardado)
        {
            var calculado = HashCodigo(codigo);
            var a = Encoding.UTF8.GetBytes(calculado);
            var b = Encoding.UTF8.GetBytes(hashGuardado.Trim().ToLowerInvariant());
            return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
        }

        private static string GenerarCodigo()
        {
            const string alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var chars = new char[8];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = alfabeto[RandomNumberGenerator.GetInt32(alfabeto.Length)];
            return new string(chars);
        }

        private static bool EsColisionTelefono(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_VinculosWhatsApp", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private static bool EsColisionMensaje(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_CapturasEntrantes", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private static string? LeerTexto(JsonElement element, string propiedad)
        {
            if (!element.TryGetProperty(propiedad, out var value))
                return null;
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
    }
}
