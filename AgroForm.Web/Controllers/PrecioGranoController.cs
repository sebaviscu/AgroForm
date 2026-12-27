using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Models;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class PrecioGranoController : BaseController<PrecioGrano, PrecioGranoVM, IPrecioGranoService>
    {
        private readonly IMonedaService _monedaService;

        public PrecioGranoController(ILogger<PrecioGranoController> logger, IPrecioGranoService service, IMonedaService monedaService)
            : base(logger, service)
        {
            _monedaService = monedaService;
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpGet]
        public override async Task<IActionResult> GetAllDataTable()
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.GetAllByCamapniaAsync();
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return BadRequest(gResponse);
                }

                return Json(new
                {
                    success = true,
                    data = Map<List<PrecioGrano>, List<PrecioGranoVM>>(result.Data)
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los precios de grano.", "GetAllDataTable");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Create([FromBody] PrecioGranoVM dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var errorConversion = await ConvertirPrecioAsync(dto);
                if (errorConversion != null)
                    return errorConversion;

                return await base.Create(dto);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear el precio de grano.", "Create");
            }
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Update([FromBody] PrecioGranoVM dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var errorConversion = await ConvertirPrecioAsync(dto);
                if (errorConversion != null)
                    return errorConversion;

                return await base.Update(dto);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo actualizar el precio de grano.", "Update");
            }
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Delete(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                return await base.Delete(id);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo eliminar el precio de grano.", "Delete");
            }
        }

        /// <summary>
        /// Calcula los importes equivalentes en ARS y USD con la cotización
        /// vigente y fija la moneda de origen. Si la cotización no es válida,
        /// devuelve la respuesta de error sin llegar al servicio.
        /// </summary>
        private async Task<IActionResult?> ConvertirPrecioAsync(PrecioGranoVM dto)
        {
            var moneda = await _monedaService.ObtenerTipoCambioActualAsync();
            if (moneda.TipoCambioReferencia <= 0)
            {
                gResponse.Success = false;
                gResponse.Message = "No hay una cotización válida para convertir el precio de grano.";
                return BadRequest(gResponse);
            }

            dto.PrecioToneladaARS = UtilidadService
                .CalcularCostoARS(dto.PrecioTonelada, dto.EsDolar, moneda.TipoCambioReferencia)!.Value;
            dto.PrecioToneladaUSD = UtilidadService
                .CalcularCostoUSD(dto.PrecioTonelada, dto.EsDolar, moneda.TipoCambioReferencia)!.Value;
            dto.IdMoneda = dto.EsDolar ? (int)Monedas.DolarOficial : (int)Monedas.Peso;

            return null;
        }
    }
}
