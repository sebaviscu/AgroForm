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
    public class ProductoController : BaseController<Producto, ProductoVM, IProductoService>
    {
        public ProductoController(ILogger<ProductoController> logger, IProductoService service)
            : base(logger, service)
        {
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Update([FromBody] ProductoVM dto)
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
            gResponse.Object = Mapear(result.Data);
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
        public override async Task<IActionResult> GetAll()
        {
            try
            {
                ValidarAutorizacion(PermisosRol.Lectura);

                var result = await _service.GetAllAsync();
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.ListObject = result.Data.Select(Mapear).ToList();
                gResponse.Message = "Datos obtenidos correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los productos.", "GetAll");
            }
        }

        [HttpGet("{id}")]
        public override async Task<IActionResult> GetById(int id)
        {
            ValidarAutorizacion();

            try
            {
                var result = await _service.GetByIdAsync(id);
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return NotFound(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = Mapear(result.Data);
                gResponse.Message = "Registro encontrado";
                return Ok(gResponse);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo obtener el producto.", "GetById");
            }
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
                    .Where(p => p.Activo)
                    .Select(Mapear)
                    .ToList();
                gResponse.Message = "Productos activos obtenidos correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los productos activos.", "GetActivos");
            }
        }

        private static ProductoVM Mapear(Producto producto)
        {
            var vm = producto.Adapt<ProductoVM>();
            vm.UnidadMedidaNombre = producto.UnidadMedida?.Nombre;
            vm.CatalogoNombre = producto.Catalogo?.Nombre;
            return vm;
        }
    }
}
