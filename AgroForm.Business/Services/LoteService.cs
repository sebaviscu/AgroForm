using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AgroForm.Business.Services
{
    public class LoteService : ServiceBase<Lote>, ILoteService
    {
        private readonly IPlanLicenciaService _planLicenciaService;

        public LoteService(
            IUnitOfWork unitOfWork,
            ILogger<LoteService> logger,
            IUserContext userContext,
            IPlanLicenciaService planLicenciaService)
           : base(unitOfWork, logger, userContext)
        {
            _planLicenciaService = planLicenciaService;
        }

        public override IQueryable<Lote> GetQuery()
            => AlcanceClienteAsesor.FiltrarLotes(base.GetQuery(), _userContext);

        public override async Task<OperationResult<Lote>> CreateAsync(Lote entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<Lote>();

            if (entity == null)
                return OperationResult<Lote>.Failure("El lote es inválido.", "VALIDATION_ERROR");

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                if (!await ExisteEnLicenciaAsync<Campo>(entity.IdCampo))
                {
                    return OperationResult<Lote>.Failure(
                        "El campo no existe o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
                }

                if (entity.IdCampania > 0 && !await ExisteEnLicenciaAsync<Campania>(entity.IdCampania))
                {
                    return OperationResult<Lote>.Failure(
                        "La campaña no existe o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
                }

                var validacion = await _planLicenciaService.ValidarCreacionLoteAsync(entity);
                if (!validacion.Success)
                    return OperationResult<Lote>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                entity.Id = 0;
                LimpiarNavegaciones(entity);

                return await base.CreateAsync(entity);
            });
        }

        public override async Task<OperationResult<Lote>> UpdateAsync(Lote entity)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<Lote>();

            if (entity == null)
                return OperationResult<Lote>.Failure("El lote es inválido.", "VALIDATION_ERROR");

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                if (!await ExisteEnLicenciaAsync<Campo>(entity.IdCampo))
                {
                    return OperationResult<Lote>.Failure(
                        "El campo no existe o no pertenece a su licencia.",
                        "VALIDATION_ERROR");
                }

                var validacion = await _planLicenciaService.ValidarActualizacionLoteAsync(entity);
                if (!validacion.Success)
                    return OperationResult<Lote>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                LimpiarNavegaciones(entity);

                return await base.UpdateAsync(entity);
            });
        }

        public override async Task<OperationResult<List<Lote>>> CreateRangeAsync(List<Lote> entityList)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<List<Lote>>();

            if (entityList == null || entityList.Any(l => l == null))
            {
                return OperationResult<List<Lote>>.Failure(
                    "La lista de lotes contiene un elemento inválido.", "VALIDATION_ERROR");
            }

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                foreach (var lote in entityList)
                {
                    if (!await ExisteEnLicenciaAsync<Campo>(lote.IdCampo))
                    {
                        return OperationResult<List<Lote>>.Failure(
                            "El campo no existe o no pertenece a su licencia.",
                            "VALIDATION_ERROR");
                    }

                    if (lote.IdCampania > 0 && !await ExisteEnLicenciaAsync<Campania>(lote.IdCampania))
                    {
                        return OperationResult<List<Lote>>.Failure(
                            "La campaña no existe o no pertenece a su licencia.",
                            "VALIDATION_ERROR");
                    }
                }

                var validacion = await _planLicenciaService.ValidarCreacionLotesAsync(entityList);
                if (!validacion.Success)
                    return OperationResult<List<Lote>>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                foreach (var lote in entityList)
                {
                    lote.Id = 0;
                    LimpiarNavegaciones(lote);
                }

                return await base.CreateRangeAsync(entityList);
            });
        }

        public async Task<OperationResult<List<Lote>>> CreateRangeForCampaniaAsync(List<Lote> entityList, int idCampania)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<List<Lote>>();

            if (entityList == null || entityList.Any(l => l == null))
            {
                return OperationResult<List<Lote>>.Failure(
                    "La lista de lotes contiene un elemento inválido.", "VALIDATION_ERROR");
            }

            try
            {
                await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                    _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

                return await bloqueo.EjecutarAsync(async () =>
                {
                    if (idCampania <= 0 || !await ExisteEnLicenciaAsync<Campania>(idCampania))
                    {
                        return OperationResult<List<Lote>>.Failure(
                            "La campaña no existe o no pertenece a su licencia.",
                            "VALIDATION_ERROR");
                    }

                    foreach (var lote in entityList)
                    {
                        if (!await ExisteEnLicenciaAsync<Campo>(lote.IdCampo))
                        {
                            return OperationResult<List<Lote>>.Failure(
                                "El campo no existe o no pertenece a su licencia.",
                                "VALIDATION_ERROR");
                        }

                        // La campaña destino sale del registro actualizado en el servidor,
                        // no del payload del lote anidado.
                        lote.IdCampania = idCampania;
                    }

                    var validacion = await _planLicenciaService.ValidarCreacionLotesAsync(entityList);
                    if (!validacion.Success)
                        return OperationResult<List<Lote>>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                    foreach (var lote in entityList)
                    {
                        var validacionLote = await ValidateAsync(lote);
                        if (!validacionLote.Success)
                            return OperationResult<List<Lote>>.Failure(validacionLote.ErrorMessage, validacionLote.ErrorCode);

                        lote.Id = 0;
                        LimpiarNavegaciones(lote);
                    }

                    await _repository.AddRangeAsync(entityList);
                    int result = await _unitOfWork.SaveAsync();

                    if (result > 0)
                        return OperationResult<List<Lote>>.SuccessResult(entityList);

                    return OperationResult<List<Lote>>.Failure(
                        "No se pudieron insertar los registros.", "SAVE_FAILED");
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al insertar {Count} lotes en la campaña {IdCampania}",
                    entityList.Count, idCampania);
                return OperationResult<List<Lote>>.Failure(
                    "No se pudieron insertar los registros.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<List<Lote>>> UpdateRangeAsync(List<Lote> entityList)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura<List<Lote>>();

            if (entityList == null || entityList.Any(l => l == null))
            {
                return OperationResult<List<Lote>>.Failure(
                    "La lista de lotes contiene un elemento inválido.", "VALIDATION_ERROR");
            }

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                foreach (var lote in entityList)
                {
                    if (!await ExisteEnLicenciaAsync<Campo>(lote.IdCampo))
                    {
                        return OperationResult<List<Lote>>.Failure(
                            "El campo no existe o no pertenece a su licencia.",
                            "VALIDATION_ERROR");
                    }
                }

                var validacion = await _planLicenciaService.ValidarActualizacionLotesAsync(entityList);
                if (!validacion.Success)
                    return OperationResult<List<Lote>>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                foreach (var lote in entityList)
                    LimpiarNavegaciones(lote);

                return await base.UpdateRangeAsync(entityList);
            });
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura();

            return await base.DeleteAsync(id);
        }

        public override async Task<OperationResult> DeleteRangeAsync(List<int> ids)
        {
            if (AlcanceClienteAsesor.EsUsuarioAcotado(_userContext))
                return AlcanceClienteAsesor.FalloEscritura();

            return await base.DeleteRangeAsync(ids);
        }

        public override Task<OperationResult> ValidateAsync(Lote entity)
        {
            if (entity == null)
            {
                return Task.FromResult(OperationResult.Failure(
                    "El lote es inválido.", "VALIDATION_ERROR"));
            }

            if (entity.SuperficieHectareas.HasValue && entity.SuperficieHectareas.Value <= 0m)
            {
                return Task.FromResult(OperationResult.Failure(
                    "La superficie del lote debe ser mayor a cero.", "VALIDATION_ERROR"));
            }

            return base.ValidateAsync(entity);
        }

        /// <summary>
        /// Elimina navegaciones/colecciones que podrían arrastrar un grafo no
        /// confiable al guardar (p. ej. Lote.Campo desde LoteVM.Campo). La
        /// relación real se conserva por las FK IdCampo/IdCampania ya validadas.
        /// </summary>
        internal static void LimpiarNavegaciones(Lote lote)
        {
            lote.Campo = null!;
            lote.Campania = null!;
            lote.Siembras = new();
            lote.Riegos = new();
            lote.Fertilizaciones = new();
            lote.Pulverizaciones = new();
            lote.Monitoreos = new();
            lote.AnalisisSuelos = new();
            lote.Cosechas = new();
            lote.OtrasLabores = new();
            lote.Acopios = new();
            lote.CicloCultivos = new();
        }

        public override async Task<OperationResult<List<Lote>>> GetAllWithDetailsAsync()
        {
            try
            {
                var list = await GetQuery()
                    .Where(e => e.IdCampania == _userContext.IdCampaña)
                    .Include(_ => _.Campo)
                    .Include(_ => _.Cosechas)
                    .Include(_ => _.Siembras)
                        .ThenInclude(_ => _.Cultivo)
                    .AsNoTracking()
                    .ToListAsync();

                return OperationResult<List<Lote>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer todos los registros con detalles de Lotes");
                return OperationResult<List<Lote>>.Failure($"Ocurrió un problema al leer los registros.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<Lote>>> GetByIdCampoAsync(int idCampo)
        {
            var query = GetQuery()
                .Include(_ => _.Campo)
                .Where(_ => _.IdCampo == idCampo && _.IdCampania == _userContext.IdCampaña);
            
            var list = await query.ToListAsync();
            return OperationResult<List<Lote>>.SuccessResult(list);
        }

        public async Task<OperationResult<List<Lote>>> GetByIds(List<int> idsLotes)
        {
            var query = GetQuery()
                .Include(_ => _.Campo)
                .Where(_ => idsLotes.Contains(_.Id) && _.IdCampania == _userContext.IdCampaña);

            var list = await query.ToListAsync();
            return OperationResult<List<Lote>>.SuccessResult(list);
        }
    }
}
