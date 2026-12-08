using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class RegistroClimaService : ServiceBase<RegistroClima>, IRegistroClimaService
    {
        public RegistroClimaService(IUnitOfWork unitOfWork, ILogger<ServiceBase<RegistroClima>> logger, IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public override async Task<OperationResult<RegistroClima>> CreateAsync(RegistroClima entity)
        {
            if (entity.IdCampo > 0 && !await ExisteEnLicenciaAsync<Campo>(entity.IdCampo))
            {
                return OperationResult<RegistroClima>.Failure(
                    "El campo no existe o no pertenece a su licencia.",
                    "VALIDATION_ERROR");
            }

            return await base.CreateAsync(entity);
        }

        public override async Task<OperationResult<RegistroClima>> UpdateAsync(RegistroClima entity)
        {
            if (!await ExisteEnLicenciaAsync<Campo>(entity.IdCampo))
            {
                return OperationResult<RegistroClima>.Failure(
                    "El campo no existe o no pertenece a su licencia.",
                    "VALIDATION_ERROR");
            }

            return await base.UpdateAsync(entity);
        }

        public override async Task<OperationResult<List<RegistroClima>>> GetAllWithDetailsAsync()
        {
            var list = await GetQuery()
                     .Include(c => c.Campo)
                     .AsNoTracking()
                     .ToListAsync();

            return OperationResult<List<RegistroClima>>.SuccessResult(list);
        }

        public async Task<OperationResult<List<RegistroClima>>> GetByCampaniaAsync(int? idCampania)
        {
            var list = await GetQuery()
                     .Where(_ => _.IdCampania == idCampania)
                     .Include(c => c.Campo)
                     .AsNoTracking()
                     .ToListAsync();

            return OperationResult<List<RegistroClima>>.SuccessResult(list);
        }

        public async Task<OperationResult<List<RegistroClima>>> GetRegistroClimasAsync(int meses = 6, int idCampo = 0)
        {
            try
            {
                var fechaInicio = TimeHelper.GetArgentinaTime().AddMonths(-meses);

                var query = GetQuery()
                    .Where(_ => _.IdCampania == _userContext.IdCampaña)
                    .Where(_ => _.Fecha >= fechaInicio)
                    .Where(_ => _.TipoClima == TipoClima.Lluvia || _.TipoClima == TipoClima.Granizo)
                    .AsNoTracking();

                if (idCampo > 0)
                {
                    query = query.Where(rc => rc.IdCampo == idCampo);
                }
                
                var lista = await query.ToListAsync();
                return OperationResult<List<RegistroClima>>.SuccessResult(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener Registro de clima {meses}, {idCampo}", meses, idCampo);
                return OperationResult<List<RegistroClima>>.Failure($"Error al obtener Registro de clima.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<RegistroClima>>> GetRegistroClimasHistoricoAsync(int meses = 6, int idCampo = 0)
        {
            try
            {
                var fechaFinActual = TimeHelper.GetArgentinaTime();
                var fechaInicioActual = fechaFinActual.AddMonths(-meses);
                
                // Mismo período del año anterior
                var fechaInicioHistorico = fechaInicioActual.AddYears(-1);
                var fechaFinHistorico = fechaFinActual.AddYears(-1);

                var query = GetQuery()
                    .Where(_ => _.IdCampania == _userContext.IdCampaña)
                    .Where(_ => _.Fecha >= fechaInicioHistorico && _.Fecha <= fechaFinHistorico)
                    .Where(_ => _.TipoClima == TipoClima.Lluvia || _.TipoClima == TipoClima.Granizo)
                    .AsNoTracking();

                if (idCampo > 0)
                {
                    query = query.Where(rc => rc.IdCampo == idCampo);
                }
                
                var lista = await query.ToListAsync();
                return OperationResult<List<RegistroClima>>.SuccessResult(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener Registro de clima histórico {meses}, {idCampo}", meses, idCampo);
                return OperationResult<List<RegistroClima>>.Failure($"Error al obtener Registro de clima histórico.", "DATABASE_ERROR");
            }
        }
    }
}
