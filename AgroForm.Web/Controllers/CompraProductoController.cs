using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Web.Models;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Controllers
{
    [Authorize(AuthenticationSchemes = "AgroFormAuth")]
    public class CompraProductoController : BaseController<CompraProducto, CompraProductoVM, ICompraProductoService>
    {
        public CompraProductoController(ILogger<CompraProductoController> logger, ICompraProductoService service)
            : base(logger, service)
        {
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpGet]
        public override async Task<IActionResult> GetAll()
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
                return HandleException(ex, "No se pudieron obtener las compras.", "GetAll");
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
                return HandleException(ex, "No se pudo obtener la compra.", "GetById");
            }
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

        [HttpPost]
        [ValidateAntiForgeryToken]
        public override async Task<IActionResult> Create([FromBody] CompraProductoVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
                gResponse.Success = false;
                gResponse.Message = $"Ah ocurrido un error: {string.Join(", ", errors)}";
                return BadRequest(gResponse);
            }

            try
            {
                var entity = MapEntradaSegura(dto, esAlta: true);
                entity.IdMoneda = dto.EsDolar ? (int)Monedas.DolarOficial : (int)Monedas.Peso;

                var result = await _service.CreateAsync(entity);
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Object = null;
                    gResponse.Message = result.ErrorMessage;
                    return result.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.Object = Mapear(result.Data);
                gResponse.Message = "Registro creado correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo crear la compra.", "Create");
            }
        }

        private static CompraProductoVM Mapear(CompraProducto compra)
        {
            var vm = compra.Adapt<CompraProductoVM>();
            vm.DepositoNombre = compra.Deposito?.Nombre;
            vm.CampaniaNombre = compra.Campania?.Nombre;
            vm.EsDolar = compra.IdMoneda == (int)Monedas.DolarOficial;
            vm.Detalles = compra.Detalles
                .Select(d =>
                {
                    var detalleVm = d.Adapt<CompraProductoDetalleVM>();
                    detalleVm.ProductoNombre = d.Producto?.Nombre;
                    return detalleVm;
                })
                .ToList();
            return vm;
        }
    }
}
