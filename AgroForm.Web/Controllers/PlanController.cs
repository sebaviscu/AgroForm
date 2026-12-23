using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    [Route("[controller]/[action]")]
    public class PlanController : Controller
    {
        private readonly IPlanLicenciaService _service;
        private readonly ILogger<PlanController> _logger;

        public PlanController(IPlanLicenciaService service, ILogger<PlanController> logger)
        {
            _service = service;
            _logger = logger;
        }

        private void ValidarSuperAdmin()
        {
            var rol = UtilidadService.GetRol(User);
            if (rol != Roles.SuperAdmin)
                throw new AccessViolationException("Solo un SuperAdmin puede administrar los planes.");
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarSuperAdmin();
            return View();
        }

        [HttpGet]
        public IActionResult MiPlan()
        {
            ValidarAdministrador();
            return View();
        }

        private void ValidarAdministrador()
        {
            var rol = UtilidadService.GetRol(User);
            if (rol != Roles.Administrador && rol != Roles.SuperAdmin)
                throw new AccessViolationException("Se requiere rol Administrador o SuperAdmin.");
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.GetAllPlanesAsync();
                var response = new GenericResponse<PlanLicenciaVM>
                {
                    Success = result.Success,
                    Message = result.Success ? "Planes obtenidos correctamente" : result.ErrorMessage,
                    ListObject = result.Success ? result.Data!.Adapt<List<PlanLicenciaVM>>() : new List<PlanLicenciaVM>()
                };
                return result.Success ? Ok(response) : BadRequest(response);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener los planes");
                return BadRequest(new GenericResponse<PlanLicenciaVM>
                {
                    Success = false,
                    Message = "No se pudieron obtener los planes."
                });
            }
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.GetPlanByIdAsync(id);
                var response = new GenericResponse<PlanLicenciaVM>
                {
                    Success = result.Success,
                    Message = result.Success ? "Plan obtenido correctamente" : result.ErrorMessage,
                    Object = result.Success ? result.Data!.Adapt<PlanLicenciaVM>() : null
                };
                return result.Success ? Ok(response) : NotFound(response);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el plan {Id}", id);
                return BadRequest(new GenericResponse<PlanLicenciaVM>
                {
                    Success = false,
                    Message = "No se pudo obtener el plan."
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([FromBody] PlanLicenciaVM dto)
        {
            try
            {
                ValidarSuperAdmin();
                if (dto == null)
                    return BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = "Los datos del plan son inválidos." });

                var entity = dto.Adapt<PlanLicencia>();
                entity.Id = 0;
                var result = await _service.CreatePlanAsync(entity);
                var response = new GenericResponse<PlanLicenciaVM>
                {
                    Success = result.Success,
                    Message = result.Success ? "Plan creado correctamente" : result.ErrorMessage,
                    Object = result.Success ? result.Data!.Adapt<PlanLicenciaVM>() : null
                };
                return result.Success ? Ok(response) : BadRequest(response);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear plan");
                return BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = "No se pudo crear el plan." });
            }
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update([FromBody] PlanLicenciaVM dto)
        {
            try
            {
                ValidarSuperAdmin();
                if (dto == null)
                    return BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = "Los datos del plan son inválidos." });

                var result = await _service.UpdatePlanAsync(dto.Adapt<PlanLicencia>());
                var response = new GenericResponse<PlanLicenciaVM>
                {
                    Success = result.Success,
                    Message = result.Success ? "Plan actualizado correctamente" : result.ErrorMessage,
                    Object = result.Success ? result.Data!.Adapt<PlanLicenciaVM>() : null
                };
                return result.Success ? Ok(response) : BadRequest(response);
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar plan {Id}", dto.Id);
                return BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = "No se pudo actualizar el plan." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deactivate(int id)
        {
            try
            {
                ValidarSuperAdmin();
                var result = await _service.DeactivatePlanAsync(id);
                return result.Success
                    ? Ok(new GenericResponse<PlanLicenciaVM> { Success = true, Message = "Plan desactivado correctamente" })
                    : BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = result.ErrorMessage });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al desactivar plan {Id}", id);
                return BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = "No se pudo desactivar el plan." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CambiarPlan([FromBody] CambiarPlanLicenciaVM dto)
        {
            try
            {
                ValidarSuperAdmin();
                if (dto == null || dto.IdLicencia <= 0 || dto.IdPlan <= 0)
                    return BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = "Licencia y plan son obligatorios." });

                var result = await _service.CambiarPlanLicenciaAsync(dto.IdLicencia, dto.IdPlan);
                return result.Success
                    ? Ok(new GenericResponse<PlanLicenciaVM> { Success = true, Message = "Plan de la licencia actualizado correctamente" })
                    : BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = result.ErrorMessage });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cambiar plan de licencia {IdLicencia}", dto.IdLicencia);
                return BadRequest(new GenericResponse<PlanLicenciaVM> { Success = false, Message = "No se pudo cambiar el plan de la licencia." });
            }
        }
    }
}
