using AgroForm.Business.Contracts;
using AgroForm.Business.Services;
using AgroForm.Model;
using AgroForm.Model.Configuracion;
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
    public class VentaGranoController : BaseController<VentaGrano, VentaGranoVM, IVentaGranoService>
    {
        public VentaGranoController(ILogger<VentaGranoController> logger, IVentaGranoService service)
            : base(logger, service)
        {
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpGet]
        public override async Task<IActionResult> GetAllDataTable()
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ListarAsync();
                if (!result.Success)
                    return BadRequest(new GenericResponse<VentaGranoVM>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });

                return Json(new
                {
                    success = true,
                    data = Map<List<VentaGrano>, List<VentaGranoVM>>(result.Data)
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las ventas de grano.", "GetAllDataTable");
            }
        }

        [HttpGet]
        public override async Task<IActionResult> GetAll()
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ListarAsync();
                if (!result.Success)
                    return BadRequest(new GenericResponse<VentaGranoVM>
                    {
                        Success = false,
                        Message = result.ErrorMessage
                    });

                return Ok(new GenericResponse<VentaGranoVM>
                {
                    Success = true,
                    ListObject = Map<List<VentaGrano>, List<VentaGranoVM>>(result.Data),
                    Message = "Ventas de grano obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las ventas de grano.", "GetAll");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Listar([FromQuery] int? idCampania = null)
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ListarAsync(idCampania);
                if (!result.Success)
                    return RespuestaError<VentaGranoVM>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<VentaGranoVM>
                {
                    Success = true,
                    ListObject = Map<List<VentaGrano>, List<VentaGranoVM>>(result.Data),
                    Message = "Ventas de grano obtenidas correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener las ventas de grano.", "Listar");
            }
        }

        [HttpGet("{id:int}")]
        public override async Task<IActionResult> GetById(int id)
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.GetByIdAsync(id);
                if (!result.Success)
                    return RespuestaError<VentaGranoVM>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<VentaGranoVM>
                {
                    Success = true,
                    Object = Map<VentaGrano, VentaGranoVM>(result.Data),
                    Message = "Venta de grano encontrada."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener la venta de grano.", "GetById");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Create([FromBody] VentaGranoVM dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                if (dto == null)
                    return BadRequest(new GenericResponse<VentaGranoVM>
                    {
                        Success = false,
                        Message = "Los datos de la venta son inválidos."
                    });

                var entity = MapEntradaSegura(dto, esAlta: true);
                entity.IdMoneda = ResolverMoneda(dto);
                var result = await _service.CreateAsync(entity);
                if (!result.Success)
                    return RespuestaError<VentaGranoVM>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<VentaGranoVM>
                {
                    Success = true,
                    Object = Map<VentaGrano, VentaGranoVM>(result.Data),
                    Message = "Venta de grano registrada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo registrar la venta de grano.", "Create");
            }
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Update([FromBody] VentaGranoVM dto)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                if (dto == null)
                    return BadRequest(new GenericResponse<VentaGranoVM>
                    {
                        Success = false,
                        Message = "Los datos de la venta son inválidos."
                    });

                var entity = MapEntradaSegura(dto, esAlta: false);
                entity.IdMoneda = ResolverMoneda(dto);
                var result = await _service.UpdateAsync(entity);
                if (!result.Success)
                    return RespuestaError<VentaGranoVM>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<VentaGranoVM>
                {
                    Success = true,
                    Object = Map<VentaGrano, VentaGranoVM>(result.Data),
                    Message = "Venta de grano actualizada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo actualizar la venta de grano.", "Update");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Anular([FromBody] AnularVentaGranoRequest? request)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                if (request == null)
                    return BadRequest(new GenericResponse<object>
                    {
                        Success = false,
                        Message = "Los datos de anulación son inválidos."
                    });

                var result = await _service.AnularAsync(request.Id, request.Motivo);
                if (!result.Success)
                    return RespuestaError<object>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<object>
                {
                    Success = true,
                    Message = "Venta de grano anulada correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo anular la venta de grano.", "Anular");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Resumen([FromQuery] int? idCampania = null)
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.ObtenerResumenAsync(idCampania);
                if (!result.Success)
                    return RespuestaError<VentaGranoResumenDto>(result.ErrorCode, result.ErrorMessage);

                return Ok(new GenericResponse<VentaGranoResumenDto>
                {
                    Success = true,
                    Object = result.Data,
                    Message = "Resumen de ventas obtenido correctamente."
                });
            }
            catch (AccessViolationException) { throw; }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el resumen de ventas.", "Resumen");
            }
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public override Task<IActionResult> Delete(int id)
        {
            try
            {
                ValidarAutorizacion(new[] { Roles.Administrador });
                return Task.FromResult<IActionResult>(BadRequest(new GenericResponse<object>
                {
                    Success = false,
                    Message = "Las ventas de grano se anulan; no se eliminan físicamente."
                }));
            }
            catch (AccessViolationException) { throw; }
        }

        private static int ResolverMoneda(VentaGranoVM dto)
        {
            if (dto.EsDolar)
                return (int)Monedas.DolarOficial;
            return dto.IdMoneda != 0 ? dto.IdMoneda : (int)Monedas.Peso;
        }

        private IActionResult RespuestaError<T>(string? errorCode, string? message)
        {
            var body = new GenericResponse<T> { Success = false, Message = message ?? "Error en la venta de grano." };
            return errorCode switch
            {
                "NOT_FOUND" => NotFound(body),
                "NO_CAMPAIGN" => BadRequest(body),
                "VALIDATION_ERROR" => BadRequest(body),
                "SAVE_FAILED" => BadRequest(body),
                _ => StatusCode(StatusCodes.Status500InternalServerError, body)
            };
        }
    }
}
