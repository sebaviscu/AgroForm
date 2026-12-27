using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Web.Filters;
using AgroForm.Web.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class ClienteAsesorController : BaseController<ClienteAsesor, ClienteAsesorDto, IClienteAsesorService>
    {
        public ClienteAsesorController(ILogger<ClienteAsesorController> logger, IClienteAsesorService service)
            : base(logger, service)
        {
        }

        [HttpGet]
        public IActionResult Index()
        {
            ValidarAutorizacion(new[] { Roles.Administrador, Roles.Operador });
            return View();
        }

        // Los endpoints genéricos de BaseController no tienen ValidarAutorizacion:
        // se restringen a Administrador para no exponer la cartera a roles futuros.
        [HttpGet]
        public override async Task<IActionResult> GetAllDataTable()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.GetAllDataTable();
        }

        [HttpGet]
        public override async Task<IActionResult> GetAllWithDetailsAsync()
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            return await base.GetAllWithDetailsAsync();
        }

        [HttpGet]
        [PermiteLecturaAcotada]
        public async Task<IActionResult> Listar(bool? activo = null)
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ListarAsync(activo);
                if (!result.Success)
                    return BadRequest(new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage });

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Clientes obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los clientes.", "Listar");
            }
        }

        [HttpGet]
        [PermiteLecturaAcotada]
        public override async Task<IActionResult> GetAll()
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ListarAsync(null);
                if (!result.Success)
                    return BadRequest(new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage });

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Clientes obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los clientes.", "GetAll");
            }
        }

        [HttpGet("{id}")]
        [PermiteLecturaAcotada]
        public override async Task<IActionResult> GetById(int id)
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ObtenerAsync(id);
                if (!result.Success)
                {
                    var response = new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage };
                    return result.ErrorCode == "NOT_FOUND" ? NotFound(response) : BadRequest(response);
                }

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Cliente encontrado."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el cliente.", "GetById");
            }
        }

        [HttpGet]
        [PermiteLecturaAcotada]
        public async Task<IActionResult> ObtenerCampos()
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ObtenerCamposDisponiblesAsync();
                if (!result.Success)
                    return BadRequest(new GenericResponse<CampoAsignadoDto> { Success = false, Message = result.ErrorMessage });

                return Ok(new GenericResponse<CampoAsignadoDto>
                {
                    Success = true,
                    ListObject = result.Data,
                    Message = "Campos obtenidos correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los campos.", "ObtenerCampos");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Create([FromBody] ClienteAsesorDto dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (dto == null)
                    return BadRequest(new GenericResponse<ClienteAsesorDto>
                    {
                        Success = false,
                        Message = "Los datos del cliente son inválidos."
                    });

                var entity = MapEntradaSegura(dto, esAlta: true);
                var result = await _service.CreateAsync(entity);
                if (!result.Success)
                    return BadRequest(new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage });

                var resumen = await _service.ObtenerAsync(result.Data.Id);
                var data = resumen.Success ? resumen.Data : Map<ClienteAsesor, ClienteAsesorDto>(result.Data);

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    Object = data,
                    Message = "Cliente creado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear el cliente.", "Create");
            }
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Update([FromBody] ClienteAsesorDto dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (dto == null || dto.Id <= 0)
                    return BadRequest(new GenericResponse<ClienteAsesorDto>
                    {
                        Success = false,
                        Message = "Los datos del cliente son inválidos."
                    });

                var entity = MapEntradaSegura(dto, esAlta: false);
                var result = await _service.UpdateAsync(entity);
                if (!result.Success)
                {
                    var error = new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage };
                    return result.ErrorCode == "NOT_FOUND" ? NotFound(error) : BadRequest(error);
                }

                var resumen = await _service.ObtenerAsync(result.Data.Id);
                var data = resumen.Success ? resumen.Data : Map<ClienteAsesor, ClienteAsesorDto>(result.Data);

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    Object = data,
                    Message = "Cliente actualizado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo actualizar el cliente.", "Update");
            }
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Delete(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                var result = await _service.DeleteAsync(id);
                if (!result.Success)
                {
                    var error = new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage };
                    return result.ErrorCode == "NOT_FOUND" ? NotFound(error) : BadRequest(error);
                }

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    Message = "Cliente dado de baja correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo dar de baja el cliente.", "Delete");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AsignarCampo([FromBody] AsignacionCampoDto dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (dto == null)
                    return BadRequest(new GenericResponse<ClienteAsesorDto>
                    {
                        Success = false,
                        Message = "Los datos de la asignación son inválidos."
                    });

                var result = await _service.AsignarCampoAsync(dto.IdCliente, dto.IdCampo);
                if (!result.Success)
                {
                    var error = new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage };
                    return result.ErrorCode == "NOT_FOUND" ? NotFound(error) : BadRequest(error);
                }

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Campo asignado correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo asignar el campo al cliente.", "AsignarCampo");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> QuitarCampo([FromBody] AsignacionCampoDto dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });

                if (dto == null)
                    return BadRequest(new GenericResponse<ClienteAsesorDto>
                    {
                        Success = false,
                        Message = "Los datos de la asignación son inválidos."
                    });

                var result = await _service.QuitarCampoAsync(dto.IdCliente, dto.IdCampo);
                if (!result.Success)
                {
                    var error = new GenericResponse<ClienteAsesorDto> { Success = false, Message = result.ErrorMessage };
                    return result.ErrorCode == "NOT_FOUND" ? NotFound(error) : BadRequest(error);
                }

                return Ok(new GenericResponse<ClienteAsesorDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Campo quitado del cliente correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo quitar el campo del cliente.", "QuitarCampo");
            }
        }
    }
}
