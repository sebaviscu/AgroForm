using System.Globalization;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Consola SuperAdmin sobre la base compartida + RLS de AgroForm. Cada
    /// operación exige SuperAdmin y abre un scope de sistema explícito; las
    /// escrituras (notas, auditoría, prueba/suspensión) quedan auditadas.
    /// </summary>
    public class SuperAdminPanelService : ISuperAdminPanelService
    {
        private const string MensajeSoloSuperAdmin = "Solo un SuperAdmin puede acceder al panel de administración.";

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<SuperAdminPanelService> _logger;
        private readonly IUserContext _userContext;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly ISesionInvalidacionService? _sesionInvalidacion;

        public SuperAdminPanelService(
            IUnitOfWork unitOfWork,
            ILogger<SuperAdminPanelService> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            ISesionInvalidacionService? sesionInvalidacion = null)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _tenantAccessor = tenantAccessor;
            _sesionInvalidacion = sesionInvalidacion;
        }

        public async Task<OperationResult<AdminDashboardDto>> ObtenerDashboardAsync()
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<AdminDashboardDto>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: dashboard");
                var ahora = TimeHelper.GetArgentinaTime();
                var inicioMes = new DateTime(ahora.Year, ahora.Month, 1);
                var licencias = await CargarLicenciasAsync();
                var planes = await CargarPlanesAsync();
                var suscripciones = await CargarSuscripcionesAsync();
                var uso = await CargarUsoAsync();

                var pagosSuscripcionMes = await _unitOfWork.Repository<PagoSuscripcion>().Query().AsNoTracking()
                    .Where(p => p.Estado == "approved" && p.FechaPago.HasValue && p.FechaPago.Value >= inicioMes)
                    .Select(p => p.Importe)
                    .ToListAsync();
                var pagosLicenciaMes = await _unitOfWork.Repository<PagoLicencia>().Query().AsNoTracking()
                    .Where(p => p.Fecha >= inicioMes)
                    .Select(p => p.Precio)
                    .ToListAsync();
                var pagosPendientes = await _unitOfWork.Repository<PagoSuscripcion>().Query().AsNoTracking()
                    .CountAsync(p => p.Estado == "pending");

                var dto = new AdminDashboardDto
                {
                    LicenciasActivas = licencias.Count(l => l.Activo),
                    LicenciasSuspendidas = licencias.Count(l => !l.Activo),
                    LicenciasGratuitas = licencias.Count(l => EsPlan(l, planes, PlanLicencia.CodigoGratuito)),
                    LicenciasPremium = licencias.Count(l => EsPlan(l, planes, PlanLicencia.CodigoPremium)),
                    LicenciasAsesorEmpresa = licencias.Count(l => EsPlan(l, planes, PlanLicencia.CodigoAsesorEmpresa)),
                    LicenciasPruebaPorVencer = licencias.Count(l =>
                        l.Activo && l.EsPrueba && l.FechaFinPrueba.HasValue
                        && l.FechaFinPrueba.Value >= ahora && l.FechaFinPrueba.Value <= ahora.AddDays(7)),
                    SuscripcionesActivas = suscripciones.Values.Count(s => s.Estado.Equals("authorized", StringComparison.OrdinalIgnoreCase)),
                    SuscripcionesEnGracia = suscripciones.Values.Count(s =>
                        s.GraciaHasta.HasValue && s.GraciaHasta.Value >= ahora
                        && !s.Estado.Equals("authorized", StringComparison.OrdinalIgnoreCase)),
                    SuscripcionesCanceladas = suscripciones.Values.Count(s =>
                        s.Estado.Equals("cancelled", StringComparison.OrdinalIgnoreCase)
                        || s.Estado.Equals("expired", StringComparison.OrdinalIgnoreCase)),
                    PagosAConciliar = pagosPendientes,
                    AltasRecientes = licencias.Count(l =>
                        l.RegistrationDate.HasValue && l.RegistrationDate.Value >= ahora.AddDays(-30)),
                    IngresosMesARS = pagosSuscripcionMes.Sum() + pagosLicenciaMes.Sum(),
                    MRR = suscripciones.Values
                        .Where(s => s.Estado.Equals("authorized", StringComparison.OrdinalIgnoreCase))
                        .Sum(s => s.Monto / Math.Max(1, s.FrecuenciaMeses)),
                    UsoPorPlan = licencias
                        .GroupBy(l => ResolverPlan(l, planes))
                        .Select(g => new AdminUsoPlanDto
                        {
                            PlanCodigo = g.Key.Codigo,
                            PlanNombre = g.Key.Nombre,
                            Licencias = g.Count(),
                            PromedioCampos = Math.Round(g.Average(l => (decimal)uso.Campos.GetValueOrDefault(l.Id)), 2),
                            PromedioHectareas = Math.Round(g.Average(l => uso.Hectareas.GetValueOrDefault(l.Id)), 2),
                            PromedioLotes = Math.Round(g.Average(l => (decimal)uso.Lotes.GetValueOrDefault(l.Id)), 2),
                            PromedioUsuarios = Math.Round(g.Average(l => (decimal)uso.Usuarios.GetValueOrDefault(l.Id)), 2),
                            PromedioCampanias = Math.Round(g.Average(l => (decimal)uso.Campanias.GetValueOrDefault(l.Id)), 2)
                        })
                        .OrderBy(u => u.PlanCodigo)
                        .ToList()
                };

                return OperationResult<AdminDashboardDto>.SuccessResult(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el dashboard SuperAdmin");
                return OperationResult<AdminDashboardDto>.Failure(
                    "No se pudo obtener el dashboard de administración.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<AdminClienteDto>>> ObtenerClientesAsync(
            string? estado = null,
            string? plan = null,
            string? riesgo = null,
            string? texto = null)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<List<AdminClienteDto>>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: clientes");
                var ahora = TimeHelper.GetArgentinaTime();
                var licencias = await CargarLicenciasAsync();
                var planes = await CargarPlanesAsync();
                var suscripciones = await CargarSuscripcionesAsync();
                var uso = await CargarUsoAsync();
                var notas = await CargarNotasCountAsync();

                var lista = licencias.Select(l =>
                {
                    var info = ResolverPlan(l, planes);
                    suscripciones.TryGetValue(l.Id, out var suscripcion);
                    var riesgoCalc = CalcularRiesgo(l, suscripcion, info.EsGratuito, ahora);
                    return new AdminClienteDto
                    {
                        IdLicencia = l.Id,
                        RazonSocial = l.RazonSocial,
                        NombreContacto = l.NombreContacto,
                        NumeroContacto = l.NumeroContacto,
                        Activo = l.Activo,
                        EsPrueba = l.EsPrueba,
                        FechaFinPrueba = l.FechaFinPrueba,
                        EsPlanGratuito = info.EsGratuito,
                        IdPlan = l.IdPlan,
                        PlanCodigo = info.Codigo,
                        PlanNombre = info.Nombre,
                        EstadoSuscripcion = suscripcion?.Estado,
                        FechaProximoPago = suscripcion?.FechaProximoPago,
                        GraciaHasta = suscripcion?.GraciaHasta,
                        Campos = uso.Campos.GetValueOrDefault(l.Id),
                        Hectareas = uso.Hectareas.GetValueOrDefault(l.Id),
                        Lotes = uso.Lotes.GetValueOrDefault(l.Id),
                        Usuarios = uso.Usuarios.GetValueOrDefault(l.Id),
                        Campanias = uso.Campanias.GetValueOrDefault(l.Id),
                        UltimaActividad = l.ModificationDate ?? l.RegistrationDate,
                        NivelRiesgo = riesgoCalc.Nivel,
                        MotivoRiesgo = riesgoCalc.Motivo,
                        CantidadNotas = notas.GetValueOrDefault(l.Id)
                    };
                });

                if (!string.IsNullOrWhiteSpace(estado))
                {
                    var e = estado.Trim().ToLowerInvariant();
                    if (e is "activas" or "activa")
                        lista = lista.Where(x => x.Activo);
                    else if (e is "inactivas" or "inactiva" or "suspendidas" or "suspendida")
                        lista = lista.Where(x => !x.Activo);
                }
                if (!string.IsNullOrWhiteSpace(plan))
                    lista = lista.Where(x =>
                        string.Equals(x.PlanCodigo, plan.Trim(), StringComparison.OrdinalIgnoreCase)
                        || string.Equals(x.PlanNombre, plan.Trim(), StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(riesgo))
                    lista = lista.Where(x => string.Equals(x.NivelRiesgo, riesgo.Trim(), StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(texto))
                {
                    var t = texto.Trim();
                    lista = lista.Where(x =>
                        Contiene(x.RazonSocial, t) || Contiene(x.NombreContacto, t) || Contiene(x.NumeroContacto, t));
                }

                return OperationResult<List<AdminClienteDto>>.SuccessResult(
                    lista.OrderBy(x => x.RazonSocial).ThenBy(x => x.IdLicencia).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los clientes SuperAdmin");
                return OperationResult<List<AdminClienteDto>>.Failure(
                    "No se pudieron obtener las licencias.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<AdminNuevasDto>> ObtenerNuevasAsync(int dias = 30)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<AdminNuevasDto>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");
            if (dias < 1 || dias > 365)
                return OperationResult<AdminNuevasDto>.Failure(
                    "La cantidad de días debe estar entre 1 y 365.", "VALIDATION_ERROR");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: altas nuevas");
                var ahora = TimeHelper.GetArgentinaTime();
                var desde = ahora.AddDays(-dias);
                var planes = await CargarPlanesAsync();
                var licencias = (await CargarLicenciasAsync())
                    .Where(l => l.RegistrationDate.HasValue && l.RegistrationDate.Value >= desde)
                    .OrderByDescending(l => l.RegistrationDate)
                    .ThenByDescending(l => l.Id)
                    .ToList();

                var lista = new List<AdminNuevaLicenciaDto>();
                foreach (var licencia in licencias)
                {
                    var tieneCampo = await _unitOfWork.Repository<Campo>().Query().AnyAsync(c => c.IdLicencia == licencia.Id);
                    var tieneLotes = await _unitOfWork.Repository<Lote>().Query().AnyAsync(l => l.IdLicencia == licencia.Id);
                    var tieneCampania = await _unitOfWork.Repository<Campania>().Query().AnyAsync(c => c.IdLicencia == licencia.Id);
                    var tieneLabor = await TienePrimeraLaborAsync(licencia.Id);
                    var tienePdf = await _unitOfWork.Repository<ReporteCierreCampania>().Query().AnyAsync(r => r.IdLicencia == licencia.Id);
                    var completados = new[] { tieneCampo, tieneLotes, tieneCampania, tieneLabor, tienePdf }.Count(x => x);
                    var etapa = !tieneCampo ? "Campo"
                        : !tieneLotes ? "Lotes"
                        : !tieneCampania ? "Campaña"
                        : !tieneLabor ? "Primera labor"
                        : !tienePdf ? "Primer PDF"
                        : "Activado";
                    lista.Add(new AdminNuevaLicenciaDto
                    {
                        IdLicencia = licencia.Id,
                        RazonSocial = licencia.RazonSocial,
                        FechaAlta = licencia.RegistrationDate,
                        PlanNombre = ResolverPlan(licencia, planes).Nombre,
                        EtapaActual = etapa,
                        PorcentajeActivacion = completados * 20,
                        TieneCampo = tieneCampo,
                        TieneLotes = tieneLotes,
                        TieneCampania = tieneCampania,
                        TienePrimeraLabor = tieneLabor,
                        TienePrimerPdf = tienePdf
                    });
                }

                return OperationResult<AdminNuevasDto>.SuccessResult(new AdminNuevasDto
                {
                    Dias = dias,
                    TotalAltas = lista.Count,
                    PorcentajeActivacionPromedio = lista.Count > 0
                        ? Math.Round((decimal)lista.Average(x => x.PorcentajeActivacion), 1)
                        : 0m,
                    Licencias = lista
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener las altas nuevas SuperAdmin");
                return OperationResult<AdminNuevasDto>.Failure(
                    "No se pudieron obtener las altas recientes.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<AdminRiesgoItemDto>>> ObtenerRiesgoAsync()
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<List<AdminRiesgoItemDto>>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: riesgo");
                var ahora = TimeHelper.GetArgentinaTime();
                var planes = await CargarPlanesAsync();
                var suscripciones = await CargarSuscripcionesAsync();
                var notas = await CargarNotasCountAsync();
                var licencias = await CargarLicenciasAsync();

                var lista = new List<AdminRiesgoItemDto>();
                foreach (var licencia in licencias)
                {
                    var info = ResolverPlan(licencia, planes);
                    suscripciones.TryGetValue(licencia.Id, out var suscripcion);
                    var riesgoCalc = CalcularRiesgo(licencia, suscripcion, info.EsGratuito, ahora);
                    if (riesgoCalc.Nivel == "Bajo")
                        continue;

                    lista.Add(new AdminRiesgoItemDto
                    {
                        IdLicencia = licencia.Id,
                        RazonSocial = licencia.RazonSocial,
                        PlanNombre = info.Nombre,
                        NivelRiesgo = riesgoCalc.Nivel,
                        Motivo = riesgoCalc.Motivo,
                        EsPrueba = licencia.EsPrueba,
                        FechaFinPrueba = licencia.FechaFinPrueba,
                        FechaProximoPago = suscripcion?.FechaProximoPago,
                        GraciaHasta = suscripcion?.GraciaHasta,
                        EstadoSuscripcion = suscripcion?.Estado,
                        CantidadNotas = notas.GetValueOrDefault(licencia.Id)
                    });
                }

                return OperationResult<List<AdminRiesgoItemDto>>.SuccessResult(
                    lista.OrderBy(x => x.NivelRiesgo == "Alto" ? 0 : 1)
                        .ThenBy(x => x.RazonSocial)
                        .ThenBy(x => x.IdLicencia)
                        .ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el riesgo de licencias SuperAdmin");
                return OperationResult<List<AdminRiesgoItemDto>>.Failure(
                    "No se pudo obtener el listado de riesgo.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<AdminMetricasDto>> ObtenerMetricasAsync(int meses = 12)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<AdminMetricasDto>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");
            if (meses < 1 || meses > 24)
                return OperationResult<AdminMetricasDto>.Failure(
                    "La cantidad de meses debe estar entre 1 y 24.", "VALIDATION_ERROR");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: métricas");
                var ahora = TimeHelper.GetArgentinaTime();
                var licencias = await CargarLicenciasAsync();
                var pagosSuscripcion = await _unitOfWork.Repository<PagoSuscripcion>().Query().AsNoTracking()
                    .Where(p => p.Estado == "approved" && p.FechaPago.HasValue)
                    .Select(p => new { Fecha = p.FechaPago!.Value, p.Importe })
                    .ToListAsync();
                var pagosLicencia = await _unitOfWork.Repository<PagoLicencia>().Query().AsNoTracking()
                    .Select(p => new { p.Fecha, p.Precio })
                    .ToListAsync();

                var serie = new List<AdminMetricaMensualDto>();
                var primerMes = new DateTime(ahora.Year, ahora.Month, 1).AddMonths(-(meses - 1));
                for (var i = 0; i < meses; i++)
                {
                    var inicio = primerMes.AddMonths(i);
                    var fin = inicio.AddMonths(1).AddTicks(-1);
                    var previoFin = inicio.AddTicks(-1);

                    var altas = licencias.Count(l => l.RegistrationDate.HasValue
                        && l.RegistrationDate.Value >= inicio && l.RegistrationDate.Value <= fin);
                    var bajas = licencias.Count(l => !l.Activo && l.ModificationDate.HasValue
                        && l.ModificationDate.Value >= inicio && l.ModificationDate.Value <= fin);
                    var activos = ContarActivosAlFin(licencias, fin);
                    var previos = ContarActivosAlFin(licencias, previoFin);
                    var cobradoSuscripcion = pagosSuscripcion
                        .Where(p => p.Fecha >= inicio && p.Fecha <= fin)
                        .Sum(p => p.Importe);
                    var pagosLicenciaMes = pagosLicencia.Where(p => p.Fecha >= inicio && p.Fecha <= fin).ToList();
                    var cobrado = cobradoSuscripcion + pagosLicenciaMes.Sum(p => p.Precio);
                    var cantidadPagos = pagosSuscripcion.Count(p => p.Fecha >= inicio && p.Fecha <= fin) + pagosLicenciaMes.Count;

                    serie.Add(new AdminMetricaMensualDto
                    {
                        Periodo = inicio.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                        Altas = altas,
                        Bajas = bajas,
                        Activos = activos,
                        CobradoARS = Math.Round(cobrado, 2),
                        CantidadPagos = cantidadPagos,
                        TicketPromedioARS = cantidadPagos > 0 ? Math.Round(cobrado / cantidadPagos, 2) : 0m,
                        ChurnPct = previos > 0 ? Math.Round(bajas / (decimal)previos * 100m, 1) : 0m
                    });
                }

                return OperationResult<AdminMetricasDto>.SuccessResult(new AdminMetricasDto { Serie = serie });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener las métricas SuperAdmin");
                return OperationResult<AdminMetricasDto>.Failure(
                    "No se pudieron obtener las métricas.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<string>> ExportarMetricasCsvAsync(int meses = 12)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<string>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            var metricas = await ObtenerMetricasAsync(meses);
            if (!metricas.Success)
                return OperationResult<string>.Failure(metricas.ErrorMessage, metricas.ErrorCode);

            var sb = new StringBuilder();
            sb.AppendLine("Periodo;Altas;Bajas;Activos;CobradoARS;CantidadPagos;TicketPromedioARS;ChurnPct");
            foreach (var item in metricas.Data!.Serie)
            {
                sb.AppendLine(string.Join(';',
                    item.Periodo,
                    item.Altas.ToString(CultureInfo.InvariantCulture),
                    item.Bajas.ToString(CultureInfo.InvariantCulture),
                    item.Activos.ToString(CultureInfo.InvariantCulture),
                    item.CobradoARS.ToString("0.##", CultureInfo.InvariantCulture),
                    item.CantidadPagos.ToString(CultureInfo.InvariantCulture),
                    item.TicketPromedioARS.ToString("0.##", CultureInfo.InvariantCulture),
                    item.ChurnPct.ToString("0.#", CultureInfo.InvariantCulture)));
            }

            return OperationResult<string>.SuccessResult(sb.ToString());
        }

        public async Task<OperationResult<AdminFichaDto>> ObtenerFichaAsync(int idLicencia)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<AdminFichaDto>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: ficha de licencia");
                var ahora = TimeHelper.GetArgentinaTime();
                var licencia = await _unitOfWork.Repository<Licencia>().Query().AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia);
                if (licencia == null)
                    return OperationResult<AdminFichaDto>.Failure("La licencia no existe.", "NOT_FOUND");

                var planes = await CargarPlanesAsync();
                var suscripciones = await CargarSuscripcionesAsync();
                var uso = await CargarUsoAsync();
                suscripciones.TryGetValue(licencia.Id, out var suscripcion);
                var info = ResolverPlan(licencia, planes);
                var riesgoCalc = CalcularRiesgo(licencia, suscripcion, info.EsGratuito, ahora);

                var pagos = await _unitOfWork.Repository<PagoSuscripcion>().Query().AsNoTracking()
                    .Where(p => p.IdLicencia == idLicencia)
                    .OrderByDescending(p => p.FechaPago)
                    .ThenByDescending(p => p.Id)
                    .ToListAsync();
                var notas = await _unitOfWork.Repository<NotaLicencia>().Query().AsNoTracking()
                    .Where(n => n.IdLicencia == idLicencia)
                    .OrderByDescending(n => n.RegistrationDate)
                    .ThenByDescending(n => n.Id)
                    .ToListAsync();
                var auditoria = await _unitOfWork.Repository<AuditoriaAdmin>().Query().AsNoTracking()
                    .Where(a => a.IdLicenciaAfectada == idLicencia)
                    .OrderByDescending(a => a.Fecha)
                    .ThenByDescending(a => a.Id)
                    .ToListAsync();

                return OperationResult<AdminFichaDto>.SuccessResult(new AdminFichaDto
                {
                    IdLicencia = licencia.Id,
                    RazonSocial = licencia.RazonSocial,
                    NombreContacto = licencia.NombreContacto,
                    NumeroContacto = licencia.NumeroContacto,
                    Activo = licencia.Activo,
                    EsPrueba = licencia.EsPrueba,
                    FechaFinPrueba = licencia.FechaFinPrueba,
                    EsPlanGratuito = info.EsGratuito,
                    IdPlan = licencia.IdPlan,
                    PlanCodigo = info.Codigo,
                    PlanNombre = info.Nombre,
                    EstadoSuscripcion = suscripcion?.Estado,
                    FechaProximoPago = suscripcion?.FechaProximoPago,
                    GraciaHasta = suscripcion?.GraciaHasta,
                    Campos = uso.Campos.GetValueOrDefault(licencia.Id),
                    Hectareas = uso.Hectareas.GetValueOrDefault(licencia.Id),
                    Lotes = uso.Lotes.GetValueOrDefault(licencia.Id),
                    Usuarios = uso.Usuarios.GetValueOrDefault(licencia.Id),
                    Campanias = uso.Campanias.GetValueOrDefault(licencia.Id),
                    NivelRiesgo = riesgoCalc.Nivel,
                    MotivoRiesgo = riesgoCalc.Motivo,
                    FechaAlta = licencia.RegistrationDate,
                    Pagos = pagos.Select(p => new PagoSuscripcionDto
                    {
                        Id = p.Id,
                        IdLicencia = p.IdLicencia,
                        IdSuscripcion = p.IdSuscripcion,
                        PreapprovalId = p.PreapprovalId,
                        MpPaymentId = p.MpPaymentId,
                        ExternalReference = p.ExternalReference,
                        Estado = p.Estado,
                        Importe = p.Importe,
                        Neto = p.Neto,
                        Comision = p.Comision,
                        Moneda = p.Moneda,
                        FechaPago = p.FechaPago,
                        FechaAcreditacion = p.FechaAcreditacion,
                        PeriodoDesde = p.PeriodoDesde,
                        PeriodoHasta = p.PeriodoHasta,
                        Motivo = p.Motivo
                    }).ToList(),
                    Notas = notas.Select(MapNota).ToList(),
                    Auditoria = auditoria.Select(a => new AdminAuditoriaDto
                    {
                        Id = a.Id,
                        Accion = a.Accion,
                        Detalle = a.Detalle,
                        Usuario = a.Usuario,
                        Fecha = a.Fecha
                    }).ToList()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la ficha de la licencia {Id}", idLicencia);
                return OperationResult<AdminFichaDto>.Failure(
                    "No se pudo obtener la ficha de la licencia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<AdminNotaDto>>> ListarNotasAsync(int idLicencia)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<List<AdminNotaDto>>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: notas de licencia");
                if (!await _unitOfWork.Repository<Licencia>().Query().AnyAsync(l => l.Id == idLicencia))
                    return OperationResult<List<AdminNotaDto>>.Failure("La licencia no existe.", "NOT_FOUND");

                var notas = await _unitOfWork.Repository<NotaLicencia>().Query().AsNoTracking()
                    .Where(n => n.IdLicencia == idLicencia)
                    .OrderByDescending(n => n.RegistrationDate)
                    .ThenByDescending(n => n.Id)
                    .ToListAsync();
                return OperationResult<List<AdminNotaDto>>.SuccessResult(notas.Select(MapNota).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar notas de la licencia {Id}", idLicencia);
                return OperationResult<List<AdminNotaDto>>.Failure(
                    "No se pudieron obtener las notas.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<AdminNotaDto>> CrearNotaAsync(int idLicencia, string? contenido, bool importante)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<AdminNotaDto>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            if (string.IsNullOrWhiteSpace(contenido))
                return OperationResult<AdminNotaDto>.Failure("El contenido de la nota es obligatorio.", "VALIDATION_ERROR");
            var texto = contenido.Trim();
            if (texto.Length > 2000)
                return OperationResult<AdminNotaDto>.Failure(
                    "La nota no puede superar los 2000 caracteres.", "VALIDATION_ERROR");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: alta de nota");
                if (!await _unitOfWork.Repository<Licencia>().Query().AnyAsync(l => l.Id == idLicencia))
                    return OperationResult<AdminNotaDto>.Failure("La licencia no existe.", "NOT_FOUND");

                var ahora = TimeHelper.GetArgentinaTime();
                var usuario = _userContext.UserName ?? "sistema";
                var nota = new NotaLicencia
                {
                    IdLicencia = idLicencia,
                    Contenido = texto,
                    Importante = importante,
                    RegistrationDate = ahora,
                    RegistrationUser = usuario
                };
                await _unitOfWork.Repository<NotaLicencia>().AddAsync(nota);
                await AgregarAuditoriaAsync(idLicencia, "Nota creada", importante ? "Nota interna importante" : "Nota interna", ahora, usuario);
                await _unitOfWork.SaveAsync();

                return OperationResult<AdminNotaDto>.SuccessResult(new AdminNotaDto
                {
                    Id = nota.Id,
                    Contenido = texto,
                    Importante = importante,
                    Fecha = ahora,
                    Usuario = usuario
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear nota para la licencia {Id}", idLicencia);
                return OperationResult<AdminNotaDto>.Failure("No se pudo crear la nota.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> ExtenderPruebaAsync(int idLicencia, int dias)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");
            if (dias < 1 || dias > 365)
                return OperationResult.Failure("Los días de extensión deben estar entre 1 y 365.", "VALIDATION_ERROR");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: extender prueba");
                var licencia = await _unitOfWork.Repository<Licencia>().Query().FirstOrDefaultAsync(l => l.Id == idLicencia);
                if (licencia == null)
                    return OperationResult.Failure("La licencia no existe.", "NOT_FOUND");

                var ahora = TimeHelper.GetArgentinaTime();
                var baseFecha = licencia.FechaFinPrueba.HasValue && licencia.FechaFinPrueba.Value > ahora
                    ? licencia.FechaFinPrueba.Value
                    : ahora;
                licencia.EsPrueba = true;
                licencia.FechaFinPrueba = baseFecha.AddDays(dias);
                licencia.ModificationDate = ahora;
                licencia.ModificationUser = _userContext.UserName;
                await AgregarAuditoriaAsync(idLicencia, "Prueba extendida",
                    $"+{dias} días hasta {licencia.FechaFinPrueba:yyyy-MM-dd}", ahora, _userContext.UserName ?? "sistema");
                await _unitOfWork.SaveAsync();
                if (_sesionInvalidacion != null)
                    await _sesionInvalidacion.InvalidarLicenciaAsync(idLicencia);
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al extender la prueba de la licencia {Id}", idLicencia);
                return OperationResult.Failure("No se pudo extender la prueba.", "DATABASE_ERROR");
            }
        }

        public Task<OperationResult> SuspenderAsync(int idLicencia, string? motivo)
            => CambiarEstadoLicenciaAsync(idLicencia, activar: false, motivo);

        public Task<OperationResult> ReactivarAsync(int idLicencia, string? motivo)
            => CambiarEstadoLicenciaAsync(idLicencia, activar: true, motivo);

        public async Task<OperationResult<List<AdminEventoWebhookDto>>> ObtenerEventosWebhookAsync(string? estado = null, string? texto = null)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult<List<AdminEventoWebhookDto>>.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("panel SuperAdmin: eventos webhook");
                var query = _unitOfWork.Repository<EventoWebhookMercadoPago>().Query().AsNoTracking().AsQueryable();

                if (!string.IsNullOrWhiteSpace(estado))
                {
                    var e = estado.Trim().ToLowerInvariant();
                    if (e is "procesado" or "procesados")
                        query = query.Where(x => x.Procesado);
                    else if (e is "error" or "errores")
                        query = query.Where(x => !x.Procesado && x.Error != null);
                    else if (e is "pendiente" or "pendientes")
                        query = query.Where(x => !x.Procesado && x.Error == null);
                }
                if (!string.IsNullOrWhiteSpace(texto))
                {
                    var t = texto.Trim();
                    query = query.Where(x =>
                        x.Tipo.Contains(t) || (x.ResourceId != null && x.ResourceId.Contains(t))
                        || (x.Error != null && x.Error.Contains(t)));
                }

                var eventos = await query
                    .OrderByDescending(e => e.FechaRecepcion)
                    .ThenByDescending(e => e.Id)
                    .Take(200)
                    .Select(e => new AdminEventoWebhookDto
                    {
                        Id = e.Id,
                        Tipo = e.Tipo,
                        ResourceId = e.ResourceId,
                        Procesado = e.Procesado,
                        Error = e.Error,
                        FechaRecepcion = e.FechaRecepcion,
                        FechaProcesamiento = e.FechaProcesamiento
                    })
                    .ToListAsync();

                return OperationResult<List<AdminEventoWebhookDto>>.SuccessResult(eventos);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los eventos de webhook");
                return OperationResult<List<AdminEventoWebhookDto>>.Failure(
                    "No se pudieron obtener los eventos de webhook.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult> CambiarEstadoLicenciaAsync(int idLicencia, bool activar, string? motivo)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult.Failure(MensajeSoloSuperAdmin, "FORBIDDEN");

            try
            {
                using var _ = _tenantAccessor.BeginSystemScope(activar ? "panel SuperAdmin: reactivar licencia" : "panel SuperAdmin: suspender licencia");
                var licencia = await _unitOfWork.Repository<Licencia>().Query().FirstOrDefaultAsync(l => l.Id == idLicencia);
                if (licencia == null)
                    return OperationResult.Failure("La licencia no existe.", "NOT_FOUND");
                if (licencia.Activo == activar)
                    return OperationResult.Failure(
                        activar ? "La licencia ya está activa." : "La licencia ya está suspendida.", "VALIDATION_ERROR");

                var ahora = TimeHelper.GetArgentinaTime();
                licencia.Activo = activar;
                licencia.ModificationDate = ahora;
                licencia.ModificationUser = _userContext.UserName;
                var detalle = string.IsNullOrWhiteSpace(motivo) ? string.Empty : motivo.Trim();
                if (detalle.Length > 1000)
                    detalle = detalle[..1000];
                await AgregarAuditoriaAsync(idLicencia,
                    activar ? "Licencia reactivada" : "Licencia suspendida",
                    detalle,
                    ahora,
                    _userContext.UserName ?? "sistema");
                await _unitOfWork.SaveAsync();
                if (_sesionInvalidacion != null)
                    await _sesionInvalidacion.InvalidarLicenciaAsync(idLicencia);
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cambiar el estado de la licencia {Id}", idLicencia);
                return OperationResult.Failure("No se pudo cambiar el estado de la licencia.", "DATABASE_ERROR");
            }
        }

        private async Task AgregarAuditoriaAsync(int idLicencia, string accion, string detalle, DateTime fecha, string usuario)
        {
            await _unitOfWork.Repository<AuditoriaAdmin>().AddAsync(new AuditoriaAdmin
            {
                IdLicenciaAfectada = idLicencia,
                Accion = accion,
                Detalle = detalle,
                Usuario = usuario,
                Fecha = fecha
            });
        }

        private async Task<List<Licencia>> CargarLicenciasAsync()
            => await _unitOfWork.Repository<Licencia>().Query().AsNoTracking().ToListAsync();

        private async Task<Dictionary<int, PlanLicencia>> CargarPlanesAsync()
            => await _unitOfWork.Repository<PlanLicencia>().Query().AsNoTracking()
                .ToDictionaryAsync(p => p.Id);

        private async Task<Dictionary<int, SuscripcionMercadoPago>> CargarSuscripcionesAsync()
        {
            var suscripciones = await _unitOfWork.Repository<SuscripcionMercadoPago>().Query().AsNoTracking()
                .OrderByDescending(s => s.Id)
                .ToListAsync();
            return suscripciones
                .Where(s => s.IdLicencia.HasValue)
                .GroupBy(s => s.IdLicencia!.Value)
                .ToDictionary(g => g.Key, g => g.First());
        }

        private async Task<Dictionary<int, int>> CargarNotasCountAsync()
        {
            var notas = await _unitOfWork.Repository<NotaLicencia>().Query().AsNoTracking()
                .Where(n => n.IdLicencia.HasValue)
                .Select(n => n.IdLicencia!.Value)
                .ToListAsync();
            return notas.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        }

        private async Task<UsoPorLicencia> CargarUsoAsync()
        {
            var campos = await _unitOfWork.Repository<Campo>().Query().AsNoTracking()
                .Where(c => c.IdLicencia.HasValue).Select(c => c.IdLicencia!.Value).ToListAsync();
            var lotes = await _unitOfWork.Repository<Lote>().Query().AsNoTracking()
                .Where(l => l.IdLicencia.HasValue)
                .Select(l => new { IdLicencia = l.IdLicencia!.Value, l.SuperficieHectareas })
                .ToListAsync();
            var usuarios = await _unitOfWork.Repository<Usuario>().Query().AsNoTracking()
                .Where(u => u.IdLicencia.HasValue).Select(u => u.IdLicencia!.Value).ToListAsync();
            var campanias = await _unitOfWork.Repository<Campania>().Query().AsNoTracking()
                .Where(c => c.IdLicencia.HasValue).Select(c => c.IdLicencia!.Value).ToListAsync();

            return new UsoPorLicencia
            {
                Campos = campos.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count()),
                Lotes = lotes.GroupBy(x => x.IdLicencia).ToDictionary(g => g.Key, g => g.Count()),
                Hectareas = lotes.GroupBy(x => x.IdLicencia).ToDictionary(g => g.Key, g => g.Sum(x => x.SuperficieHectareas ?? 0m)),
                Usuarios = usuarios.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count()),
                Campanias = campanias.GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count())
            };
        }

        private async Task<bool> TienePrimeraLaborAsync(int idLicencia)
        {
            var total = await _unitOfWork.Repository<Siembra>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<Fertilizacion>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<Pulverizacion>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<Riego>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<Monitoreo>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<AnalisisSuelo>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<Cosecha>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<OtraLabor>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            total += await _unitOfWork.Repository<Acopio>().Query().CountAsync(x => x.IdLicencia == idLicencia);
            return total > 0;
        }

        private static bool EsPlan(Licencia licencia, Dictionary<int, PlanLicencia> planes, string codigo)
            => string.Equals(ResolverPlan(licencia, planes).Codigo, codigo, StringComparison.OrdinalIgnoreCase);

        private static PlanInfo ResolverPlan(Licencia licencia, Dictionary<int, PlanLicencia> planes)
        {
            if (licencia.IdPlan.HasValue && planes.TryGetValue(licencia.IdPlan.Value, out var plan))
                return new PlanInfo(plan.Codigo, plan.Nombre, string.Equals(plan.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase));
            if (licencia.EsPlanGratuito)
                return new PlanInfo(PlanLicencia.CodigoGratuito, "Gratuito", true);
            return new PlanInfo("SinPlan", "Sin plan", false);
        }

        private static (string Nivel, string Motivo) CalcularRiesgo(
            Licencia licencia,
            SuscripcionMercadoPago? suscripcion,
            bool esGratuito,
            DateTime ahora)
        {
            if (!licencia.Activo)
                return ("Alto", "Licencia suspendida");
            if (licencia.EsPrueba && licencia.FechaFinPrueba.HasValue)
            {
                var fin = licencia.FechaFinPrueba.Value;
                if (fin <= ahora)
                    return ("Alto", "Prueba vencida");
                if (fin <= ahora.AddDays(3))
                    return ("Alto", "Prueba vence en 3 días o menos");
                if (fin <= ahora.AddDays(7))
                    return ("Medio", "Prueba vence en 7 días o menos");
            }
            if (suscripcion != null)
            {
                if (suscripcion.GraciaHasta.HasValue && suscripcion.GraciaHasta.Value >= ahora
                    && !suscripcion.Estado.Equals("authorized", StringComparison.OrdinalIgnoreCase))
                    return ("Medio", "Suscripción en período de gracia");
                return suscripcion.Estado.ToLowerInvariant() switch
                {
                    "authorized" => ("Bajo", string.Empty),
                    "paused" => ("Medio", "Suscripción pausada"),
                    "pending" => ("Medio", "Pago pendiente"),
                    "cancelled" or "expired" => ("Alto", "Suscripción cancelada o vencida"),
                    _ => ("Bajo", string.Empty)
                };
            }
            return esGratuito ? ("Bajo", string.Empty) : ("Medio", "Sin suscripción activa");
        }

        private static int ContarActivosAlFin(List<Licencia> licencias, DateTime fin)
        {
            return licencias.Count(l => l.RegistrationDate.HasValue && l.RegistrationDate.Value <= fin
                && (l.Activo || (l.ModificationDate.HasValue && l.ModificationDate.Value > fin)));
        }

        private static bool Contiene(string? valor, string texto)
            => !string.IsNullOrEmpty(valor) && valor.Contains(texto, StringComparison.OrdinalIgnoreCase);

        private static AdminNotaDto MapNota(NotaLicencia nota) => new()
        {
            Id = nota.Id,
            Contenido = nota.Contenido,
            Importante = nota.Importante,
            Fecha = nota.RegistrationDate,
            Usuario = nota.RegistrationUser
        };

        private sealed class UsoPorLicencia
        {
            public Dictionary<int, int> Campos { get; init; } = new();
            public Dictionary<int, int> Lotes { get; init; } = new();
            public Dictionary<int, decimal> Hectareas { get; init; } = new();
            public Dictionary<int, int> Usuarios { get; init; } = new();
            public Dictionary<int, int> Campanias { get; init; } = new();
        }

        private sealed record PlanInfo(string Codigo, string Nombre, bool EsGratuito);
    }
}

