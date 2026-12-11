using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.DolarApi;
using AgroForm.Model;
using AgroForm.Web.Models;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class MonedaController : BaseController<Moneda, MonedaVM, IMonedaService>
    {
        private readonly IDolarApiService _dolarApiService;

        public MonedaController(ILogger<MonedaController> logger, IMonedaService service, IDolarApiService dolarApiService)
            : base(logger, service)
        {
            _dolarApiService = dolarApiService;
        }

        public IActionResult Index()
        {
            return View();
        }

        // Moneda es una entidad global: solo la consola de SuperAdmin la edita.
        [HttpPost]
        public override async Task<IActionResult> Create([FromBody] MonedaVM dto)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Create(dto);
        }

        [HttpPut]
        public override async Task<IActionResult> Update([FromBody] MonedaVM dto)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Update(dto);
        }

        [HttpDelete("{id}")]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Delete(id);
        }

        [HttpPost]
        public virtual async Task<IActionResult> ActualizarCotizacion()
        {
            // La cotización afecta a la moneda global: solo SuperAdmin.
            ValidarAutorizacion(new[] { Roles.SuperAdmin });

            var result = await _dolarApiService.ObtenerCotizacionesAsync();
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                _logger.LogError("Error al obtener cotizaciones de DolarApi: " + result.ErrorMessage);
                return NotFound(gResponse);
            }

            await _service.ActualizarMonedasCotizacionAsync(result.Data);

            var monedaActyual = await _service.ObtenerTipoCambioActualAsync();

            gResponse.Success = true;
            gResponse.Object = Map<Moneda, MonedaVM>(monedaActyual);
            gResponse.Message = "Registro encontrado";
            return Ok(gResponse);
        }
    }
}
