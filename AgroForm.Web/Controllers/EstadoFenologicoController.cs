using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Models;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class EstadoFenologicoController : BaseController<EstadoFenologico, EstadoFenologicoVM, IEstadoFenologicoService>
    {
        public EstadoFenologicoController(ILogger<EstadoFenologicoController> logger, IEstadoFenologicoService service)
            : base(logger, service)
        {
        }

        // La configuración de estados fenológicos es de administración.
        [HttpPost]
        public override async Task<IActionResult> Create([FromBody] EstadoFenologicoVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Create(dto);
        }

        [HttpPut]
        public override async Task<IActionResult> Update([FromBody] EstadoFenologicoVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Update(dto);
        }

        [HttpDelete("{id}")]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Delete(id);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetByCultivo(int id)
        {
            try
            {
                ValidarAutorizacion();
                var resultLabores = await _service.GetFenologicosByCultivoAsync(id);
                if (!resultLabores.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = resultLabores.ErrorMessage;
                    return BadRequest(gResponse);
                }    

                gResponse.Success = true;
                gResponse.ListObject = Map<List<EstadoFenologico>, List<EstadoFenologicoVM>>(resultLabores.Data);
                gResponse.Message = "Datos obtenidos correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return HandleException(ex, "Error al obtener Fenologicos por idCultivo", "GetFenologicosByCultivoAsync", id);
            }
        }
    }
}
