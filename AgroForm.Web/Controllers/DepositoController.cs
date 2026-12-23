using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class DepositoController : BaseController<Deposito, DepositoVM, IDepositoService>
    {
        public DepositoController(ILogger<DepositoController> logger, IDepositoService service)
            : base(logger, service)
        {
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Update([FromBody] DepositoVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            var entity = MapEntradaSegura(dto, esAlta: false);
            var result = await _service.UpdateAsync(entity);
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return result.ErrorCode == "NOT_FOUND"
                    ? NotFound(gResponse)
                    : BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.Object = Map<Deposito, DepositoVM>(result.Data);
            gResponse.Message = "Registro actualizado correctamente";
            return Ok(gResponse);
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            var result = await _service.DeleteAsync(id);
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return result.ErrorCode == "NOT_FOUND"
                    ? NotFound(gResponse)
                    : BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.Message = "Registro eliminado correctamente";
            return Ok(gResponse);
        }

        [HttpGet]
        public async Task<IActionResult> GetActivos()
        {
            try
            {
                ValidarAutorizacion();

                var result = await _service.GetAllAsync();
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.ListObject = result.Data
                    .Where(d => d.Activo)
                    .OrderByDescending(d => d.EsPredeterminado)
                    .ThenBy(d => d.Nombre)
                    .Select(d => Map<Deposito, DepositoVM>(d))
                    .ToList();
                gResponse.Message = "Depósitos activos obtenidos correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los depósitos activos.", "GetActivos");
            }
        }
    }
}
