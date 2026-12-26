using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Suscripciones de Mercado Pago por licencia.
    ///
    /// Reglas de estado implementadas (conservadoras):
    /// - preapproval authorized: activa la licencia y asigna el plan local
    ///   (IdPlan/EsPlanGratuito=false) resuelto desde la suscripción/catálogo,
    ///   nunca desde el payload del cliente.
    /// - preapproval pending: no modifica la licencia.
    /// - preapproval paused: marca FechaPausa y mantiene el acceso.
    /// - preapproval cancelled/expired: mantiene el acceso hasta FechaFinPeriodo;
    ///   sólo marca la licencia inactiva si el período pagado ya venció. No se
    ///   degrada automáticamente a Plan Gratuito.
    /// - pago aprobado: actualiza período pagado, próximo pago y activa la
    ///   licencia/plan; limpia la gracia.
    /// - pago rechazado/pendiente/otro: fija/renueva GraciaHasta configurable
    ///   (MercadoPago:GraciaDias) sin desactivar la licencia automáticamente.
    /// </summary>
    public class SuscripcionMercadoPagoService : ServiceBase<SuscripcionMercadoPago>, ISuscripcionMercadoPagoService
    {
        public const string EstadoPendiente = "pending";
        public const string EstadoAutorizada = "authorized";
        public const string EstadoPausada = "paused";
        public const string EstadoCancelada = "cancelled";
        public const string EstadoExpirada = "expired";
        public const int DefaultGraciaDias = 5;
        public const string MensajeConfiguracionMercadoPago =
            "El cobro con Mercado Pago no está configurado. Contactá al administrador.";

        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IMercadoPagoSuscripcionClient _mercadoPagoClient;
        private readonly IConfiguration? _configuration;
        private readonly bool _useSandbox;
        private readonly int _graciaDias;
        private readonly IEmailService? _emailService;
        private readonly ISesionInvalidacionService? _sesionInvalidacion;

        public SuscripcionMercadoPagoService(
            IUnitOfWork unitOfWork,
            ILogger<SuscripcionMercadoPagoService> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            IMercadoPagoSuscripcionClient mercadoPagoClient,
            IConfiguration? configuration = null,
            IEmailService? emailService = null,
            ISesionInvalidacionService? sesionInvalidacion = null)
            : base(unitOfWork, logger, userContext)
        {
            _tenantAccessor = tenantAccessor;
            _mercadoPagoClient = mercadoPagoClient;
            _configuration = configuration;
            _emailService = emailService;
            _sesionInvalidacion = sesionInvalidacion;

            _useSandbox = bool.TryParse(configuration?["MercadoPago:UseSandbox"], out var useSandbox) && useSandbox;
            var gracia = DefaultGraciaDias;
            if (int.TryParse(configuration?["MercadoPago:GraciaDias"], out var configurada) && configurada >= 0)
                gracia = configurada;
            _graciaDias = gracia;
        }

        public async Task<OperationResult<CheckoutSuscripcionDto>> CrearCheckoutAsync(
            CrearCheckoutSuscripcionRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null)
                return OperationResult<CheckoutSuscripcionDto>.Failure(
                    "Los datos del plan son inválidos.", "VALIDATION_ERROR");

            try
            {
                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "No hay una licencia activa.", "NO_LICENSE");

                PlanLicencia? plan;
                if (request.IdPlan.HasValue)
                {
                    if (request.IdPlan.Value <= 0)
                        return OperationResult<CheckoutSuscripcionDto>.Failure(
                            "El plan indicado no es válido.", "VALIDATION_ERROR");

                    var idPlan = request.IdPlan.Value;
                    plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Id == idPlan, cancellationToken);
                }
                else if (!string.IsNullOrWhiteSpace(request.CodigoPlan))
                {
                    var codigo = request.CodigoPlan.Trim().ToLowerInvariant();
                    plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Codigo.ToLower() == codigo, cancellationToken);
                }
                else
                {
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "El plan indicado no es válido.", "VALIDATION_ERROR");
                }

                if (plan == null)
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "El plan no existe.", "NOT_FOUND");

                if (!plan.Activo)
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "El plan no está disponible.", "VALIDATION_ERROR");

                if (string.Equals(plan.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase)
                    || plan.PrecioMensual <= 0
                    || plan.PeriodicidadMeses <= 0)
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "El plan seleccionado no requiere una suscripción de pago.", "VALIDATION_ERROR");

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value, cancellationToken);
                if (licencia == null)
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "La licencia no existe.", "NOT_FOUND");

                if (!licencia.Activo)
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "La licencia no está activa.", "LICENCIA_INACTIVA");

                var existente = await _repository.Query()
                    .AsNoTracking()
                    .Where(s => s.IdLicencia == idLicencia.Value
                        && (s.Estado == EstadoAutorizada
                            || s.Estado == EstadoPendiente
                            || s.Estado == EstadoPausada))
                    .OrderByDescending(s => s.Id)
                    .FirstOrDefaultAsync(cancellationToken);
                if (existente != null)
                {
                    if (existente.Estado == EstadoAutorizada)
                        return OperationResult<CheckoutSuscripcionDto>.Failure(
                            "Ya tenés una suscripción activa. Cancelala o gestioná el cambio de plan antes de iniciar otra.",
                            "SUSCRIPCION_ACTIVA");
                    if (existente.Estado == EstadoPendiente)
                        return OperationResult<CheckoutSuscripcionDto>.Failure(
                            "Ya tenés una suscripción pendiente de pago. Completala o cancelala antes de iniciar otra.",
                            "SUSCRIPCION_ACTIVA");
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "Ya tenés una suscripción pausada. Reanudala o cancelala antes de iniciar otra.",
                        "SUSCRIPCION_ACTIVA");
                }

                var ahora = TimeHelper.GetArgentinaTime();
                var externalReference = $"licencia-{idLicencia.Value}-{Guid.NewGuid():N}";
                var solicitudMercadoPago = new MercadoPagoPreapprovalRequest
                {
                    Reason = $"Suscripción {plan.Nombre} - RindeCampo",
                    ExternalReference = externalReference,
                    BackUrl = ObtenerBackUrl(),
                    Status = EstadoPendiente,
                    Monto = plan.PrecioMensual,
                    Moneda = "ARS",
                    FrecuenciaMeses = plan.PeriodicidadMeses,
                    FechaInicio = ahora
                };

                MercadoPagoPreapprovalDto preapproval;
                try
                {
                    preapproval = await _mercadoPagoClient.CrearPreapprovalAsync(solicitudMercadoPago, cancellationToken);
                }
                catch (MercadoPagoException ex)
                {
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        MensajeErrorMercadoPago(ex), CodigoErrorMercadoPago(ex));
                }

                if (preapproval == null || string.IsNullOrWhiteSpace(preapproval.Id))
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "Mercado Pago no devolvió el identificador de la suscripción.", "MERCADO_PAGO_ERROR");

                var urlCheckout = ElegirUrlCheckout(preapproval);
                if (string.IsNullOrWhiteSpace(urlCheckout))
                    return OperationResult<CheckoutSuscripcionDto>.Failure(
                        "Mercado Pago no devolvió el enlace de pago de la suscripción.", "MERCADO_PAGO_ERROR");

                var suscripcion = new SuscripcionMercadoPago
                {
                    IdPlan = plan.Id,
                    PreapprovalId = preapproval.Id.Trim(),
                    PreapprovalPlanId = !string.IsNullOrWhiteSpace(preapproval.PreapprovalPlanId)
                        ? preapproval.PreapprovalPlanId.Trim()
                        : plan.MercadoPagoPreapprovalPlanId,
                    ExternalReference = !string.IsNullOrWhiteSpace(preapproval.ExternalReference)
                        ? preapproval.ExternalReference.Trim()
                        : externalReference,
                    Estado = NormalizarEstado(preapproval.Estado),
                    Monto = preapproval.Monto > 0 ? preapproval.Monto : plan.PrecioMensual,
                    Moneda = string.IsNullOrWhiteSpace(preapproval.Moneda) ? "ARS" : preapproval.Moneda.Trim().ToUpperInvariant(),
                    FrecuenciaMeses = preapproval.FrecuenciaMeses > 0 ? preapproval.FrecuenciaMeses : plan.PeriodicidadMeses,
                    FechaInicio = preapproval.FechaInicio ?? ahora,
                    FechaProximoPago = preapproval.FechaProximoPago,
                    PayerEmail = preapproval.PayerEmail,
                    Motivo = preapproval.StatusDetail,
                    RegistrationDate = ahora,
                    RegistrationUser = NombreUsuario()
                };

                await _repository.AddAsync(suscripcion);
                await _unitOfWork.SaveAsync();

                return OperationResult<CheckoutSuscripcionDto>.SuccessResult(new CheckoutSuscripcionDto
                {
                    IdSuscripcion = suscripcion.Id,
                    PreapprovalId = suscripcion.PreapprovalId,
                    ExternalReference = suscripcion.ExternalReference,
                    Estado = suscripcion.Estado,
                    IdPlan = suscripcion.IdPlan,
                    PlanCodigo = plan.Codigo,
                    PlanNombre = plan.Nombre,
                    Monto = suscripcion.Monto,
                    Moneda = suscripcion.Moneda,
                    FrecuenciaMeses = suscripcion.FrecuenciaMeses,
                    FechaInicio = suscripcion.FechaInicio,
                    InitPoint = preapproval.InitPoint,
                    SandboxInitPoint = preapproval.SandboxInitPoint,
                    UrlCheckout = urlCheckout
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear el checkout de Mercado Pago para la licencia {IdLicencia}",
                    _userContext.IdLicencia);
                return OperationResult<CheckoutSuscripcionDto>.Failure(
                    "No se pudo iniciar el pago de la suscripción.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<EstadoSuscripcionDto>> ObtenerEstadoAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult<EstadoSuscripcionDto>.Failure(
                        "No hay una licencia activa.", "NO_LICENSE");

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value, cancellationToken);
                if (licencia == null)
                    return OperationResult<EstadoSuscripcionDto>.Failure(
                        "La licencia no existe.", "NOT_FOUND");

                var planes = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .OrderBy(p => p.Orden)
                    .ThenBy(p => p.Nombre)
                    .ToListAsync(cancellationToken);

                PlanLicencia? planActual = null;
                if (licencia.IdPlan.HasValue)
                    planActual = planes.FirstOrDefault(p => p.Id == licencia.IdPlan.Value);
                if (planActual == null && licencia.EsPlanGratuito)
                    planActual = planes.FirstOrDefault(p =>
                        string.Equals(p.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase));

                var suscripcion = await _repository.Query()
                    .AsNoTracking()
                    .Where(s => s.IdLicencia == idLicencia.Value)
                    .OrderByDescending(s => s.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                var pago = await _unitOfWork.Repository<PagoSuscripcion>().Query()
                    .AsNoTracking()
                    .Where(p => p.IdLicencia == idLicencia.Value)
                    .OrderByDescending(p => p.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                PlanLicencia? planSuscripcion = null;
                if (suscripcion?.IdPlan != null)
                    planSuscripcion = planes.FirstOrDefault(p => p.Id == suscripcion.IdPlan.Value);

                return OperationResult<EstadoSuscripcionDto>.SuccessResult(new EstadoSuscripcionDto
                {
                    IdLicencia = idLicencia.Value,
                    LicenciaActiva = licencia.Activo,
                    EsPlanGratuito = licencia.EsPlanGratuito,
                    IdPlanActual = licencia.IdPlan ?? planActual?.Id,
                    PlanActualCodigo = planActual?.Codigo,
                    PlanActualNombre = planActual?.Nombre,
                    PrecioMensual = planActual?.PrecioMensual,
                    PeriodicidadMeses = planActual?.PeriodicidadMeses,
                    PlanesDisponibles = planes.Where(p => p.Activo).Select(MapearPlan).ToList(),
                    SuscripcionActual = suscripcion == null ? null : MapearSuscripcion(suscripcion, planSuscripcion),
                    UltimoPago = pago == null ? null : MapearPago(pago)
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el estado de suscripción de la licencia {IdLicencia}",
                    _userContext.IdLicencia);
                return OperationResult<EstadoSuscripcionDto>.Failure(
                    "No se pudo obtener el estado de la suscripción.", "DATABASE_ERROR");
            }
        }

        public Task<OperationResult<SuscripcionMercadoPagoDto>> CancelarAsync(
            int idSuscripcion,
            CancellationToken cancellationToken = default)
            => CambiarEstadoAsync(idSuscripcion, EstadoCancelada, cancellationToken);

        public Task<OperationResult<SuscripcionMercadoPagoDto>> PausarAsync(
            int idSuscripcion,
            CancellationToken cancellationToken = default)
            => CambiarEstadoAsync(idSuscripcion, EstadoPausada, cancellationToken);

        public async Task<OperationResult<List<SuscripcionMercadoPagoDto>>> ListarAsync(
            int? idLicencia,
            string? estado,
            string? texto,
            CancellationToken cancellationToken = default)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<List<SuscripcionMercadoPagoDto>>.Failure(
                    "Solo un SuperAdmin puede administrar suscripciones.", "FORBIDDEN");

            if (idLicencia.HasValue && idLicencia.Value <= 0)
                return OperationResult<List<SuscripcionMercadoPagoDto>>.Failure(
                    "La licencia indicada no es válida.", "VALIDATION_ERROR");

            try
            {
                using var scope = _tenantAccessor.BeginSystemScope("lista de suscripciones Mercado Pago");
                IQueryable<SuscripcionMercadoPago> query = _repository.Query().AsNoTracking();
                if (idLicencia.HasValue)
                    query = query.Where(s => s.IdLicencia == idLicencia.Value);

                if (!string.IsNullOrWhiteSpace(estado))
                {
                    var estadoNormalizado = estado.Trim().ToLowerInvariant();
                    query = query.Where(s => s.Estado == estadoNormalizado);
                }

                if (!string.IsNullOrWhiteSpace(texto))
                {
                    var textoNormalizado = texto.Trim().ToLowerInvariant();
                    query = query.Where(s =>
                        s.PreapprovalId.ToLower().Contains(textoNormalizado)
                        || s.ExternalReference.ToLower().Contains(textoNormalizado)
                        || (s.PayerEmail != null && s.PayerEmail.ToLower().Contains(textoNormalizado))
                        || (s.Motivo != null && s.Motivo.ToLower().Contains(textoNormalizado)));
                }

                var suscripciones = await query.OrderByDescending(s => s.Id).ToListAsync(cancellationToken);
                var planes = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);
                var planesPorId = planes.ToDictionary(p => p.Id);

                var resultado = suscripciones.Select(s =>
                {
                    planesPorId.TryGetValue(s.IdPlan ?? 0, out var plan);
                    return MapearSuscripcion(s, plan);
                }).ToList();

                return OperationResult<List<SuscripcionMercadoPagoDto>>.SuccessResult(resultado);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar suscripciones de Mercado Pago");
                return OperationResult<List<SuscripcionMercadoPagoDto>>.Failure(
                    "No se pudieron obtener las suscripciones.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<PagoSuscripcionDto>>> ListarPagosAsync(
            int? idLicencia,
            int? idSuscripcion,
            string? estado,
            string? texto,
            CancellationToken cancellationToken = default)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<List<PagoSuscripcionDto>>.Failure(
                    "Solo un SuperAdmin puede administrar pagos de suscripciones.", "FORBIDDEN");

            if (idLicencia.HasValue && idLicencia.Value <= 0)
                return OperationResult<List<PagoSuscripcionDto>>.Failure(
                    "La licencia indicada no es válida.", "VALIDATION_ERROR");

            if (idSuscripcion.HasValue && idSuscripcion.Value <= 0)
                return OperationResult<List<PagoSuscripcionDto>>.Failure(
                    "La suscripción indicada no es válida.", "VALIDATION_ERROR");

            try
            {
                using var scope = _tenantAccessor.BeginSystemScope("lista de pagos de suscripciones Mercado Pago");
                IQueryable<PagoSuscripcion> query = _unitOfWork.Repository<PagoSuscripcion>().Query().AsNoTracking();
                if (idLicencia.HasValue)
                    query = query.Where(p => p.IdLicencia == idLicencia.Value);
                if (idSuscripcion.HasValue)
                    query = query.Where(p => p.IdSuscripcion == idSuscripcion.Value);

                if (!string.IsNullOrWhiteSpace(estado))
                {
                    var estadoNormalizado = estado.Trim().ToLowerInvariant();
                    query = query.Where(p => p.Estado == estadoNormalizado);
                }

                if (!string.IsNullOrWhiteSpace(texto))
                {
                    var textoNormalizado = texto.Trim().ToLowerInvariant();
                    query = query.Where(p =>
                        p.MpPaymentId.ToLower().Contains(textoNormalizado)
                        || (p.PreapprovalId != null && p.PreapprovalId.ToLower().Contains(textoNormalizado))
                        || (p.ExternalReference != null && p.ExternalReference.ToLower().Contains(textoNormalizado))
                        || (p.Motivo != null && p.Motivo.ToLower().Contains(textoNormalizado)));
                }

                var pagos = await query.OrderByDescending(p => p.Id).ToListAsync(cancellationToken);
                return OperationResult<List<PagoSuscripcionDto>>.SuccessResult(
                    pagos.Select(MapearPago).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar pagos de suscripciones de Mercado Pago");
                return OperationResult<List<PagoSuscripcionDto>>.Failure(
                    "No se pudieron obtener los pagos.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ReconciliarSuscripcionDto>> ReconciliarAsync(
            ReconciliarSuscripcionRequest request,
            CancellationToken cancellationToken = default)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<ReconciliarSuscripcionDto>.Failure(
                    "Solo un SuperAdmin puede conciliar suscripciones.", "FORBIDDEN");

            if (request == null)
                return OperationResult<ReconciliarSuscripcionDto>.Failure(
                    "Los datos de conciliación son inválidos.", "VALIDATION_ERROR");

            var idSuscripcion = request.IdSuscripcion.HasValue && request.IdSuscripcion.Value > 0
                ? request.IdSuscripcion
                : null;
            var preapprovalId = string.IsNullOrWhiteSpace(request.PreapprovalId)
                ? null
                : request.PreapprovalId.Trim();
            var externalReference = string.IsNullOrWhiteSpace(request.ExternalReference)
                ? null
                : request.ExternalReference.Trim();
            var mpPaymentId = string.IsNullOrWhiteSpace(request.MpPaymentId)
                ? null
                : request.MpPaymentId.Trim();

            if (idSuscripcion == null && preapprovalId == null && externalReference == null && mpPaymentId == null)
                return OperationResult<ReconciliarSuscripcionDto>.Failure(
                    "Indicá una suscripción, preapproval, referencia externa o pago a conciliar.",
                    "VALIDATION_ERROR");

            try
            {
                using var scope = _tenantAccessor.BeginSystemScope("conciliación Mercado Pago");

                SuscripcionMercadoPago? suscripcion = null;
                if (idSuscripcion.HasValue)
                    suscripcion = await _repository.Query()
                        .FirstOrDefaultAsync(s => s.Id == idSuscripcion.Value, cancellationToken);
                if (suscripcion == null && preapprovalId != null)
                    suscripcion = await _repository.Query()
                        .FirstOrDefaultAsync(s => s.PreapprovalId == preapprovalId, cancellationToken);
                if (suscripcion == null && externalReference != null)
                    suscripcion = await _repository.Query()
                        .FirstOrDefaultAsync(s => s.ExternalReference == externalReference, cancellationToken);
                if (suscripcion == null && mpPaymentId != null)
                {
                    // La grilla envía el payment.id anidado; si el pago ya existe
                    // localmente permite resolver su suscripción aunque el request
                    // sólo traiga el ID de pago.
                    var pagoLocal = await _unitOfWork.Repository<PagoSuscripcion>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.MpPaymentId == mpPaymentId, cancellationToken);
                    if (pagoLocal != null)
                    {
                        if (pagoLocal.IdSuscripcion.HasValue)
                            suscripcion = await _repository.Query()
                                .FirstOrDefaultAsync(s => s.Id == pagoLocal.IdSuscripcion.Value, cancellationToken);
                        if (suscripcion == null && !string.IsNullOrWhiteSpace(pagoLocal.PreapprovalId))
                            suscripcion = await _repository.Query()
                                .FirstOrDefaultAsync(s => s.PreapprovalId == pagoLocal.PreapprovalId, cancellationToken);
                    }
                }

                MercadoPagoPreapprovalDto? preapproval = null;
                if (suscripcion != null)
                {
                    preapproval = await _mercadoPagoClient.ObtenerPreapprovalAsync(
                        suscripcion.PreapprovalId, cancellationToken);
                }
                else if (preapprovalId != null)
                {
                    preapproval = await _mercadoPagoClient.ObtenerPreapprovalAsync(
                        preapprovalId, cancellationToken);
                }
                else if (externalReference != null)
                {
                    var resultados = await _mercadoPagoClient.BuscarPreapprovalsAsync(
                        externalReference, null, cancellationToken);
                    preapproval = resultados.FirstOrDefault();
                    if (preapproval == null)
                        return OperationResult<ReconciliarSuscripcionDto>.Failure(
                            "No se encontró la suscripción en Mercado Pago.", "NOT_FOUND");
                }

                PagoSuscripcion? pagoResultado = null;
                var duplicado = false;
                if (preapproval != null)
                {
                    var aplicado = await AplicarPreapprovalAsync(preapproval, null, cancellationToken);
                    if (!aplicado.Success)
                        return OperationResult<ReconciliarSuscripcionDto>.Failure(
                            aplicado.ErrorMessage, aplicado.ErrorCode);
                    suscripcion = aplicado.Data;
                }

                if (mpPaymentId != null)
                {
                    var pagoDto = await ObtenerPagoConciliacionAsync(
                        mpPaymentId, suscripcion, cancellationToken);
                    var resultadoPago = await AplicarPagoAsync(pagoDto, esPagoGenerico: false, cancellationToken);
                    if (!resultadoPago.Success)
                        return OperationResult<ReconciliarSuscripcionDto>.Failure(
                            resultadoPago.ErrorMessage, resultadoPago.ErrorCode);

                    pagoResultado = resultadoPago.Data!.Pago;
                    suscripcion = resultadoPago.Data.Suscripcion;
                    duplicado = resultadoPago.Data.Duplicado;
                }

                if (suscripcion == null)
                    return OperationResult<ReconciliarSuscripcionDto>.Failure(
                        "No se encontró la suscripción a conciliar.", "NOT_FOUND");

                var planes = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);
                var plan = suscripcion.IdPlan.HasValue
                    ? planes.FirstOrDefault(p => p.Id == suscripcion.IdPlan.Value)
                    : null;

                await _unitOfWork.Repository<AuditoriaAdmin>().AddAsync(new AuditoriaAdmin
                {
                    IdLicenciaAfectada = suscripcion.IdLicencia ?? 0,
                    Accion = "Conciliación Mercado Pago",
                    Detalle = $"Preapproval: {suscripcion.PreapprovalId}; pago: {pagoResultado?.MpPaymentId ?? "-"}; duplicado: {(duplicado ? "sí" : "no")}",
                    Usuario = NombreUsuario(),
                    Fecha = TimeHelper.GetArgentinaTime()
                });
                await _unitOfWork.SaveAsync();

                return OperationResult<ReconciliarSuscripcionDto>.SuccessResult(new ReconciliarSuscripcionDto
                {
                    Suscripcion = MapearSuscripcion(suscripcion, plan),
                    Pago = pagoResultado == null ? null : MapearPago(pagoResultado),
                    Procesado = true,
                    Duplicado = duplicado
                });
            }
            catch (MercadoPagoException ex)
            {
                _logger.LogWarning(ex, "Mercado Pago rechazó una conciliación manual.");
                return OperationResult<ReconciliarSuscripcionDto>.Failure(
                    MensajeErrorMercadoPago(ex), CodigoErrorMercadoPago(ex));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al conciliar una suscripción de Mercado Pago");
                return OperationResult<ReconciliarSuscripcionDto>.Failure(
                    "No se pudo conciliar la suscripción.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<WebhookProcesamientoDto>> ProcesarWebhookAsync(
            ProcesarWebhookRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Tipo))
                return OperationResult<WebhookProcesamientoDto>.Failure(
                    "El evento de webhook es inválido.", "VALIDATION_ERROR");

            var tipo = request.Tipo.Trim();
            if (tipo.Length > 60)
                return OperationResult<WebhookProcesamientoDto>.Failure(
                    "El tipo de evento de webhook es inválido.", "VALIDATION_ERROR");

            var resourceId = string.IsNullOrWhiteSpace(request.ResourceId)
                ? null
                : request.ResourceId.Trim();
            var eventKey = CalcularEventKey(tipo, resourceId, request.Accion, request.EventId, request.Payload);

            try
            {
                using var scope = _tenantAccessor.BeginSystemScope("webhook Mercado Pago");
                var eventoRepo = _unitOfWork.Repository<EventoWebhookMercadoPago>();
                var evento = await eventoRepo.Query()
                    .FirstOrDefaultAsync(e => e.EventKey == eventKey, cancellationToken);

                if (evento != null && evento.Procesado)
                {
                    return OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto
                    {
                        EventKey = eventKey,
                        Procesado = true,
                        Duplicado = true
                    });
                }

                var ahora = TimeHelper.GetArgentinaTime();
                var usuario = NombreUsuario();
                if (evento == null)
                {
                    evento = new EventoWebhookMercadoPago
                    {
                        EventKey = eventKey,
                        Tipo = tipo,
                        ResourceId = Recortar(resourceId, 100),
                        Payload = request.Payload,
                        Procesado = false,
                        FechaRecepcion = ahora,
                        RegistrationDate = ahora,
                        RegistrationUser = usuario
                    };
                    await eventoRepo.AddAsync(evento);
                    await _unitOfWork.SaveAsync();
                }

                OperationResult<WebhookProcesamientoDto> resultado;
                try
                {
                    resultado = await ProcesarEventoAsync(tipo, resourceId, cancellationToken);
                }
                catch (MercadoPagoException ex)
                {
                    _logger.LogWarning(ex, "Mercado Pago rechazó la consulta del evento {Tipo}.", tipo);
                    resultado = OperationResult<WebhookProcesamientoDto>.Failure(
                        MensajeErrorMercadoPago(ex), CodigoErrorMercadoPago(ex));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error inesperado al procesar el evento de webhook {Tipo}.", tipo);
                    resultado = OperationResult<WebhookProcesamientoDto>.Failure(
                        "No se pudo procesar el evento de Mercado Pago.", "MERCADO_PAGO_ERROR");
                }

                evento.Tipo = tipo;
                evento.Error = resultado.Success ? null : Recortar(resultado.ErrorMessage, 500);
                evento.Procesado = resultado.Success;
                evento.FechaProcesamiento = resultado.Success ? TimeHelper.GetArgentinaTime() : null;
                evento.ModificationDate = TimeHelper.GetArgentinaTime();
                evento.ModificationUser = usuario;
                await _unitOfWork.SaveAsync();

                if (resultado.Success && resultado.Data != null)
                    resultado.Data.EventKey = eventKey;
                return resultado;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar o procesar el evento de webhook de Mercado Pago {Tipo}.", tipo);
                return OperationResult<WebhookProcesamientoDto>.Failure(
                    "No se pudo procesar el evento de Mercado Pago.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<SuscripcionMercadoPagoDto>> CambiarEstadoAsync(
            int idSuscripcion,
            string nuevoEstado,
            CancellationToken cancellationToken)
        {
            if (idSuscripcion <= 0)
                return OperationResult<SuscripcionMercadoPagoDto>.Failure(
                    "La suscripción indicada no es válida.", "VALIDATION_ERROR");

            try
            {
                // La licencia activa la aporta el query filter + IUserContext.
                var suscripcion = await _repository.Query()
                    .FirstOrDefaultAsync(s => s.Id == idSuscripcion, cancellationToken);
                if (suscripcion == null)
                    return OperationResult<SuscripcionMercadoPagoDto>.Failure(
                        "La suscripción no existe.", "NOT_FOUND");

                if (string.Equals(suscripcion.Estado, nuevoEstado, StringComparison.OrdinalIgnoreCase))
                {
                    var planActual = await CargarPlanAsync(suscripcion.IdPlan, cancellationToken);
                    return OperationResult<SuscripcionMercadoPagoDto>.SuccessResult(
                        MapearSuscripcion(suscripcion, planActual));
                }

                MercadoPagoPreapprovalDto actualizado;
                try
                {
                    actualizado = await _mercadoPagoClient.ActualizarPreapprovalAsync(
                        suscripcion.PreapprovalId,
                        new MercadoPagoPreapprovalUpdateRequest { Status = nuevoEstado },
                        cancellationToken);
                }
                catch (MercadoPagoException ex)
                {
                    return OperationResult<SuscripcionMercadoPagoDto>.Failure(
                        MensajeErrorMercadoPago(ex), CodigoErrorMercadoPago(ex));
                }

                if (actualizado == null)
                    return OperationResult<SuscripcionMercadoPagoDto>.Failure(
                        "Mercado Pago no devolvió la suscripción actualizada.", "MERCADO_PAGO_ERROR");
                if (string.IsNullOrWhiteSpace(actualizado.Id))
                    actualizado.Id = suscripcion.PreapprovalId;
                if (string.IsNullOrWhiteSpace(actualizado.Estado))
                    actualizado.Estado = nuevoEstado;

                OperationResult<SuscripcionMercadoPago> aplicado;
                using (var scope = _tenantAccessor.BeginSystemScope("actualización de suscripción Mercado Pago"))
                {
                    aplicado = await AplicarPreapprovalAsync(
                        actualizado, suscripcion.IdLicencia, cancellationToken);
                }

                if (!aplicado.Success)
                    return OperationResult<SuscripcionMercadoPagoDto>.Failure(
                        aplicado.ErrorMessage, aplicado.ErrorCode);

                var plan = await CargarPlanAsync(aplicado.Data.IdPlan, cancellationToken);
                return OperationResult<SuscripcionMercadoPagoDto>.SuccessResult(
                    MapearSuscripcion(aplicado.Data, plan));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cambiar el estado de la suscripción {IdSuscripcion} a {Estado}",
                    idSuscripcion, nuevoEstado);
                return OperationResult<SuscripcionMercadoPagoDto>.Failure(
                    "No se pudo actualizar la suscripción.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<WebhookProcesamientoDto>> ProcesarEventoAsync(
            string tipo,
            string? resourceId,
            CancellationToken cancellationToken)
        {
            switch (tipo.ToLowerInvariant())
            {
                case "subscription_preapproval":
                {
                    if (string.IsNullOrWhiteSpace(resourceId))
                        return OperationResult<WebhookProcesamientoDto>.Failure(
                            "El evento no incluye el identificador de la suscripción.", "VALIDATION_ERROR");

                    var preapproval = await _mercadoPagoClient.ObtenerPreapprovalAsync(
                        resourceId, cancellationToken);
                    var aplicado = await AplicarPreapprovalAsync(preapproval, null, cancellationToken);
                    if (!aplicado.Success)
                        return OperationResult<WebhookProcesamientoDto>.Failure(
                            aplicado.ErrorMessage, aplicado.ErrorCode);

                    return OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto
                    {
                        Procesado = true,
                        IdSuscripcion = aplicado.Data.Id,
                        EstadoSuscripcion = aplicado.Data.Estado
                    });
                }
                case "subscription_authorized_payment":
                {
                    if (string.IsNullOrWhiteSpace(resourceId))
                        return OperationResult<WebhookProcesamientoDto>.Failure(
                            "El evento no incluye el identificador del pago autorizado.", "VALIDATION_ERROR");

                    var pago = await _mercadoPagoClient.ObtenerPagoAutorizadoAsync(
                        resourceId, cancellationToken);
                    var resultado = await AplicarPagoAsync(pago, esPagoGenerico: false, cancellationToken);
                    if (!resultado.Success)
                        return OperationResult<WebhookProcesamientoDto>.Failure(
                            resultado.ErrorMessage, resultado.ErrorCode);

                    return OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto
                    {
                        Procesado = true,
                        Duplicado = resultado.Data.Duplicado,
                        IdSuscripcion = resultado.Data.Suscripcion!.Id,
                        EstadoSuscripcion = resultado.Data.Suscripcion.Estado
                    });
                }
                case "payment":
                {
                    if (string.IsNullOrWhiteSpace(resourceId))
                        return OperationResult<WebhookProcesamientoDto>.Failure(
                            "El evento no incluye el identificador del pago.", "VALIDATION_ERROR");

                    var pago = await _mercadoPagoClient.ObtenerPagoAsync(resourceId, cancellationToken);
                    var resultado = await AplicarPagoAsync(pago, esPagoGenerico: true, cancellationToken);
                    if (!resultado.Success)
                        return OperationResult<WebhookProcesamientoDto>.Failure(
                            resultado.ErrorMessage, resultado.ErrorCode);

                    return OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto
                    {
                        Procesado = true,
                        Duplicado = resultado.Data.Duplicado,
                        IdSuscripcion = resultado.Data.Suscripcion?.Id,
                        EstadoSuscripcion = resultado.Data.Suscripcion?.Estado
                    });
                }
                default:
                    return OperationResult<WebhookProcesamientoDto>.SuccessResult(new WebhookProcesamientoDto
                    {
                        Procesado = true
                    });
            }
        }

        private async Task<OperationResult<SuscripcionMercadoPago>> AplicarPreapprovalAsync(
            MercadoPagoPreapprovalDto dto,
            int? idLicenciaEsperada,
            CancellationToken cancellationToken)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Id))
                return OperationResult<SuscripcionMercadoPago>.Failure(
                    "La suscripción informada por Mercado Pago es inválida.", "VALIDATION_ERROR");

            var preapprovalId = dto.Id.Trim();
            var externalReference = string.IsNullOrWhiteSpace(dto.ExternalReference)
                ? null
                : dto.ExternalReference.Trim();

            var suscripcion = await _repository.Query()
                .FirstOrDefaultAsync(s => s.PreapprovalId == preapprovalId, cancellationToken);
            if (suscripcion == null && externalReference != null)
                suscripcion = await _repository.Query()
                    .FirstOrDefaultAsync(s => s.ExternalReference == externalReference, cancellationToken);

            var ahora = TimeHelper.GetArgentinaTime();
            var usuario = NombreUsuario();
            var esNueva = false;

            if (suscripcion == null)
            {
                var idLicencia = ExtraerIdLicencia(externalReference);
                if (!idLicencia.HasValue)
                    return OperationResult<SuscripcionMercadoPago>.Failure(
                        "La suscripción de Mercado Pago no está asociada a una licencia.", "NOT_FOUND");

                if (idLicenciaEsperada.HasValue && idLicenciaEsperada.Value != idLicencia.Value)
                    return OperationResult<SuscripcionMercadoPago>.Failure(
                        "La suscripción no existe.", "NOT_FOUND");

                var licenciaNueva = await _unitOfWork.Repository<Licencia>().Query()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value, cancellationToken);
                if (licenciaNueva == null)
                    return OperationResult<SuscripcionMercadoPago>.Failure(
                        "La licencia de la suscripción no existe.", "NOT_FOUND");

                var planNuevo = await BuscarPlanPorMontoAsync(dto, cancellationToken);
                suscripcion = new SuscripcionMercadoPago
                {
                    // Webhook/conciliación corren en system scope (write guard
                    // no completa IdLicencia): se asigna la licencia validada.
                    IdLicencia = licenciaNueva.Id,
                    IdPlan = planNuevo?.Id,
                    PreapprovalId = preapprovalId,
                    ExternalReference = externalReference!,
                    RegistrationDate = ahora,
                    RegistrationUser = usuario
                };
                esNueva = true;
            }

            if (!esNueva && idLicenciaEsperada.HasValue && suscripcion.IdLicencia != idLicenciaEsperada.Value)
                return OperationResult<SuscripcionMercadoPago>.Failure(
                    "La suscripción no existe.", "NOT_FOUND");

            var idLicenciaFinal = suscripcion.IdLicencia;
            if (!idLicenciaFinal.HasValue)
                return OperationResult<SuscripcionMercadoPago>.Failure(
                    "La suscripción no tiene una licencia asociada.", "NOT_FOUND");

            var licencia = await _unitOfWork.Repository<Licencia>().Query()
                .FirstOrDefaultAsync(l => l.Id == idLicenciaFinal.Value, cancellationToken);
            if (licencia == null)
                return OperationResult<SuscripcionMercadoPago>.Failure(
                    "La licencia de la suscripción no existe.", "NOT_FOUND");

            PlanLicencia? plan = null;
            if (suscripcion.IdPlan.HasValue)
                plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .FirstOrDefaultAsync(p => p.Id == suscripcion.IdPlan.Value, cancellationToken);
            if (plan == null)
                plan = await BuscarPlanPorMontoAsync(dto, cancellationToken);

            if (plan != null)
                suscripcion.IdPlan = plan.Id;

            var activoAntes = licencia.Activo;
            var esPruebaAntes = licencia.EsPrueba;
            var finPruebaAntes = licencia.FechaFinPrueba;

            ActualizarSuscripcionDesdePreapproval(suscripcion, dto, plan, ahora);
            await AplicarEstadoLicenciaAsync(licencia, suscripcion, plan, ahora, cancellationToken);
            suscripcion.ModificationDate = ahora;
            suscripcion.ModificationUser = usuario;

            if (esNueva)
                await _repository.AddAsync(suscripcion);
            await _unitOfWork.SaveAsync();

            if (_sesionInvalidacion != null
                && (licencia.Activo != activoAntes
                    || licencia.EsPrueba != esPruebaAntes
                    || licencia.FechaFinPrueba != finPruebaAntes))
            {
                await _sesionInvalidacion.InvalidarLicenciaAsync(licencia.Id);
            }

            return OperationResult<SuscripcionMercadoPago>.SuccessResult(suscripcion);
        }

        private async Task<OperationResult<AplicacionPago>> AplicarPagoAsync(
            MercadoPagoPagoDto pago,
            bool esPagoGenerico,
            CancellationToken cancellationToken)
        {
            if (pago == null || string.IsNullOrWhiteSpace(pago.Id))
                return OperationResult<AplicacionPago>.Failure(
                    "El pago informado por Mercado Pago es inválido.", "VALIDATION_ERROR");

            var mpPaymentId = pago.Id.Trim();
            SuscripcionMercadoPago? suscripcion = null;
            if (!string.IsNullOrWhiteSpace(pago.PreapprovalId))
                suscripcion = await _repository.Query()
                    .FirstOrDefaultAsync(s => s.PreapprovalId == pago.PreapprovalId.Trim(), cancellationToken);
            if (suscripcion == null && !string.IsNullOrWhiteSpace(pago.ExternalReference))
                suscripcion = await _repository.Query()
                    .FirstOrDefaultAsync(s => s.ExternalReference == pago.ExternalReference.Trim(), cancellationToken);

            if (suscripcion == null)
            {
                if (esPagoGenerico)
                    return OperationResult<AplicacionPago>.SuccessResult(new AplicacionPago { Ignorado = true });
                return OperationResult<AplicacionPago>.Failure(
                    "No se encontró la suscripción asociada al pago.", "NOT_FOUND");
            }

            var licencia = await _unitOfWork.Repository<Licencia>().Query()
                .FirstOrDefaultAsync(l => l.Id == suscripcion.IdLicencia, cancellationToken);
            if (licencia == null)
                return OperationResult<AplicacionPago>.Failure(
                    "La licencia de la suscripción no existe.", "NOT_FOUND");

            var activoAntes = licencia.Activo;
            var esPruebaAntes = licencia.EsPrueba;
            var finPruebaAntes = licencia.FechaFinPrueba;

            PlanLicencia? plan = null;
            if (suscripcion.IdPlan.HasValue)
                plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .FirstOrDefaultAsync(p => p.Id == suscripcion.IdPlan.Value, cancellationToken);

            var pagoRepo = _unitOfWork.Repository<PagoSuscripcion>();
            var existente = await pagoRepo.Query()
                .FirstOrDefaultAsync(p => p.MpPaymentId == mpPaymentId, cancellationToken);
            if (existente != null && existente.IdLicencia != suscripcion.IdLicencia)
                return OperationResult<AplicacionPago>.Failure(
                    "El pago ya está asociado a otra licencia.", "VALIDATION_ERROR");

            var ahora = TimeHelper.GetArgentinaTime();
            var usuario = NombreUsuario();
            var esDuplicado = existente != null;
            var estadoAnterior = existente?.Estado;
            var pagoEntidad = existente ?? new PagoSuscripcion
            {
                IdLicencia = suscripcion.IdLicencia,
                MpPaymentId = mpPaymentId,
                RegistrationDate = ahora,
                RegistrationUser = usuario
            };

            var estado = NormalizarEstado(pago.Estado);
            var importe = pago.Importe > 0 ? pago.Importe : (existente?.Importe ?? suscripcion.Monto);
            var fechaPago = pago.FechaPago ?? existente?.FechaPago ?? ahora;
            var periodoDesde = pago.PeriodoDesde ?? existente?.PeriodoDesde ?? fechaPago;
            var frecuencia = suscripcion.FrecuenciaMeses > 0 ? suscripcion.FrecuenciaMeses : 1;
            var periodoHasta = pago.PeriodoHasta ?? existente?.PeriodoHasta ?? periodoDesde.AddMonths(frecuencia);
            var neto = pago.Neto ?? existente?.Neto;
            var comision = pago.Comision ?? existente?.Comision
                ?? (neto.HasValue && importe >= neto.Value ? importe - neto.Value : null);

            pagoEntidad.IdSuscripcion = suscripcion.Id;
            pagoEntidad.PreapprovalId = !string.IsNullOrWhiteSpace(pago.PreapprovalId)
                ? pago.PreapprovalId.Trim()
                : suscripcion.PreapprovalId;
            pagoEntidad.ExternalReference = !string.IsNullOrWhiteSpace(pago.ExternalReference)
                ? pago.ExternalReference.Trim()
                : suscripcion.ExternalReference;
            pagoEntidad.Estado = estado;
            pagoEntidad.Importe = importe;
            pagoEntidad.Neto = neto;
            pagoEntidad.Comision = comision;
            pagoEntidad.Moneda = string.IsNullOrWhiteSpace(pago.Moneda)
                ? "ARS"
                : pago.Moneda.Trim().ToUpperInvariant();
            pagoEntidad.FechaPago = fechaPago;
            pagoEntidad.FechaAcreditacion = pago.FechaAcreditacion ?? existente?.FechaAcreditacion;
            pagoEntidad.PeriodoDesde = periodoDesde;
            pagoEntidad.PeriodoHasta = periodoHasta;
            pagoEntidad.Motivo = !string.IsNullOrWhiteSpace(pago.Motivo)
                ? pago.Motivo.Trim()
                : existente?.Motivo;
            pagoEntidad.ModificationDate = ahora;
            pagoEntidad.ModificationUser = usuario;

            if (existente == null)
                await pagoRepo.AddAsync(pagoEntidad);

            string? mensajeAviso = null;
            string? asuntoAviso = null;
            var notificar = estadoAnterior == null
                || !string.Equals(estadoAnterior, estado, StringComparison.OrdinalIgnoreCase);
            if (estado == "approved")
            {
                // Aplicar el período de forma monotónica: un pago aprobado
                // anterior o igual al período vigente (p. ej. webhooks fuera de
                // orden con otro MpPaymentId) se registra pero no retrocede el
                // período, no reactiva una licencia suspendida, no cambia el plan
                // y no limpia una gracia posterior.
                var extiendePeriodo = !suscripcion.FechaFinPeriodo.HasValue
                    || periodoHasta > suscripcion.FechaFinPeriodo.Value;
                if (notificar && extiendePeriodo)
                {
                    suscripcion.FechaFinPeriodo = periodoHasta;
                    suscripcion.FechaProximoPago = pago.ProximoPago ?? periodoHasta;
                    suscripcion.GraciaHasta = null;
                    if (suscripcion.Estado == EstadoPendiente)
                        suscripcion.Estado = EstadoAutorizada;
                    if (plan != null)
                    {
                        licencia.IdPlan = plan.Id;
                        licencia.EsPlanGratuito = false;
                    }
                    licencia.Activo = true;
                    licencia.EsPrueba = false;
                    licencia.FechaFinPrueba = null;
                    licencia.ModificationDate = ahora;
                    licencia.ModificationUser = usuario;
                    suscripcion.ModificationDate = ahora;
                    suscripcion.ModificationUser = usuario;
                }
            }
            else
            {
                // No recalcular GraciaHasta en reintentos del mismo pago con igual
                // estado (distinto EventKey): evita extender la gracia o pisar una
                // gracia limpiada por un pago aprobado posterior.
                if (notificar)
                {
                    // Si el rechazo/pendiente llega durante un período ya pagado, la
                    // gracia corre desde el fin de ese período (no desde hoy) para no
                    // suspender al vencer el período sin dar la gracia configurada.
                    var baseGracia = suscripcion.FechaFinPeriodo.HasValue && suscripcion.FechaFinPeriodo.Value > ahora
                        ? suscripcion.FechaFinPeriodo.Value
                        : ahora;
                    suscripcion.GraciaHasta = baseGracia.AddDays(_graciaDias);
                    suscripcion.ModificationDate = ahora;
                    suscripcion.ModificationUser = usuario;

                    if (suscripcion.IdLicencia.HasValue)
                    {
                        var esRechazado = estado == "rejected";
                        mensajeAviso = esRechazado
                            ? $"El pago de tu suscripción fue rechazado. Podés regularizarlo hasta el {suscripcion.GraciaHasta.Value:dd/MM/yyyy} antes de que se suspenda el acceso."
                            : $"El pago de tu suscripción quedó pendiente. Tenés tiempo hasta el {suscripcion.GraciaHasta.Value:dd/MM/yyyy} antes de que se suspenda el acceso.";
                        asuntoAviso = esRechazado ? "Pago rechazado - RindeCampo" : "Pago pendiente - RindeCampo";
                        await SuscripcionAvisos.CrearNotificacionesAsync(
                            _unitOfWork, suscripcion.IdLicencia.Value, mensajeAviso, ahora, cancellationToken);
                        await _unitOfWork.Repository<AuditoriaAdmin>().AddAsync(new AuditoriaAdmin
                        {
                            IdLicenciaAfectada = suscripcion.IdLicencia.Value,
                            Accion = esRechazado ? "Pago rechazado" : "Pago pendiente",
                            Detalle = $"Pago {mpPaymentId} en estado {estado}; gracia hasta {suscripcion.GraciaHasta.Value:yyyy-MM-dd}.",
                            Usuario = usuario,
                            Fecha = ahora
                        });
                    }
                }
            }

            await _unitOfWork.SaveAsync();

            if (_sesionInvalidacion != null
                && (licencia.Activo != activoAntes
                    || licencia.EsPrueba != esPruebaAntes
                    || licencia.FechaFinPrueba != finPruebaAntes))
            {
                await _sesionInvalidacion.InvalidarLicenciaAsync(licencia.Id);
            }

            if (mensajeAviso != null && asuntoAviso != null && suscripcion.IdLicencia.HasValue)
            {
                await SuscripcionAvisos.EnviarEmailsAsync(
                    _emailService,
                    _unitOfWork,
                    _logger,
                    suscripcion.IdLicencia.Value,
                    asuntoAviso,
                    mensajeAviso,
                    cancellationToken);
            }

            return OperationResult<AplicacionPago>.SuccessResult(new AplicacionPago
            {
                Suscripcion = suscripcion,
                Pago = pagoEntidad,
                Duplicado = esDuplicado
            });
        }

        private static void ActualizarSuscripcionDesdePreapproval(
            SuscripcionMercadoPago suscripcion,
            MercadoPagoPreapprovalDto dto,
            PlanLicencia? plan,
            DateTime ahora)
        {
            suscripcion.PreapprovalId = dto.Id.Trim();
            if (!string.IsNullOrWhiteSpace(dto.PreapprovalPlanId))
                suscripcion.PreapprovalPlanId = dto.PreapprovalPlanId.Trim();
            else if (string.IsNullOrWhiteSpace(suscripcion.PreapprovalPlanId)
                && plan != null
                && !string.IsNullOrWhiteSpace(plan.MercadoPagoPreapprovalPlanId))
                suscripcion.PreapprovalPlanId = plan.MercadoPagoPreapprovalPlanId;

            if (!string.IsNullOrWhiteSpace(dto.ExternalReference))
                suscripcion.ExternalReference = dto.ExternalReference.Trim();

            var estadoAnterior = NormalizarEstado(suscripcion.Estado);
            var teniaPeriodoAutorizado = suscripcion.FechaFinPeriodo.HasValue
                || estadoAnterior == EstadoAutorizada
                || estadoAnterior == EstadoPausada;
            suscripcion.Estado = NormalizarEstado(dto.Estado);
            if (dto.Monto > 0)
                suscripcion.Monto = dto.Monto;
            else if (suscripcion.Monto <= 0 && plan != null)
                suscripcion.Monto = plan.PrecioMensual;

            if (!string.IsNullOrWhiteSpace(dto.Moneda))
                suscripcion.Moneda = dto.Moneda.Trim().ToUpperInvariant();
            else if (string.IsNullOrWhiteSpace(suscripcion.Moneda))
                suscripcion.Moneda = "ARS";

            if (dto.FrecuenciaMeses > 0)
                suscripcion.FrecuenciaMeses = dto.FrecuenciaMeses;
            else if (suscripcion.FrecuenciaMeses <= 0)
                suscripcion.FrecuenciaMeses = plan?.PeriodicidadMeses ?? 1;

            suscripcion.FechaInicio = dto.FechaInicio ?? suscripcion.FechaInicio ?? ahora;
            if (dto.FechaProximoPago.HasValue)
                suscripcion.FechaProximoPago = dto.FechaProximoPago;
            // Respaldo de fin de período sólo con evidencia de período autorizado
            // o pagado (preapproval authorized/paused o período previo). Una
            // pending nunca pagada que se cancela/expira no obtiene período gratis.
            if (!suscripcion.FechaFinPeriodo.HasValue
                && (suscripcion.Estado == EstadoAutorizada
                    || suscripcion.Estado == EstadoPausada
                    || teniaPeriodoAutorizado))
            {
                suscripcion.FechaFinPeriodo = suscripcion.FechaProximoPago
                    ?? (suscripcion.FechaInicio ?? ahora).AddMonths(Math.Max(1, suscripcion.FrecuenciaMeses));
            }
            if (!string.IsNullOrWhiteSpace(dto.PayerEmail))
                suscripcion.PayerEmail = dto.PayerEmail.Trim();
            if (!string.IsNullOrWhiteSpace(dto.StatusDetail))
                suscripcion.Motivo = dto.StatusDetail.Trim();

            switch (suscripcion.Estado)
            {
                case EstadoAutorizada:
                    suscripcion.FechaPausa = null;
                    suscripcion.FechaCancelacion = null;
                    suscripcion.GraciaHasta = null;
                    break;
                case EstadoPausada:
                    suscripcion.FechaPausa ??= ahora;
                    break;
                case EstadoCancelada:
                    suscripcion.FechaCancelacion ??= ahora;
                    break;
            }
        }

        private async Task AplicarEstadoLicenciaAsync(
            Licencia licencia,
            SuscripcionMercadoPago suscripcion,
            PlanLicencia? plan,
            DateTime ahora,
            CancellationToken cancellationToken)
        {
            switch (suscripcion.Estado)
            {
                case EstadoAutorizada:
                    if (plan != null)
                    {
                        licencia.IdPlan = plan.Id;
                        licencia.EsPlanGratuito = false;
                    }
                    licencia.Activo = true;
                    licencia.EsPrueba = false;
                    licencia.FechaFinPrueba = null;
                    licencia.ModificationDate = ahora;
                    licencia.ModificationUser = NombreUsuario();
                    break;

                case EstadoCancelada:
                case EstadoExpirada:
                    // Conservador: se mantiene el acceso hasta el fin del período
                    // pagado. Si nunca hubo período (p. ej. pending cancelada) o
                    // venció, se suspende salvo que otra suscripción de la licencia
                    // siga otorgando acceso o la prueba siga vigente.
                    var vencida = !suscripcion.FechaFinPeriodo.HasValue
                        || suscripcion.FechaFinPeriodo.Value <= ahora;
                    var enPrueba = licencia.EsPrueba
                        && licencia.FechaFinPrueba.HasValue
                        && licencia.FechaFinPrueba.Value > ahora;
                    if (vencida
                        && !enPrueba
                        && !licencia.EsPlanGratuito
                        && !await OtraSuscripcionPuedeOtorgarAccesoAsync(
                            suscripcion.IdLicencia!.Value, suscripcion.Id, ahora, cancellationToken))
                    {
                        licencia.Activo = false;
                        licencia.ModificationDate = ahora;
                        licencia.ModificationUser = NombreUsuario();
                    }
                    break;
            }
        }

        private async Task<bool> OtraSuscripcionPuedeOtorgarAccesoAsync(
            int idLicencia,
            int idSuscripcionActual,
            DateTime ahora,
            CancellationToken cancellationToken)
        {
            var otras = await _repository.Query()
                .AsNoTracking()
                .Where(s => s.IdLicencia == idLicencia && s.Id != idSuscripcionActual)
                .ToListAsync(cancellationToken);

            foreach (var otra in otras)
            {
                var estado = NormalizarEstado(otra.Estado);
                if (SuscripcionVigenciaService.ClasificarAcceso(otra, estado, ahora, _graciaDias)
                    != SuscripcionVigenciaService.NivelAcceso.Vencido)
                    return true;
            }
            return false;
        }

        private async Task<MercadoPagoPagoDto> ObtenerPagoConciliacionAsync(
            string mpPaymentId,
            SuscripcionMercadoPago? suscripcion,
            CancellationToken cancellationToken)
        {
            MercadoPagoPagoDto pago;
            try
            {
                // El MpPaymentId persistido es el payment.id anidado de
                // /authorized_payments (no el id raíz del cargo autorizado).
                pago = await _mercadoPagoClient.ObtenerPagoAsync(mpPaymentId, cancellationToken);
            }
            catch (MercadoPagoException ex) when (ex.ErrorCode == "MERCADO_PAGO_HTTP_ERROR" && ex.StatusCode == 404)
            {
                // Fallback: el usuario pudo ingresar el ID raíz del authorized payment.
                pago = await _mercadoPagoClient.ObtenerPagoAutorizadoAsync(mpPaymentId, cancellationToken);
            }

            if (pago != null && suscripcion != null)
            {
                if (string.IsNullOrWhiteSpace(pago.PreapprovalId))
                    pago.PreapprovalId = suscripcion.PreapprovalId;
                if (string.IsNullOrWhiteSpace(pago.ExternalReference))
                    pago.ExternalReference = suscripcion.ExternalReference;
            }
            return pago!;
        }

        private async Task<PlanLicencia?> BuscarPlanPorMontoAsync(
            MercadoPagoPreapprovalDto dto,
            CancellationToken cancellationToken)
        {
            var monto = dto.Monto;
            var frecuencia = dto.FrecuenciaMeses;
            return await _unitOfWork.Repository<PlanLicencia>().Query()
                .Where(p => p.Activo
                    && p.PrecioMensual == monto
                    && p.PeriodicidadMeses == frecuencia
                    && p.Codigo != PlanLicencia.CodigoGratuito)
                .OrderBy(p => p.Orden)
                .FirstOrDefaultAsync(cancellationToken);
        }

        private async Task<PlanLicencia?> CargarPlanAsync(int? idPlan, CancellationToken cancellationToken)
        {
            if (!idPlan.HasValue)
                return null;
            return await _unitOfWork.Repository<PlanLicencia>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == idPlan.Value, cancellationToken);
        }

        private string ObtenerBackUrl()
        {
            var configurada = _configuration?["MercadoPago:BackUrl"];
            if (!string.IsNullOrWhiteSpace(configurada))
                return configurada.Trim();

            var publicBase = _configuration?["App:PublicBaseUrl"];
            if (!string.IsNullOrWhiteSpace(publicBase))
                return publicBase.Trim().TrimEnd('/') + "/Suscripcion/Estado";

            return "https://localhost:7001/Suscripcion/Estado";
        }

        private string? ElegirUrlCheckout(MercadoPagoPreapprovalDto dto)
        {
            if (_useSandbox)
                return !string.IsNullOrWhiteSpace(dto.SandboxInitPoint)
                    ? dto.SandboxInitPoint
                    : dto.InitPoint;
            return !string.IsNullOrWhiteSpace(dto.InitPoint)
                ? dto.InitPoint
                : dto.SandboxInitPoint;
        }

        private string NombreUsuario()
        {
            var userName = _userContext.UserName;
            return string.IsNullOrWhiteSpace(userName) ? "sistema" : userName;
        }

        private static string NormalizarEstado(string? estado)
        {
            var normalizado = (estado ?? string.Empty).Trim().ToLowerInvariant();
            return normalizado.Length == 0 ? EstadoPendiente : normalizado;
        }

        private static string CalcularEventKey(
            string tipo,
            string? resourceId,
            string? accion,
            string? eventId,
            string? payload)
        {
            var payloadHash = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(payload ?? string.Empty))).ToLowerInvariant();
            var contenido = $"{tipo}|{resourceId}|{accion}|{eventId}|{payloadHash}";
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contenido))).ToLowerInvariant();
        }

        private static string? Recortar(string? texto, int maximo)
        {
            if (texto == null || texto.Length <= maximo)
                return texto;
            return texto[..maximo];
        }

        internal static int? ExtraerIdLicencia(string? externalReference)
        {
            if (string.IsNullOrWhiteSpace(externalReference))
                return null;
            var partes = externalReference.Trim().Split('-');
            if (partes.Length >= 2
                && partes[0].Equals("licencia", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(partes[1], out var id)
                && id > 0)
                return id;
            return null;
        }

        private static string MensajeErrorMercadoPago(MercadoPagoException ex)
        {
            if (string.Equals(ex.ErrorCode, "CONFIGURATION_ERROR", StringComparison.OrdinalIgnoreCase))
                return MensajeConfiguracionMercadoPago;
            if (string.Equals(ex.ErrorCode, "MERCADO_PAGO_TIMEOUT", StringComparison.OrdinalIgnoreCase))
                return "Mercado Pago no respondió a tiempo. Intentá nuevamente.";
            return "No se pudo completar la operación con Mercado Pago. Intentá nuevamente.";
        }

        private static string CodigoErrorMercadoPago(MercadoPagoException ex)
        {
            return string.Equals(ex.ErrorCode, "CONFIGURATION_ERROR", StringComparison.OrdinalIgnoreCase)
                ? "CONFIGURATION_ERROR"
                : "MERCADO_PAGO_ERROR";
        }

        private static PlanComercialDto MapearPlan(PlanLicencia plan)
        {
            return new PlanComercialDto
            {
                Id = plan.Id,
                Codigo = plan.Codigo,
                Nombre = plan.Nombre,
                Descripcion = plan.Descripcion,
                PrecioMensual = plan.PrecioMensual,
                PeriodicidadMeses = plan.PeriodicidadMeses,
                DiasPrueba = plan.DiasPrueba,
                MaxCampos = plan.MaxCampos,
                MaxHectareas = plan.MaxHectareas,
                MaxLotes = plan.MaxLotes,
                MaxUsuarios = plan.MaxUsuarios,
                MaxCampanias = plan.MaxCampanias,
                MaxPdfPorCampania = plan.MaxPdfPorCampania,
                PermiteMarcaAsesor = plan.PermiteMarcaAsesor,
                PermiteSatelite = plan.PermiteSatelite,
                PermiteIA = plan.PermiteIA,
                PermiteWhatsApp = plan.PermiteWhatsApp,
                CupoWhatsAppMes = plan.CupoWhatsAppMes,
                CupoIAMes = plan.CupoIAMes,
                Activo = plan.Activo,
                Orden = plan.Orden,
                MercadoPagoPreapprovalPlanId = plan.MercadoPagoPreapprovalPlanId
            };
        }

        private static SuscripcionMercadoPagoDto MapearSuscripcion(
            SuscripcionMercadoPago suscripcion,
            PlanLicencia? plan)
        {
            return new SuscripcionMercadoPagoDto
            {
                Id = suscripcion.Id,
                IdLicencia = suscripcion.IdLicencia,
                IdPlan = suscripcion.IdPlan,
                PlanCodigo = plan?.Codigo,
                PlanNombre = plan?.Nombre,
                PreapprovalId = suscripcion.PreapprovalId,
                PreapprovalPlanId = suscripcion.PreapprovalPlanId,
                ExternalReference = suscripcion.ExternalReference,
                Estado = suscripcion.Estado,
                Monto = suscripcion.Monto,
                Moneda = suscripcion.Moneda,
                FrecuenciaMeses = suscripcion.FrecuenciaMeses,
                FechaInicio = suscripcion.FechaInicio,
                FechaFinPeriodo = suscripcion.FechaFinPeriodo,
                FechaProximoPago = suscripcion.FechaProximoPago,
                GraciaHasta = suscripcion.GraciaHasta,
                PayerEmail = suscripcion.PayerEmail,
                Motivo = suscripcion.Motivo,
                FechaCancelacion = suscripcion.FechaCancelacion,
                FechaPausa = suscripcion.FechaPausa,
                FechaCreacion = suscripcion.RegistrationDate
            };
        }

        private static PagoSuscripcionDto MapearPago(PagoSuscripcion pago)
        {
            return new PagoSuscripcionDto
            {
                Id = pago.Id,
                IdLicencia = pago.IdLicencia,
                IdSuscripcion = pago.IdSuscripcion,
                PreapprovalId = pago.PreapprovalId,
                MpPaymentId = pago.MpPaymentId,
                ExternalReference = pago.ExternalReference,
                Estado = pago.Estado,
                Importe = pago.Importe,
                Neto = pago.Neto,
                Comision = pago.Comision,
                Moneda = pago.Moneda,
                FechaPago = pago.FechaPago,
                FechaAcreditacion = pago.FechaAcreditacion,
                PeriodoDesde = pago.PeriodoDesde,
                PeriodoHasta = pago.PeriodoHasta,
                Motivo = pago.Motivo
            };
        }

        private sealed class AplicacionPago
        {
            public SuscripcionMercadoPago? Suscripcion { get; init; }
            public PagoSuscripcion? Pago { get; init; }
            public bool Duplicado { get; init; }
            public bool Ignorado { get; init; }
        }
    }
}
