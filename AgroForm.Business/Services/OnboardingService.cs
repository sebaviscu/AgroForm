using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Calcula el avance del onboarding guiado para la licencia y campaña activa.
    /// Todas las consultas parten de los repositorios con query filters y se
    /// acotan explícitamente a la licencia activa; cuando hay campaña activa, los
    /// pasos de lote, labor y cierre se evalúan sobre esa campaña.
    /// </summary>
    public class OnboardingService : IOnboardingService
    {
        public const int TotalPasos = 5;

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<OnboardingService> _logger;
        private readonly IUserContext _userContext;
        private readonly IPlanLicenciaService _planLicenciaService;

        public OnboardingService(
            IUnitOfWork unitOfWork,
            ILogger<OnboardingService> logger,
            IUserContext userContext,
            IPlanLicenciaService planLicenciaService)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _planLicenciaService = planLicenciaService;
        }

        public async Task<OperationResult<OnboardingDto>> ObtenerOnboardingAsync()
        {
            try
            {
                var planResult = await _planLicenciaService.ObtenerInfoPlanAsync();
                if (!planResult.Success)
                    return OperationResult<OnboardingDto>.Failure(planResult.ErrorMessage, planResult.ErrorCode);

                var plan = planResult.Data;
                var idLicencia = _userContext.IdLicencia!.Value;
                var idCampania = _userContext.IdCampaña;

                var tieneCampo = await _unitOfWork.Repository<Campo>().Query()
                    .AnyAsync(c => c.IdLicencia == idLicencia);
                var tieneCampania = await _unitOfWork.Repository<Campania>().Query()
                    .AnyAsync(c => c.IdLicencia == idLicencia);

                var tieneLote = await TieneLoteAsync(idLicencia, idCampania);
                var tieneLabor = await ExisteLaborAsync(idLicencia, idCampania);
                var tieneCierre = await TieneCierreCampaniaAsync(idLicencia, idCampania);

                var pasos = 0;
                if (tieneCampo) pasos++;
                if (tieneLote) pasos++;
                if (tieneCampania) pasos++;
                if (tieneLabor) pasos++;
                if (tieneCierre) pasos++;

                var dto = new OnboardingDto
                {
                    EsPlanGratuito = plan.EsPlanGratuito,
                    TieneCampo = tieneCampo,
                    TieneLote = tieneLote,
                    TieneCampania = tieneCampania,
                    TieneLabor = tieneLabor,
                    TieneCierreCampania = tieneCierre,
                    PasosCompletados = pasos,
                    TotalPasos = TotalPasos,
                    Porcentaje = pasos * 100 / TotalPasos,
                    Completado = pasos == TotalPasos,
                    MaxCampos = plan.MaxCampos,
                    MaxLotes = plan.MaxLotes,
                    MaxHectareas = plan.MaxHectareas,
                    MaxUsuarios = plan.MaxUsuarios,
                    MaxPdfPorCampania = plan.MaxPdfPorCampania,
                    CamposActuales = plan.CamposActuales,
                    LotesActuales = plan.LotesActuales,
                    HectareasActuales = plan.HectareasActuales,
                    UsuariosActuales = plan.UsuariosActuales
                };

                return OperationResult<OnboardingDto>.SuccessResult(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el estado del onboarding");
                return OperationResult<OnboardingDto>.Failure(
                    "No se pudo obtener el estado del onboarding.", "DATABASE_ERROR");
            }
        }

        private async Task<bool> TieneLoteAsync(int idLicencia, int? idCampania)
        {
            var query = _unitOfWork.Repository<Lote>().Query()
                .Where(l => l.IdLicencia == idLicencia);
            if (idCampania.HasValue)
                query = query.Where(l => l.IdCampania == idCampania.Value);
            return await query.AnyAsync();
        }

        private async Task<bool> TieneCierreCampaniaAsync(int idLicencia, int? idCampania)
        {
            var query = _unitOfWork.Repository<ReporteCierreCampania>().Query()
                .Where(r => r.IdLicencia == idLicencia);
            if (idCampania.HasValue)
                query = query.Where(r => r.IdCampania == idCampania.Value);
            return await query.AnyAsync();
        }

        private async Task<bool> ExisteLaborAsync(int idLicencia, int? idCampania)
        {
            var consultas = new[]
            {
                QueryLabor<Siembra>(idLicencia, idCampania),
                QueryLabor<Riego>(idLicencia, idCampania),
                QueryLabor<Fertilizacion>(idLicencia, idCampania),
                QueryLabor<Pulverizacion>(idLicencia, idCampania),
                QueryLabor<Monitoreo>(idLicencia, idCampania),
                QueryLabor<AnalisisSuelo>(idLicencia, idCampania),
                QueryLabor<Cosecha>(idLicencia, idCampania),
                QueryLabor<OtraLabor>(idLicencia, idCampania),
                QueryLabor<Acopio>(idLicencia, idCampania)
            };

            foreach (var consulta in consultas)
            {
                if (await consulta.AnyAsync())
                    return true;
            }

            return false;
        }

        private IQueryable<int> QueryLabor<T>(int idLicencia, int? idCampania)
            where T : EntityBaseWithLicencia, IEntityBaseWithCampania
        {
            var query = _unitOfWork.Repository<T>().Query()
                .Where(e => e.IdLicencia == idLicencia);
            if (idCampania.HasValue)
                query = query.Where(e => e.IdCampania == idCampania.Value);
            return query.Select(_ => 1);
        }
    }
}
