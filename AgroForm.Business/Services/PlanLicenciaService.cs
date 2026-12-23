using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Límites server-side del Plan Gratuito "Campo Único": 1 campo, hasta 200 ha
    /// o 10 lotes, 1 usuario y un PDF de cierre por campaña. La restricción se
    /// aplica sólo a licencias con <c>EsPlanGratuito = true</c>; las licencias
    /// creadas por administración o inexistentes no se asumen gratuitas (el
    /// write guard, los query filters y RLS siguen siendo la barrera de tenancy).
    /// Todas las consultas parten de los repositorios con query filters y se
    /// acotan explícitamente a la licencia activa para seguir siendo seguras
    /// incluso dentro de un scope de sistema.
    /// </summary>
    public class PlanLicenciaService : IPlanLicenciaService
    {
        public const int MaxCampos = 1;
        public const int MaxLotes = 10;
        // decimal no admite const con seguimiento de cobertura estable en coverlet.
        public static readonly decimal MaxHectareas = 200m;
        public const int MaxUsuarios = 1;
        public const int MaxPdfPorCampania = 1;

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

        public PlanLicenciaService(
            IUnitOfWork unitOfWork,
            ILogger<PlanLicenciaService> logger,
            IUserContext userContext)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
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
                idLicencia => ValidarCreacionCamposInternoAsync(idLicencia, campos));
        }

        public async Task<OperationResult> ValidarActualizacionCampoAsync(Campo campo)
        {
            var superficies = ValidarSuperficiesCampos(new[] { campo });
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionCampoAsync),
                idLicencia => ValidarActualizacionCampoInternoAsync(idLicencia, campo));
        }

        public async Task<OperationResult> ValidarActualizacionCamposAsync(IReadOnlyCollection<Campo> campos)
        {
            var superficies = ValidarSuperficiesCampos(campos);
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionCamposAsync),
                idLicencia => ValidarActualizacionCamposInternoAsync(idLicencia, campos));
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
                idLicencia => ValidarCreacionLotesInternoAsync(idLicencia, lotes));
        }

        public async Task<OperationResult> ValidarActualizacionLoteAsync(Lote lote)
        {
            var superficies = ValidarSuperficiesLotes(new[] { lote });
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionLoteAsync),
                idLicencia => ValidarActualizacionLoteInternoAsync(idLicencia, lote));
        }

        public async Task<OperationResult> ValidarActualizacionLotesAsync(IReadOnlyCollection<Lote> lotes)
        {
            var superficies = ValidarSuperficiesLotes(lotes);
            if (!superficies.Success)
                return superficies;

            return await EjecutarValidacionAsync(
                nameof(ValidarActualizacionLotesAsync),
                idLicencia => ValidarActualizacionLotesInternoAsync(idLicencia, lotes));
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
                idLicencia => ValidarCreacionUsuariosInternoAsync(idLicencia, usuarios));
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
                if (licencia?.EsPlanGratuito != true)
                    return OperationResult.SuccessResult();

                // El modelo uno a uno y el índice único UX_ReporteCierreCampania_IdCampania
                // garantizan un único cierre por campaña; regenerarlo reemplaza el existente.
                // Esta comprobación defensiva rechaza datos duplicados históricos.
                var reportes = await _unitOfWork.Repository<ReporteCierreCampania>().Query()
                    .CountAsync(r => r.IdLicencia == idLicencia.Value && r.IdCampania == idCampania);
                if (reportes > MaxPdfPorCampania)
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

                var superficiesLotes = await _unitOfWork.Repository<Lote>().Query()
                    .Where(l => l.IdLicencia == idLicencia.Value)
                    .Select(l => l.SuperficieHectareas)
                    .ToListAsync();

                var dto = new PlanLicenciaDto
                {
                    EsPlanGratuito = licencia?.EsPlanGratuito == true,
                    MaxCampos = MaxCampos,
                    MaxLotes = MaxLotes,
                    MaxHectareas = MaxHectareas,
                    MaxUsuarios = MaxUsuarios,
                    MaxPdfPorCampania = MaxPdfPorCampania,
                    CamposActuales = await _unitOfWork.Repository<Campo>().Query()
                        .CountAsync(c => c.IdLicencia == idLicencia.Value),
                    LotesActuales = superficiesLotes.Count,
                    HectareasActuales = superficiesLotes.Sum(s => s ?? 0m),
                    UsuariosActuales = await _unitOfWork.Repository<Usuario>().Query()
                        .CountAsync(u => u.IdLicencia == idLicencia.Value)
                };

                return OperationResult<PlanLicenciaDto>.SuccessResult(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener la información del plan de la licencia activa");
                return OperationResult<PlanLicenciaDto>.Failure(MensajeErrorInfo, "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult> EjecutarValidacionAsync(
            string operacion,
            Func<int, Task<OperationResult>> validar)
        {
            try
            {
                var idLicencia = _userContext.IdLicencia;
                if (!idLicencia.HasValue)
                    return OperationResult.Failure(MensajeNoLicencia, CodigoSinLicencia);

                var licencia = await _unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia.Value);
                if (licencia?.EsPlanGratuito != true)
                    return OperationResult.SuccessResult();

                return await validar(idLicencia.Value);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar los límites del plan en {Operacion}", operacion);
                return OperationResult.Failure(MensajeErrorValidacion, "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult> ValidarCreacionCamposInternoAsync(
            int idLicencia,
            IReadOnlyCollection<Campo> campos)
        {
            var existentes = await _unitOfWork.Repository<Campo>().Query()
                .CountAsync(c => c.IdLicencia == idLicencia);
            if (existentes + campos.Count > MaxCampos)
                return OperationResult.Failure(MensajeLimiteCampo, CodigoLimitePlan);

            foreach (var campo in campos)
            {
                if (campo.SuperficieHectareas > MaxHectareas)
                    return OperationResult.Failure(MensajeLimiteSuperficieCampo, CodigoLimitePlan);
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionCampoInternoAsync(
            int idLicencia,
            Campo campo)
        {
            var existe = await _unitOfWork.Repository<Campo>().Query()
                .AnyAsync(c => c.Id == campo.Id && c.IdLicencia == idLicencia);
            if (!existe)
                return OperationResult.SuccessResult();

            if (campo.SuperficieHectareas > MaxHectareas)
                return OperationResult.Failure(MensajeLimiteSuperficieCampo, CodigoLimitePlan);

            var otros = await _unitOfWork.Repository<Campo>().Query()
                .CountAsync(c => c.IdLicencia == idLicencia && c.Id != campo.Id);
            if (otros >= MaxCampos)
                return OperationResult.Failure(MensajeLimiteCampo, CodigoLimitePlan);

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionCamposInternoAsync(
            int idLicencia,
            IReadOnlyCollection<Campo> campos)
        {
            var existentes = await _unitOfWork.Repository<Campo>().Query()
                .CountAsync(c => c.IdLicencia == idLicencia);
            if (existentes > MaxCampos)
                return OperationResult.Failure(MensajeLimiteCampo, CodigoLimitePlan);

            foreach (var campo in campos)
            {
                if (campo.SuperficieHectareas > MaxHectareas)
                    return OperationResult.Failure(MensajeLimiteSuperficieCampo, CodigoLimitePlan);
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarCreacionLotesInternoAsync(
            int idLicencia,
            IReadOnlyCollection<Lote> lotes)
        {
            var superficiesExistentes = await _unitOfWork.Repository<Lote>().Query()
                .Where(l => l.IdLicencia == idLicencia)
                .Select(l => l.SuperficieHectareas)
                .ToListAsync();

            if (superficiesExistentes.Count + lotes.Count > MaxLotes)
                return OperationResult.Failure(MensajeLimiteLotes, CodigoLimitePlan);

            var superficieTotal = superficiesExistentes.Sum(s => s ?? 0m)
                + lotes.Sum(l => l.SuperficieHectareas ?? 0m);
            if (superficieTotal > MaxHectareas)
                return OperationResult.Failure(MensajeLimiteSuperficieLotes, CodigoLimitePlan);

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionLoteInternoAsync(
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

            if (superficiesOtros.Count + 1 > MaxLotes)
                return OperationResult.Failure(MensajeLimiteLotes, CodigoLimitePlan);

            var superficieTotal = superficiesOtros.Sum(s => s ?? 0m)
                + (lote.SuperficieHectareas ?? 0m);
            if (superficieTotal > MaxHectareas)
                return OperationResult.Failure(MensajeLimiteSuperficieLotes, CodigoLimitePlan);

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarActualizacionLotesInternoAsync(
            int idLicencia,
            IReadOnlyCollection<Lote> lotes)
        {
            var existentes = await _unitOfWork.Repository<Lote>().Query()
                .Where(l => l.IdLicencia == idLicencia)
                .Select(l => new { l.Id, l.SuperficieHectareas })
                .ToListAsync();

            if (existentes.Count > MaxLotes)
                return OperationResult.Failure(MensajeLimiteLotes, CodigoLimitePlan);

            var idsActualizados = lotes.Select(l => l.Id).Distinct().ToList();
            var idsExistentes = existentes
                .Where(e => idsActualizados.Contains(e.Id))
                .Select(e => e.Id)
                .ToHashSet();
            if (idsExistentes.Count == 0)
                return OperationResult.SuccessResult();

            var superficieOtros = existentes
                .Where(e => !idsExistentes.Contains(e.Id))
                .Sum(e => e.SuperficieHectareas ?? 0m);
            var superficieActualizada = lotes
                .Where(l => idsExistentes.Contains(l.Id))
                .GroupBy(l => l.Id)
                .Sum(g => g.Last().SuperficieHectareas ?? 0m);
            if (superficieOtros + superficieActualizada > MaxHectareas)
                return OperationResult.Failure(MensajeLimiteSuperficieLotes, CodigoLimitePlan);

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult> ValidarCreacionUsuariosInternoAsync(
            int idLicencia,
            IReadOnlyCollection<Usuario> usuarios)
        {
            // Se cuentan todos los usuarios de la licencia (activos o inactivos):
            // desactivar un usuario no habilita crear otro en el Plan Gratuito.
            var existentes = await _unitOfWork.Repository<Usuario>().Query()
                .CountAsync(u => u.IdLicencia == idLicencia);
            if (existentes + usuarios.Count > MaxUsuarios)
                return OperationResult.Failure(MensajeLimiteUsuario, CodigoLimitePlan);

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
    }
}
