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
    public class MovimientoStockController : BaseController<MovimientoStock, MovimientoStockVM, IStockService>
    {
        private const string MensajeOperacionNoPermitida =
            "Los movimientos de stock se registran mediante Ajuste o Transferencia.";

        public MovimientoStockController(ILogger<MovimientoStockController> logger, IStockService service)
            : base(logger, service)
        {
        }

        [HttpGet]
        public IActionResult Index() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public override Task<IActionResult> Create([FromBody] MovimientoStockVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            gResponse.Success = false;
            gResponse.Message = MensajeOperacionNoPermitida;
            return Task.FromResult<IActionResult>(BadRequest(gResponse));
        }

        [HttpPut]
        [ValidateAntiForgeryToken]
        public override Task<IActionResult> Update([FromBody] MovimientoStockVM dto)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            gResponse.Success = false;
            gResponse.Message = MensajeOperacionNoPermitida;
            return Task.FromResult<IActionResult>(BadRequest(gResponse));
        }

        [HttpDelete("{id}")]
        [ValidateAntiForgeryToken]
        public override Task<IActionResult> Delete(int id)
        {
            ValidarAutorizacion(new[] { Roles.Administrador });
            gResponse.Success = false;
            gResponse.Message = "Los movimientos de stock no se eliminan; registre un movimiento compensatorio.";
            return Task.FromResult<IActionResult>(BadRequest(gResponse));
        }

        [HttpGet]
        public override async Task<IActionResult> GetAll()
        {
            ValidarAutorizacion();

            try
            {
                var result = await _service.BuscarAsync();
                return ResponderLista(result);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron obtener los movimientos de stock.", "GetAll");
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
                return HandleException(ex, "No se pudo obtener el movimiento de stock.", "GetById");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Buscar(int? idProducto, int? idDeposito, int? idCampania, int? tipo)
        {
            ValidarAutorizacion();

            try
            {
                var result = await _service.BuscarAsync(
                    idProducto,
                    idDeposito,
                    idCampania,
                    tipo.HasValue ? (TipoMovimientoStockEnum?)tipo.Value : null);
                return ResponderLista(result);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudieron buscar los movimientos de stock.", "Buscar");
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetStock(int? idProducto, int? idDeposito)
        {
            ValidarAutorizacion();

            var response = new GenericResponse<StockProductoDepositoVM>();
            try
            {
                var result = await _service.GetStockAsync(idProducto, idDeposito);
                if (!result.Success)
                {
                    response.Success = false;
                    response.Message = result.ErrorMessage;
                    return result.ErrorCode == "NOT_FOUND"
                        ? NotFound(response)
                        : BadRequest(response);
                }

                response.Success = true;
                response.ListObject = result.Data
                    .Select(s =>
                    {
                        var vm = s.Adapt<StockProductoDepositoVM>();
                        vm.ProductoNombre = s.Producto?.Nombre;
                        vm.DepositoNombre = s.Deposito?.Nombre;
                        vm.StockMinimo = s.Producto?.StockMinimo;
                        return vm;
                    })
                    .ToList();
                response.Message = "Stock obtenido correctamente";
                return Ok(response);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo consultar el stock.", "GetStock");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Ajuste([FromBody] AjusteStockVM vm)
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
                var result = await _service.RegistrarAjusteAsync(
                    vm.IdProducto, vm.IdDeposito, vm.Cantidad, vm.Observacion);
                return ResponderMovimiento(result, "Ajuste de stock registrado correctamente");
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo registrar el ajuste de stock.", "Ajuste");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Transferencia([FromBody] TransferenciaStockVM vm)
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
                var result = await _service.RegistrarTransferenciaAsync(
                    vm.IdProducto, vm.IdDepositoOrigen, vm.IdDepositoDestino, vm.Cantidad, vm.Observacion);
                if (!result.Success)
                {
                    gResponse.Success = false;
                    gResponse.Message = result.ErrorMessage;
                    return result.ErrorCode == "NOT_FOUND"
                        ? NotFound(gResponse)
                        : BadRequest(gResponse);
                }

                gResponse.Success = true;
                gResponse.ListObject = result.Data.Select(Mapear).ToList();
                gResponse.Message = "Transferencia de stock registrada correctamente";
                return Ok(gResponse);
            }
            catch (AccessViolationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return HandleException(ex, "No se pudo registrar la transferencia de stock.", "Transferencia");
            }
        }

        private IActionResult ResponderLista(OperationResult<List<MovimientoStock>> result)
        {
            if (!result.Success)
            {
                gResponse.Success = false;
                gResponse.Message = result.ErrorMessage;
                return result.ErrorCode == "NOT_FOUND"
                    ? NotFound(gResponse)
                    : BadRequest(gResponse);
            }

            gResponse.Success = true;
            gResponse.ListObject = result.Data.Select(Mapear).ToList();
            gResponse.Message = "Datos obtenidos correctamente";
            return Ok(gResponse);
        }

        private IActionResult ResponderMovimiento(OperationResult<MovimientoStock> result, string mensajeExito)
        {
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
            gResponse.Message = mensajeExito;
            return Ok(gResponse);
        }

        private static MovimientoStockVM Mapear(MovimientoStock movimiento)
        {
            var vm = movimiento.Adapt<MovimientoStockVM>();
            vm.ProductoNombre = movimiento.Producto?.Nombre;
            vm.DepositoNombre = movimiento.Deposito?.Nombre;
            vm.CampaniaNombre = movimiento.Campania?.Nombre;
            return vm;
        }
    }
}
