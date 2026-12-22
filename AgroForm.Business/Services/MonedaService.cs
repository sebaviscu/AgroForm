using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class MonedaService : ServiceBase<Moneda>, IMonedaService
    {
        private readonly ITenantScopeAccessor _tenantAccessor;

        public MonedaService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<Moneda>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor)
            : base(unitOfWork, logger, userContext)
        {
            _tenantAccessor = tenantAccessor;
        }

        // Moneda es global: las escrituras SuperAdmin usan el login de sistema
        // para que el rol de aplicación sólo tenga SELECT sobre la tabla.
        public override async Task<OperationResult<Moneda>> CreateAsync(Moneda entity)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("alta de moneda")
                : null;
            return await base.CreateAsync(entity);
        }

        public override async Task<OperationResult<List<Moneda>>> CreateRangeAsync(List<Moneda> entityList)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("alta de monedas")
                : null;
            return await base.CreateRangeAsync(entityList);
        }

        public override async Task<OperationResult<Moneda>> UpdateAsync(Moneda entity)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("actualización de moneda")
                : null;
            return await base.UpdateAsync(entity);
        }

        public override async Task<OperationResult<List<Moneda>>> UpdateRangeAsync(List<Moneda> entityList)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("actualización de monedas")
                : null;
            return await base.UpdateRangeAsync(entityList);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("baja de moneda")
                : null;
            return await base.DeleteAsync(id);
        }

        public override async Task<OperationResult> DeleteRangeAsync(List<int> ids)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("baja de monedas")
                : null;
            return await base.DeleteRangeAsync(ids);
        }

        public async Task<Moneda> ObtenerTipoCambioActualAsync()
        {
            // Si usuario tiene Peso → retornar moneda peso (cotización 1.0)
            if (_userContext.User.Moneda == Monedas.Peso)
            {
                return await GetQuery().FirstAsync(m => m.Id == (int)Monedas.Peso);
            }
            
            // Si usuario tiene Dólar → buscar su preferencia específica
            var monedaReferenciaId = _userContext.User.IdMonedaReferencia ?? (int)Monedas.DolarOficial;
            return await GetQuery().FirstAsync(m => m.Id == monedaReferenciaId);
        }

        public async Task<Moneda> ObtenerMonedaConfiguradaUsuarioAsync()
        {
            // Retorna la moneda específica configurada por el usuario
            var monedaId = _userContext.User.IdMonedaReferencia ?? (int)Monedas.DolarOficial;
            return await GetQuery().FirstAsync(m => m.Id == monedaId);
        }

        public async Task<bool> ActualizarMonedasCotizacionAsync(List<DolarInfo> dolarInfos)
        {
            // Las monedas son globales: la actualización de cotizaciones es una
            // operación de sistema, no de un tenant.
            using var _ = _tenantAccessor.BeginSystemScope("actualización de cotizaciones globales");

            try
            {
                var monedas = (await base.GetAllAsync()).Data;

                foreach (var item in dolarInfos)
                {
                    var cotizacion = monedas.FirstOrDefault(_ => _.Nombre.ToUpper() == item.Nombre.ToUpper());
                    //var precio = (item.Venta + item.Compra) / 2;

                    if (cotizacion == null)
                    {
                        var newMoneda = new Moneda()
                        {
                            Nombre = item.Nombre,
                            Codigo = "USD",
                            Simbolo = "US$",
                            //TipoCambioReferencia = precio,
                            TipoCambioReferencia = item.Venta,
                            ModificationDate = item.FechaActualizacion,
                            ModificationUser = "DolarApi"
                        };
                        var result = await base.CreateAsync(newMoneda);
                        if(!result.Success)
                            throw new Exception("Error al crear nueva moneda: " + result.ErrorMessage);
                    }
                    else
                    {
                        //cotizacion.TipoCambioReferencia = precio;
                        cotizacion.TipoCambioReferencia = item.Venta;
                        cotizacion.ModificationDate = item.FechaActualizacion;
                        cotizacion.ModificationUser = "DolarApi";
                        await base.UpdateAsync(cotizacion);
                    }

                }

                return true;
            }
            catch (Exception e)
            {
                base._logger.LogError(e, "Error al actualizar las monedas desde DolarApi");
                return false;
            }

        }
    }
}
