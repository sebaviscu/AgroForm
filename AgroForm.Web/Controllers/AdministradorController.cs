using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Web.Models;
using AgroForm.Web.Utilities;
using Mapster;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    public class AdministradorController : BaseController<Licencia, LicenciaVM, ILicenciaService>
    {
        private readonly IUsuarioService _usuarioService;

        public AdministradorController(ILogger<CampaniaController> logger, ILicenciaService service, IUsuarioService usuarioService)
            : base(logger, service)
        {
            _usuarioService = usuarioService;
        }

        public async Task<IActionResult> Index()
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return View();
        }

        // El CRUD genérico de licencias de la consola de administración
        // también debe estar restringido a SuperAdmin.

        [HttpGet]
        public override async Task<IActionResult> GetAllDataTable()
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.GetAllDataTable();
        }

        [HttpGet]
        public override async Task<IActionResult> GetAll()
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.GetAll();
        }

        [HttpGet]
        public override async Task<IActionResult> GetAllWithDetailsAsync()
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.GetAllWithDetailsAsync();
        }

        [HttpGet("{id:int}")]
        public override async Task<IActionResult> GetById(int id)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.GetById(id);
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Update([FromBody] LicenciaVM dto)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Update(dto);
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.SuperAdmin });
            return await base.Delete(id);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetLicenciaById(int id)
        {
            var gResponse = new GenericResponse<LicenciaVM>();
            try
            {
                ValidarAutorizacion(new[] { Roles.SuperAdmin });
                var licencia = await _service.GetByIdAsync(id);
                if (!licencia.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = licencia.ErrorMessage;
                    return string.Equals(licencia.ErrorCode, "NOT_FOUND", StringComparison.OrdinalIgnoreCase)
                        ? NotFound(gResponse)
                        : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = Map<Licencia, LicenciaVM>(licencia.Data);
                gResponse.Message = "Datos obtenidos correctamente";

                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener Licencia con ID {Id}", id);
                gResponse.Success = false;
                gResponse.Message = "Ha ocurrido un error";
                return BadRequest(gResponse);
            }
        }

        [HttpPost]
        public override async Task<IActionResult> Create([FromBody] LicenciaVM dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.SuperAdmin });

                if (dto == null)
                {
                    gResponse.Success = false;
                    gResponse.Message = "Los datos de la licencia son obligatorios";
                    return BadRequest(gResponse);
                }

                if (dto.Usuario == null)
                {
                    gResponse.Success = false;
                    gResponse.Message = "Los datos del usuario administrador son obligatorios";
                    return BadRequest(gResponse);
                }

                if (string.IsNullOrEmpty(dto.Usuario.Nombre)
                    || string.IsNullOrEmpty(dto.Usuario.Email)
                    || string.IsNullOrEmpty(dto.Usuario.Password))
                {
                    gResponse.Success = false;
                    gResponse.Message = "Nombre, email y contraseña del administrador son obligatorios";
                    return BadRequest(gResponse);
                }

                var entity = Map<LicenciaVM, Licencia>(dto);

                // Usamos el nuevo método atómico que crea Licencia + Usuario
                var result = await _service.CreateLicenseWithAdminAsync(
                    entity, 
                    dto.Usuario.Nombre, 
                    dto.Usuario.Email, 
                    dto.Usuario.Password);

                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = Map<Licencia, LicenciaVM>(result.Data);
                gResponse.Message = "Licencia y usuario administrador creados correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear licencia");
                gResponse.Success = false;
                gResponse.Message = "Ha ocurrido un error inesperado";
                return BadRequest(gResponse);
            }
        }

        [HttpPost]
        public async Task<JsonResult> CreatePagoLicencia([FromBody] PagoLicenciaVM pagoLicencia)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.SuperAdmin });

                var result = await _service.CreatePagarLicencia(Map<PagoLicenciaVM, PagoLicencia>(pagoLicencia));
                return Json(new { success = result.Success, message = result.Success ? "Pago agregado correctamente" : result.ErrorMessage });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar pago de licencia");
                return Json(new { success = false, message = "Ha ocurrido un error al registrar el pago." });
            }
        }

        [HttpDelete]
        public async Task<JsonResult> DeletePagoLicencia(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.SuperAdmin });
                var result = await _service.DeletePagoLicencia(id);
                return Json(new { success = result.Success, message = result.Success ? "Pago eliminado correctamente" : result.ErrorMessage });
            }
            catch (AccessViolationException) { throw; } catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar pago de licencia {Id}", id);
                return Json(new { success = false, message = "Ha ocurrido un error al eliminar el pago." });
            }
        }
    }

}
