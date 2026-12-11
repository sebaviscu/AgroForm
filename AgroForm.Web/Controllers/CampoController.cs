using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class CampoController : BaseController<Campo, CampoVM, ICampoService>
    {
        private readonly IActividadService _actividadService;

        public CampoController(ILogger<CampoController> logger, ICampoService service, IActividadService actividadService, IUserContext userContext)
            : base(logger, service)
        {
            _actividadService = actividadService;
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpDelete("{id:int}")]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Delete(id);
        }

        public override async Task<IActionResult> Create([FromBody] CampoVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Create(dto);
        }

        public override async Task<IActionResult> Update([FromBody] CampoVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.Update(dto);
        }

        [HttpGet]
        public virtual async Task<IActionResult> GetCamposConLotesYActividades()
        {
            try
            {
                var user = ValidarAutorizacion();

                var result = await _service.GetAllWithDetailsAsync();
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return BadRequest(gResponse);
                }

                var campoVM = Map<List<Campo>, List<CampoVM>>(result.Data);

                foreach (var campo in campoVM)
                {

                    foreach (var lote in campo.Lotes)
                    {
                        var resultLabores = await _actividadService.GetLaboresByAsync(IdCampania: user.IdCampaña, IdLote: lote.Id);
                        if (!resultLabores.Success)
                        {
                            gResponse.Success = false;
                            gResponse.Message = resultLabores.ErrorMessage;
                            return BadRequest(gResponse);
                        }
                        lote.Actividades = resultLabores.Data;
                    }
                }

                gResponse.Success = true;
                gResponse.ListObject = campoVM;
                gResponse.Message = "Datos obtenidos correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                return HandleException(ex, "Error al cargar campos y lotes con actividades", "GetCamposConLotesYActividades");
            }
        }


        [HttpGet("{id}")]
        public virtual async Task<IActionResult> GetHistorialById(int id)
        {
            var response = new GenericResponse<LaborDTO>();

            var result = await _service.GetHistorialByIdAsync(id);
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return NotFound(gResponse);
            }

            var labores = new List<LaborDTO>();
            foreach (var lote in result.Data.Lotes)
            {
                var resultLabores = await _actividadService.GetLaboresByAsync(IdLote: lote.Id);
                if (!resultLabores.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = resultLabores.ErrorMessage;
                    return BadRequest(gResponse);
                }
                labores.AddRange(resultLabores.Data);
            }

            response.Success = true;
            response.ListObject = labores;
            response.Message = "Historial obtenido correctamente";
            return Ok(response);
        }

        [HttpGet]
        public virtual async Task<IActionResult> GetByCampania()
        {
            var response = new GenericResponse<CampoVM>();

            var result = await _service.GetAllWithDetailsAsync();
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return NotFound(gResponse);
            }

            response.Success = true;
            response.ListObject = Map<List<Campo>, List<CampoVM>>(result.Data);
            response.Message = "Historial obtenido correctamente";
            return Ok(response);
        }
    }
}
