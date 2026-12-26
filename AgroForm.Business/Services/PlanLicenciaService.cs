using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Límites server-side de planes comerciales. Los límites se leen del
    /// catálogo global PlanLicencia cuando la licencia tiene IdPlan; las
    /// licencias legacy sin plan usan EsPlanGratuito como fallback (Plan
    /// Gratuito "Campo Único": 1 campo, hasta 200 ha, 10 lotes, 1 usuario,
    /// 1 campaña y 1 PDF de cierre por campaña). Las licencias creadas por
    /// administración o inexistentes sin marca gratuita no tienen estos topes.
    /// Todas las consultas parten de los repositorios con query filters y se
    /// acotan explícitamente a la licencia activa.
    /// </summary>
    public class PlanLicenciaService : IPlanLicenciaService
    {
        public const int MaxCampos = 1;
        public const int MaxLotes = 10;
        // decimal no admite const con seguimiento de cobertura estable en coverlet.
        public static readonly decimal MaxHectareas = 200m;
        public const int MaxUsuarios = 1;
        public const int MaxPdfPorCampania = 1;
        public const int MaxCampanias = 1;

        public const string CodigoLimitePlan = "PLAN_LIMIT";
        public const string CodigoSinLicencia = "NO_LICENSE";

        private const string MensajeNoLicencia = "No hay una licencia activa.";
        private const string MensajeLimiteCampo =
            "El Plan Gratuito permite 1 campo. Actualizá tu plan para agregar más.";
        private const string MensajeLimiteSuperficieCampo =
            "El Plan Gratuito permite hasta 200 ha por campo. Actualizá tu plan para campos más grandes.";
        private const string MensajeLimiteLotes =
            "El Plan Gratuito permite hasta 10 lotes. Actualizá tu plan para agregar más.";
        private const string MensajeLimiteSuperficieLotes =
            "El Plan Gratuito permite hasta 200 ha en total. Actualizá tu plan para ampliar la superficie.";
        private const string MensajeLimiteUsuario =
            "El Plan Gratuito permite 1 usuario. Actualizá tu plan para agregar más.";
        private const string MensajeLimitePdf =
            "El Plan Gratuito permite un PDF de cierre por campaña. Actualizá tu plan para generar más.";
        private const string MensajeLimiteCampania =
            "El Plan Gratuito permite 1 campaña. Actualizá tu plan para agregar más.";
        private const string MensajeCampaniaInexistente =
            "La campaña no existe o no pertenece a su licencia.";
        private const string MensajeSuperficieCampoInvalida =
            "La superficie del campo debe ser mayor a cero.";
        private const string MensajeSuperficieLoteInvalida =
            "La superficie del lote debe ser mayor a cero.";
        private const string MensajeErrorValidacion = "No se pudieron validar los límites del plan.";
        private const string MensajeErrorInfo = "No se pudo obtener la información del plan.";
        private const string MensajeErrorPdf = "No se pudo validar el límite de PDF de cierre.";

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<PlanLicenciaService> _logger;
        private readonly IUserContext _userContext;
        private readonly ITenantScopeAccessor? _tenantAccessor;

        public PlanLicenciaService(
            IUnitOfWork unitOfWork,
            ILogger<PlanLicenciaService> logger,
            IUserContext userContext,
            ITenantScopeAccessor? tenantAccessor = null)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _tenantAccessor = tenantAccessor;
        }

        public Task<OperationResult> ValidarCreacionCampoAsync(Campo campo)
            => ValidarCreacionCamposAsync(new[] { campo });

        public async Task<OperationResult> ValidarCreacionCamposAsync(IReadOnlyCollection<Campo> campos)
        {
            var superficies = ValidarSuperficiesCampos(campos);
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarCreacionCamposAsync),
                (limites, idLicencia) => ValidarCreacionCamposInternoAsync(limites, idLicencia, campos));
        }

        public async Task<OperationResult> ValidarActualizacionCampoAsync(Campo campo)
        {
            var superficies = ValidarSuperficiesCampos(new[] { campo });
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionCampoAsync),
                (limites, idLicencia) => ValidarActualizacionCampoInternoAsync(limites, idLicencia, campo));
        }

        public async Task<OperationResult> ValidarActualizacionCamposAsync(IReadOnlyCollection<Campo> campos)
        {
            var superficies = ValidarSuperficiesCampos(campos);
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionCamposAsync),
                (limites, idLicencia) => ValidarActualizacionCamposInternoAsync(limites, idLicencia, campos));
        }

        public Task<OperationResult> ValidarCreacionLoteAsync(Lote lote)
            => ValidarCreacionLotesAsync(new[] { lote });

        public async Task<OperationResult> ValidarCreacionLotesAsync(IReadOnlyCollection<Lote> lotes)
        {
            var superficies = ValidarSuperficiesLotes(lotes);
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarCreacionLotesAsync),
                (limites, idLicencia) => ValidarCreacionLotesInternoAsync(limites, idLicencia, lotes));
        }

        public async Task<OperationResult> ValidarActualizacionLoteAsync(Lote lote)
        {
            var superficies = ValidarSuperficiesLotes(new[] { lote });
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionLoteAsync),
                (limites, idLicencia) => ValidarActualizacionLoteInternoAsync(limites, idLicencia, lote));
        }

        public async Task<OperationResult> ValidarActualizacionLotesAsync(IReadOnlyCollection<Lote> lotes)
        {
            var superficies = ValidarSuperficiesLotes(lotes);
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionLotesAsync),
                (limites, idLicencia) => ValidarActualizacionLotesInternoAsync(limites, idLicencia, lotes));
        }

        public Task<OperationResult> ValidarCreacionUsuarioAsync(Usuario usuario)
            => ValidarCreacionUsuariosAsync(new[] { usuario });

        public Task<OperationResult> ValidarCreacionUsuariosAsync(IReadOnlyCollection<Usuario> usuarios)
        {
            if (usuarios == null || usuarios.Any(u => u == null))
            {
                return Task.FromResult(OperationResult.Failure(
                    "La lista de usuarios contiene un elemento inválido.", "VALIDATION_ERROR"));
            }

            return EjecutarValidacionAsync(
                nameof(ValidarCreacionUsuariosAsync),
                (limites, idLicencia) => ValidarCreacionUsuariosInternoAsync(limites, idLicencia, usuarios));
        }

        public Task<OperationResult> ValidarCreacionCampaniaAsync(Campania campania)
            => ValidarCreacionCampaniasAsync(new[] { campania });

        public Task<OperationResult> ValidarCreacionCampaniasAsync(IReadOnlyCollection<Campania> campanias)
        {
            if (campanias == null || campanias.Any(c => c == null))
            {
                return Task.FromResult(OperationResult.Failure(
                    "La lista de campañas contiene un elemento inválido.", "VALIDATION_ERROR"));
            }

            return EjecutarValidacionAsync(
                nameof(ValidarCreacionCampaniasAsync),
                (limites, idLicencia) => ValidarCreacionCampaniasInternoAsync(limites, idLicencia, campanias));
        }

        public async Task<OperationResult> ValidarCamposDeLotesAsync(IReadOnlyCollection<Lote> lotes)
        {
            try
            {
                if (lotes == null || lotes.Any(l => l == null))
                {
                    return OperationResult.Failure(
                        "La lista de lotes contiene un elemento inválido.", "VALIDATION_ERROR");
                }

                var idsCampos = lotes.Select(l => l.IdCampo).Distinct().ToList();
                if (idsCampos.Any(id => id <= 0))
                {
                    return OperationResult.Failure(
                        "El campo del lote no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                }

                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult.Failure(MensajeNoLicencia, CodigoSinLicencia);

                var existentes = await _unitOfWork.Repository<Campo>().Query()
                    .Where(c => c.IdLicencia == idLicencia.Value && idsCampos.Contains(c.Id))
                    .Select(c => c.Id)
                    .ToListAsync();

                if (existentes.Count != idsCampos.Count)
                {
                    return OperationResult.Failure(
                        "El campo del lote no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar los campos de los lotes");
                return OperationResult.Failure(
                    "No se pudieron validar los campos de los lotes.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> ValidarPdfCierreCampaniaAsync(int idCampania)
        {
            try
            {
                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult.Failure(MensajeNoLicencia, CodigoSinLicencia);

                var campaniaExiste = await _unitOfWork.Repository<Campania>().Query()
                    .AnyAsync(c => c.Id == idCampania && c.IdLicencia == idLicencia.Value);
                if (!campaniaExiste)
                    return OperationResult.Failure(MensajeCampaniaInexistente, "NOT_FOUND");

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value);
                var limites = await ObtenerLimitesAsync(licencia);
                if (!limites.MaxPdfPorCampania.HasValue)
                    return OperationResult.SuccessResult();

                // El modelo uno a uno y el índice único UX_ReporteCierreCampania_IdCampania
                // garantizan un único cierre por campaña; regenerarlo reemplaza el existente.
                // Esta comprobación defensiva rechaza datos duplicados históricos.
                var reportes = await _unitOfWork.Repository<ReporteCierreCampania>().Query()
                    .CountAsync(r => r.IdLicencia == idLicencia.Value && r.IdCampania == idCampania);
                if (reportes > limites.MaxPdfPorCampania.Value)
                    return OperationResult.Failure(MensajeLimitePdf, CodigoLimitePlan);

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar el límite de PDF de cierre para la campaña {IdCampania}", idCampania);
                return OperationResult.Failure(MensajeErrorPdf, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PlanLicenciaDto>> ObtenerInfoPlanAsync()
        {
            try
            {
                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult<PlanLicenciaDto>.Failure(MensajeNoLicencia, CodigoSinLicencia);

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value);
                var limites = await ObtenerLimitesAsync(licencia);

                var superficiesLotes = await _unitOfWork.Repository<Lote>().Query()
                    .Where(l => l.IdLicencia == idLicencia.Value)
                    .Select(l => l.SuperficieHectareas)
                    .ToListAsync();

                var dto = new PlanLicenciaDto
                {
                    EsPlanGratuito = limites.EsPlanGratuito,
                    PlanCodigo = limites.PlanCodigo,
                    PlanNombre = limites.PlanNombre,
                    PrecioMensual = limites.PrecioMensual,
                    PeriodicidadMeses = limites.PeriodicidadMeses,
                    PermiteMarcaAsesor = limites.PermiteMarcaAsesor,
                    PermiteSatelite = limites.PermiteSatelite,
                    PermiteIA = limites.PermiteIA,
                    PermiteWhatsApp = limites.PermiteWhatsApp,
                    CupoWhatsAppMes = limites.CupoWhatsAppMes,
                    CupoIAMes = limites.CupoIAMes,
                    MaxCampos = limites.MaxCampos ?? 0,
                    MaxLotes = limites.MaxLotes ?? 0,
                    MaxHectareas = limites.MaxHectareas ?? 0m,
                    MaxUsuarios = limites.MaxUsuarios ?? 0,
                    MaxCampanias = limites.MaxCampanias ?? 0,
                    MaxPdfPorCampania = limites.MaxPdfPorCampania ?? 0,
                    CamposActuales = await _unitOfWork.Repository<Campo>().Query()
                        .CountAsync(c => c.IdLicencia == idLicencia.Value),
                    LotesActuales = superficiesLotes.Count,
                    HectareasActuales = superficiesLotes.Sum(s => s ?? 0m),
                    UsuariosActuales = await _unitOfWork.Repository<Usuario>().Query()
                        .CountAsync(u => u.IdLicencia == idLicencia.Value),
                    CampaniasActuales = await _unitOfWork.Repository<Campania>().Query()
                        .CountAsync(c => c.IdLicencia == idLicencia.Value)
                };

                return OperationResult<PlanLicenciaDto>.SuccessResult(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la información del plan de la licencia activa");
                return OperationResult<PlanLicenciaDto>.Failure(MensajeErrorInfo, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<PlanLicencia>>> GetAllPlanesAsync()
        {
            try
            {
                var planes = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .OrderBy(p => p.Orden)
                    .ThenBy(p => p.Nombre)
                    .ToListAsync();
                return OperationResult<List<PlanLicencia>>.SuccessResult(planes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los planes comerciales");
                return OperationResult<List<PlanLicencia>>.Failure("No se pudieron obtener los planes.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PlanLicencia>> GetPlanByIdAsync(int id)
        {
            try
            {
                var plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == id);
                return plan == null
                    ? OperationResult<PlanLicencia>.Failure("El plan no existe.", "NOT_FOUND")
                    : OperationResult<PlanLicencia>.SuccessResult(plan);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el plan {Id}", id);
                return OperationResult<PlanLicencia>.Failure("No se pudo obtener el plan.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PlanLicencia>> CreatePlanAsync(PlanLicencia plan)
        {
            if (plan == null)
                return OperationResult<PlanLicencia>.Failure("Los datos del plan son inválidos.", "VALIDATION_ERROR");
            try
            {
                using var scope = _userContext.IsSuperAdmin ? _tenantAccessor?.BeginSystemScope("alta de plan") : null;
                var repo = _unitOfWork.Repository<PlanLicencia>();
                var codigo = (plan.Codigo ?? string.Empty).Trim();
                var nombre = (plan.Nombre ?? string.Empty).Trim();
                if (codigo.Length == 0 || nombre.Length == 0)
                    return OperationResult<PlanLicencia>.Failure("El código y el nombre del plan son obligatorios.", "VALIDATION_ERROR");
                if (plan.PrecioMensual < 0)
                    return OperationResult<PlanLicencia>.Failure("El precio del plan no puede ser negativo.", "VALIDATION_ERROR");
                if (plan.CupoWhatsAppMes < 0 || plan.CupoIAMes < 0)
                    return OperationResult<PlanLicencia>.Failure("Los cupos mensuales no pueden ser negativos.", "VALIDATION_ERROR");
                if (await repo.Query().AnyAsync(p => p.Codigo == codigo))
                    return OperationResult<PlanLicencia>.Failure("Ya existe un plan con ese código.", "VALIDATION_ERROR");

                plan.Id = 0;
                plan.Codigo = codigo;
                plan.Nombre = nombre;
                plan.PeriodicidadMeses = plan.PeriodicidadMeses <= 0 ? 1 : plan.PeriodicidadMeses;
                plan.DiasPrueba = plan.DiasPrueba < 0 ? 0 : plan.DiasPrueba;
                plan.RegistrationDate = TimeHelper.GetArgentinaTime();
                plan.RegistrationUser = _userContext.UserName;
                await repo.AddAsync(plan);
                await AgregarAuditoriaPlanAsync(
                    null,
                    "Plan creado",
                    $"Código {plan.Codigo}; nombre {plan.Nombre}; precio {plan.PrecioMensual}; periodicidad {plan.PeriodicidadMeses} mes(es); satelite={plan.PermiteSatelite}; ia={plan.PermiteIA}; whatsapp={plan.PermiteWhatsApp}; cupoWhatsApp={plan.CupoWhatsAppMes}; cupoIA={plan.CupoIAMes}.",
                    plan.RegistrationDate.Value);
                await _unitOfWork.SaveAsync();
                return OperationResult<PlanLicencia>.SuccessResult(plan);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear el plan comercial");
                return OperationResult<PlanLicencia>.Failure("No se pudo crear el plan.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PlanLicencia>> UpdatePlanAsync(PlanLicencia plan)
        {
            if (plan == null)
                return OperationResult<PlanLicencia>.Failure("Los datos del plan son inválidos.", "VALIDATION_ERROR");
            try
            {
                using var scope = _userContext.IsSuperAdmin ? _tenantAccessor?.BeginSystemScope("edición de plan") : null;
                var repo = _unitOfWork.Repository<PlanLicencia>();
                var original = await repo.Query().FirstOrDefaultAsync(p => p.Id == plan.Id);
                if (original == null)
                    return OperationResult<PlanLicencia>.Failure("El plan no existe.", "NOT_FOUND");

                var nombre = (plan.Nombre ?? string.Empty).Trim();
                if (nombre.Length == 0)
                    return OperationResult<PlanLicencia>.Failure("El nombre del plan es obligatorio.", "VALIDATION_ERROR");
                if (plan.PrecioMensual < 0)
                    return OperationResult<PlanLicencia>.Failure("El precio del plan no puede ser negativo.", "VALIDATION_ERROR");
                if (plan.CupoWhatsAppMes < 0 || plan.CupoIAMes < 0)
                    return OperationResult<PlanLicencia>.Failure("Los cupos mensuales no pueden ser negativos.", "VALIDATION_ERROR");

                original.Nombre = nombre;
                original.Descripcion = plan.Descripcion;
                original.PrecioMensual = plan.PrecioMensual;
                original.PeriodicidadMeses = plan.PeriodicidadMeses <= 0 ? 1 : plan.PeriodicidadMeses;
                original.DiasPrueba = plan.DiasPrueba < 0 ? 0 : plan.DiasPrueba;
                original.MaxCampos = plan.MaxCampos;
                original.MaxHectareas = plan.MaxHectareas;
                original.MaxLotes = plan.MaxLotes;
                original.MaxUsuarios = plan.MaxUsuarios;
                original.MaxCampanias = plan.MaxCampanias;
                original.MaxPdfPorCampania = plan.MaxPdfPorCampania;
                original.PermiteMarcaAsesor = plan.PermiteMarcaAsesor;
                original.PermiteSatelite = plan.PermiteSatelite;
                original.PermiteIA = plan.PermiteIA;
                original.PermiteWhatsApp = plan.PermiteWhatsApp;
                original.CupoWhatsAppMes = plan.CupoWhatsAppMes;
                original.CupoIAMes = plan.CupoIAMes;
                original.Activo = plan.Activo;
                original.Orden = plan.Orden;
                original.MercadoPagoPreapprovalPlanId = plan.MercadoPagoPreapprovalPlanId;
                original.ModificationDate = TimeHelper.GetArgentinaTime();
                original.ModificationUser = _userContext.UserName;

                await AgregarAuditoriaPlanAsync(
                    null,
                    "Plan actualizado",
                    $"Plan {original.Id} ({original.Codigo}): precio {original.PrecioMensual}; límites campos={original.MaxCampos}, ha={original.MaxHectareas}, lotes={original.MaxLotes}, usuarios={original.MaxUsuarios}, campañas={original.MaxCampanias}, pdf={original.MaxPdfPorCampania}, marca={original.PermiteMarcaAsesor}, satelite={original.PermiteSatelite}, ia={original.PermiteIA}, whatsapp={original.PermiteWhatsApp}, cupoWhatsApp={original.CupoWhatsAppMes}, cupoIA={original.CupoIAMes}, activo={original.Activo}.",
                    original.ModificationDate.Value);
                await _unitOfWork.SaveAsync();
                return OperationResult<PlanLicencia>.SuccessResult(original);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar el plan {Id}", plan.Id);
                return OperationResult<PlanLicencia>.Failure("No se pudo actualizar el plan.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> DeactivatePlanAsync(int id)
        {
            try
            {
                using var scope = _userContext.IsSuperAdmin ? _tenantAccessor?.BeginSystemScope("baja lógica de plan") : null;
                var repo = _unitOfWork.Repository<PlanLicencia>();
                var plan = await repo.Query().FirstOrDefaultAsync(p => p.Id == id);
                if (plan == null)
                    return OperationResult.Failure("El plan no existe.", "NOT_FOUND");
                if (string.Equals(plan.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failure("El plan Gratuito no se puede desactivar.", "VALIDATION_ERROR");

                plan.Activo = false;
                plan.ModificationDate = TimeHelper.GetArgentinaTime();
                plan.ModificationUser = _userContext.UserName;
                await AgregarAuditoriaPlanAsync(
                    null,
                    "Plan desactivado",
                    $"Plan {plan.Id} ({plan.Codigo}) desactivado.",
                    plan.ModificationDate.Value);
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al desactivar el plan {Id}", id);
                return OperationResult.Failure("No se pudo desactivar el plan.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> CambiarPlanLicenciaAsync(int idLicencia, int idPlan)
        {
            try
            {
                using var scope = _userContext.IsSuperAdmin ? _tenantAccessor?.BeginSystemScope("cambio de plan de licencia") : null;
                var plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == idPlan && p.Activo);
                if (plan == null)
                    return OperationResult.Failure("El plan no existe o está inactivo.", "NOT_FOUND");

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia);
                if (licencia == null)
                    return OperationResult.Failure("La licencia no existe.", "NOT_FOUND");

                licencia.IdPlan = plan.Id;
                licencia.EsPlanGratuito = string.Equals(plan.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase);
                var ahora = TimeHelper.GetArgentinaTime();
                if (licencia.EsPrueba && !licencia.FechaFinPrueba.HasValue && plan.DiasPrueba > 0)
                    licencia.FechaFinPrueba = ahora.AddDays(plan.DiasPrueba);
                licencia.ModificationDate = ahora;
                licencia.ModificationUser = _userContext.UserName;
                await AgregarAuditoriaPlanAsync(
                    licencia.Id,
                    "Plan de licencia cambiado",
                    $"Licencia {licencia.Id} asignada al plan {plan.Id} ({plan.Codigo}).",
                    ahora);
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cambiar la licencia {IdLicencia} al plan {IdPlan}", idLicencia, idPlan);
                return OperationResult.Failure("No se pudo cambiar el plan de la licencia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<PlanLicencia>> ObtenerPlanLicenciaAsync(int idLicencia)
        {
            try
            {
                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia);
                if (licencia?.IdPlan == null)
                    return OperationResult<PlanLicencia>.Failure("La licencia no tiene plan asignado.", "NOT_FOUND");
                return await GetPlanByIdAsync(licencia.IdPlan.Value);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el plan de la licencia {IdLicencia}", idLicencia);
                return OperationResult<PlanLicencia>.Failure("No se pudo obtener el plan de la licencia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<bool>> PermiteSateliteAsync(int idLicencia)
        {
            try
            {
                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia);
                var permite = await PlanCapacidades.PermiteSateliteAsync(_unitOfWork, licencia);
                return OperationResult<bool>.SuccessResult(permite);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar la capacidad satelital de la licencia {IdLicencia}", idLicencia);
                return OperationResult<bool>.Failure(
                    "No se pudo validar la capacidad satelital del plan.", "DATABASE_ERROR");
            }
        }

        private async Task AgregarAuditoriaPlanAsync(
            int? idLicenciaAfectada,
            string accion,
            string detalle,
            DateTime fecha)
        {
            await _unitOfWork.Repository<AuditoriaAdmin>().AddAsync(new AuditoriaAdmin
            {
                IdLicenciaAfectada = idLicenciaAfectada,
                Accion = accion,
                Detalle = detalle,
                Usuario = string.IsNullOrWhiteSpace(_userContext.UserName) ? "sistema" : _userContext.UserName,
                Fecha = fecha
            });
        }

        private async Task<PlanLimites> ObtenerLimitesAsync(Licencia? licencia)
        {
            if (licencia == null)
                return PlanLimites.SinLimites();

            if (licencia.IdPlan.HasValue)
            {
                var plan = await _unitOfWork.Repository<PlanLicencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == licencia.IdPlan.Value);
                if (plan != null)
                {
                    return new PlanLimites
                    {
                        EsPlanGratuito = string.Equals(plan.Codigo, PlanLicencia.CodigoGratuito, StringComparison.OrdinalIgnoreCase),
                        PlanCodigo = plan.Codigo,
                        PlanNombre = plan.Nombre,
                        PrecioMensual = plan.PrecioMensual,
                        PeriodicidadMeses = plan.PeriodicidadMeses,
                        PermiteMarcaAsesor = plan.PermiteMarcaAsesor,
                        PermiteSatelite = plan.PermiteSatelite,
                        PermiteIA = plan.PermiteIA,
                        PermiteWhatsApp = plan.PermiteWhatsApp,
                        CupoWhatsAppMes = plan.CupoWhatsAppMes,
                        CupoIAMes = plan.CupoIAMes,
                        MaxCampos = plan.MaxCampos,
                        MaxHectareas = plan.MaxHectareas,
                        MaxLotes = plan.MaxLotes,
                        MaxUsuarios = plan.MaxUsuarios,
                        MaxCampanias = plan.MaxCampanias,
                        MaxPdfPorCampania = plan.MaxPdfPorCampania
                    };
                }
            }

            if (licencia.EsPlanGratuito)
            {
                return new PlanLimites
                {
                    EsPlanGratuito = true,
                    PlanCodigo = PlanLicencia.CodigoGratuito,
                    PlanNombre = "Gratuito",
                    PrecioMensual = 0,
                    PeriodicidadMeses = 1,
                    PermiteMarcaAsesor = false,
                    PermiteSatelite = false,
                    PermiteIA = false,
                    PermiteWhatsApp = false,
                    CupoWhatsAppMes = 0,
                    CupoIAMes = 0,
                    MaxCampos = MaxCampos,
                    MaxHectareas = MaxHectareas,
                    MaxLotes = MaxLotes,
                    MaxUsuarios = MaxUsuarios,
                    MaxCampanias = MaxCampanias,
                    MaxPdfPorCampania = MaxPdfPorCampania
                };
            }

            return PlanLimites.SinLimites();
        }

        private async Task<OperationResult> EjecutarValidacionAsync(
            string operacion,
            Func<PlanLimites, int, Task<OperationResult>> validar)
        {
            try
            {
                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult.Failure(MensajeNoLicencia, CodigoSinLicencia);

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value);
                var limites = await ObtenerLimitesAsync(licencia);
                if (!limites.TieneLimites)
                    return OperationResult.SuccessResult();

                return await validar(limites, idLicencia.Value);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar los límites del plan en {Operacion}", operacion);
                return OperationResult.Failure(MensajeErrorValidacion, "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult> ValidarCreacionCamposInternoAsync(
            PlanLimites limites,
            int idLicencia,
            IReadOnlyCollection<Campo> campos)
        {
            if (limites.MaxCampos.HasValue)
            {
                var existentes = await _unitOfWork.Repository<Campo>().Query()
                    .CountAsync(c => c.IdLicencia == idLicencia);
                if (existentes + campos.Count > limites.MaxCampos.Value)
                    return OperationResult.Failure(MensajeLimiteCampo, CodigoLimitePlan);
            }

            if (limites.MaxHectareas.HasValue)
            {
                foreach (var campo in campos)
                {
                    if (campo.SuperficieHectareas.HasValue && campo.SuperficieHectareas.Value > limites.MaxHectareas.Value)
                        return OperationResult.Failure(MensajeLimiteSuperficieCampo, CodigoLimitePlan);
                }
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionCampoInternoAsync(
            PlanLimites limites,
            int idLicencia,
            Campo campo)
        {
            var existe = await _unitOfWork.Repository<Campo>().Query()
                .AnyAsync(c => c.Id == campo.Id && c.IdLicencia == idLicencia);
            if (!existe)
                return OperationResult.SuccessResult();

            if (limites.MaxHectareas.HasValue
                && campo.SuperficieHectareas.HasValue
                && campo.SuperficieHectareas.Value > limites.MaxHectareas.Value)
                return OperationResult.Failure(MensajeLimiteSuperficieCampo, CodigoLimitePlan);

            if (limites.MaxCampos.HasValue)
            {
                var otros = await _unitOfWork.Repository<Campo>().Query()
                    .CountAsync(c => c.IdLicencia == idLicencia && c.Id != campo.Id);
                if (otros >= limites.MaxCampos.Value)
                    return OperationResult.Failure(MensajeLimiteCampo, CodigoLimitePlan);
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionCamposInternoAsync(
            PlanLimites limites,
            int idLicencia,
            IReadOnlyCollection<Campo> campos)
        {
            if (limites.MaxCampos.HasValue)
            {
                var existentes = await _unitOfWork.Repository<Campo>().Query()
                    .CountAsync(c => c.IdLicencia == idLicencia);
                if (existentes > limites.MaxCampos.Value)
                    return OperationResult.Failure(MensajeLimiteCampo, CodigoLimitePlan);
            }

            if (limites.MaxHectareas.HasValue)
            {
                foreach (var campo in campos)
                {
                    if (campo.SuperficieHectareas.HasValue && campo.SuperficieHectareas.Value > limites.MaxHectareas.Value)
                        return OperationResult.Failure(MensajeLimiteSuperficieCampo, CodigoLimitePlan);
                }
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarCreacionLotesInternoAsync(
            PlanLimites limites,
            int idLicencia,
            IReadOnlyCollection<Lote> lotes)
        {
            var superficiesExistentes = await _unitOfWork.Repository<Lote>().Query()
                .Where(l => l.IdLicencia == idLicencia)
                .Select(l => l.SuperficieHectareas)
                .ToListAsync();

            if (limites.MaxLotes.HasValue
                && superficiesExistentes.Count + lotes.Count > limites.MaxLotes.Value)
                return OperationResult.Failure(MensajeLimiteLotes, CodigoLimitePlan);

            if (limites.MaxHectareas.HasValue)
            {
                var superficieTotal = superficiesExistentes.Sum(s => s ?? 0m)
                    + lotes.Sum(l => l.SuperficieHectareas ?? 0m);
                if (superficieTotal > limites.MaxHectareas.Value)
                    return OperationResult.Failure(MensajeLimiteSuperficieLotes, CodigoLimitePlan);
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionLoteInternoAsync(
            PlanLimites limites,
            int idLicencia,
            Lote lote)
        {
            var existe = await _unitOfWork.Repository<Lote>().Query()
                .AnyAsync(l => l.Id == lote.Id && l.IdLicencia == idLicencia);
            if (!existe)
                return OperationResult.SuccessResult();

            var superficiesOtros = await _unitOfWork.Repository<Lote>().Query()
                .Where(l => l.IdLicencia == idLicencia && l.Id != lote.Id)
                .Select(l => l.SuperficieHectareas)
                .ToListAsync();

            if (limites.MaxLotes.HasValue
                && superficiesOtros.Count + 1 > limites.MaxLotes.Value)
                return OperationResult.Failure(MensajeLimiteLotes, CodigoLimitePlan);

            if (limites.MaxHectareas.HasValue)
            {
                var superficieTotal = superficiesOtros.Sum(s => s ?? 0m)
                    + (lote.SuperficieHectareas ?? 0m);
                if (superficieTotal > limites.MaxHectareas.Value)
                    return OperationResult.Failure(MensajeLimiteSuperficieLotes, CodigoLimitePlan);
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionLotesInternoAsync(
            PlanLimites limites,
            int idLicencia,
            IReadOnlyCollection<Lote> lotes)
        {
            var existentes = await _unitOfWork.Repository<Lote>().Query()
                .Where(l => l.IdLicencia == idLicencia)
                .Select(l => new { l.Id, l.SuperficieHectareas })
                .ToListAsync();

            if (limites.MaxLotes.HasValue && existentes.Count > limites.MaxLotes.Value)
                return OperationResult.Failure(MensajeLimiteLotes, CodigoLimitePlan);

            var idsActualizados = lotes.Select(l => l.Id).Distinct().ToList();
            var idsExistentes = existentes
                .Where(e => idsActualizados.Contains(e.Id))
                .Select(e => e.Id)
                .ToHashSet();
            if (idsExistentes.Count == 0)
                return OperationResult.SuccessResult();

            if (limites.MaxHectareas.HasValue)
            {
                var superficieOtros = existentes
                    .Where(e => !idsExistentes.Contains(e.Id))
                    .Sum(e => e.SuperficieHectareas ?? 0m);
                var superficieActualizada = lotes
                    .Where(l => idsExistentes.Contains(l.Id))
                    .GroupBy(l => l.Id)
                    .Sum(g => g.Last().SuperficieHectareas ?? 0m);
                if (superficieOtros + superficieActualizada > limites.MaxHectareas.Value)
                    return OperationResult.Failure(MensajeLimiteSuperficieLotes, CodigoLimitePlan);
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarCreacionUsuariosInternoAsync(
            PlanLimites limites,
            int idLicencia,
            IReadOnlyCollection<Usuario> usuarios)
        {
            if (!limites.MaxUsuarios.HasValue)
                return OperationResult.SuccessResult();

            // Se cuentan todos los usuarios de la licencia (activos o inactivos):
            // desactivar un usuario no habilita crear otro en el Plan Gratuito.
            var existentes = await _unitOfWork.Repository<Usuario>().Query()
                .CountAsync(u => u.IdLicencia == idLicencia);
            if (existentes + usuarios.Count > limites.MaxUsuarios.Value)
                return OperationResult.Failure(MensajeLimiteUsuario, CodigoLimitePlan);

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarCreacionCampaniasInternoAsync(
            PlanLimites limites,
            int idLicencia,
            IReadOnlyCollection<Campania> campanias)
        {
            if (!limites.MaxCampanias.HasValue)
                return OperationResult.SuccessResult();

            var existentes = await _unitOfWork.Repository<Campania>().Query()
                .CountAsync(c => c.IdLicencia == idLicencia);
            if (existentes + campanias.Count > limites.MaxCampanias.Value)
                return OperationResult.Failure(MensajeLimiteCampania, CodigoLimitePlan);

            return OperationResult.SuccessResult();
        }

        private static OperationResult ValidarSuperficiesCampos(IReadOnlyCollection<Campo>? campos)
        {
            if (campos == null || campos.Any(c => c == null))
                return OperationResult.Failure(
                    "La lista de campos contiene un elemento inválido.", "VALIDATION_ERROR");

            foreach (var campo in campos)
            {
                if (campo.SuperficieHectareas.HasValue && campo.SuperficieHectareas.Value <= 0m)
                    return OperationResult.Failure(MensajeSuperficieCampoInvalida, "VALIDATION_ERROR");
            }

            return OperationResult.SuccessResult();
        }

        private static OperationResult ValidarSuperficiesLotes(IReadOnlyCollection<Lote>? lotes)
        {
            if (lotes == null || lotes.Any(l => l == null))
                return OperationResult.Failure(
                    "La lista de lotes contiene un elemento inválido.", "VALIDATION_ERROR");

            foreach (var lote in lotes)
            {
                if (lote.SuperficieHectareas.HasValue && lote.SuperficieHectareas.Value <= 0m)
                    return OperationResult.Failure(MensajeSuperficieLoteInvalida, "VALIDATION_ERROR");
            }

            return OperationResult.SuccessResult();
        }

        private sealed class PlanLimites
        {
            public bool EsPlanGratuito { get; init; }
            public string? PlanCodigo { get; init; }
            public string? PlanNombre { get; init; }
            public decimal PrecioMensual { get; init; }
            public int PeriodicidadMeses { get; init; } = 1;
            public bool PermiteMarcaAsesor { get; init; }
            public bool PermiteSatelite { get; init; }
            public bool PermiteIA { get; init; }
            public bool PermiteWhatsApp { get; init; }
            public int? CupoWhatsAppMes { get; init; }
            public int? CupoIAMes { get; init; }
            public int? MaxCampos { get; init; }
            public decimal? MaxHectareas { get; init; }
            public int? MaxLotes { get; init; }
            public int? MaxUsuarios { get; init; }
            public int? MaxCampanias { get; init; }
            public int? MaxPdfPorCampania { get; init; }

            public bool TieneLimites =>
                MaxCampos.HasValue
                || MaxHectareas.HasValue
                || MaxLotes.HasValue
                || MaxUsuarios.HasValue
                || MaxCampanias.HasValue
                || MaxPdfPorCampania.HasValue;

            public static PlanLimites SinLimites() => new();
        }
    }
}
