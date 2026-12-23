using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Libro de movimientos y saldos de stock por producto/depósito. El stock
    /// negativo está permitido por decisión de producto: nunca se bloquea una
    /// operación por falta de saldo. Los métodos de labor son mutaciones sin
    /// SaveChanges para que ActividadService los guarde en su transacción.
    /// </summary>
    public class StockService : ServiceBase<MovimientoStock>, IStockService
    {
        private readonly IDepositoService _depositoService;

        public StockService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<MovimientoStock>> logger,
            IUserContext userContext,
            IDepositoService depositoService)
            : base(unitOfWork, logger, userContext)
        {
            _depositoService = depositoService;
        }

        public async Task<OperationResult<List<StockProductoDeposito>>> GetStockAsync(int? idProducto = null, int? idDeposito = null)
        {
            try
            {
                var validacion = await ValidarFiltrosStockAsync(idProducto, idDeposito);
                if (!validacion.Success)
                    return OperationResult<List<StockProductoDeposito>>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                var query = _unitOfWork.Repository<StockProductoDeposito>().Query()
                    .AsNoTracking()
                    .Include(s => s.Producto)
                    .Include(s => s.Deposito)
                    .AsQueryable();

                if (idProducto.HasValue)
                    query = query.Where(s => s.IdProducto == idProducto.Value);
                if (idDeposito.HasValue)
                    query = query.Where(s => s.IdDeposito == idDeposito.Value);

                var list = await query.OrderBy(s => s.Id).ToListAsync();

                return OperationResult<List<StockProductoDeposito>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar stock");
                return OperationResult<List<StockProductoDeposito>>.Failure(
                    "No se pudo consultar el stock.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<MovimientoStock>>> BuscarAsync(
            int? idProducto = null,
            int? idDeposito = null,
            int? idCampania = null,
            TipoMovimientoStockEnum? tipo = null)
        {
            try
            {
                var validacion = await ValidarFiltrosStockAsync(idProducto, idDeposito);
                if (!validacion.Success)
                    return OperationResult<List<MovimientoStock>>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                if (idCampania.HasValue)
                {
                    var campaniaValida = idCampania.Value > 0
                        && await _unitOfWork.Repository<Campania>().Query()
                            .AnyAsync(c => c.Id == idCampania.Value);
                    if (!campaniaValida)
                    {
                        return OperationResult<List<MovimientoStock>>.Failure(
                            "La campaña no existe o no pertenece a su licencia.", "NOT_FOUND");
                    }
                }

                var query = _repository.Query()
                    .AsNoTracking()
                    .Include(m => m.Producto)
                    .Include(m => m.Deposito)
                    .Include(m => m.Campania)
                    .AsQueryable();

                if (idProducto.HasValue)
                    query = query.Where(m => m.IdProducto == idProducto.Value);
                if (idDeposito.HasValue)
                    query = query.Where(m => m.IdDeposito == idDeposito.Value);
                if (idCampania.HasValue)
                    query = query.Where(m => m.IdCampania == idCampania.Value);
                if (tipo.HasValue)
                    query = query.Where(m => m.Tipo == tipo.Value);

                var list = await query
                    .OrderByDescending(m => m.Fecha)
                    .ThenByDescending(m => m.Id)
                    .ToListAsync();

                return OperationResult<List<MovimientoStock>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al buscar movimientos de stock");
                return OperationResult<List<MovimientoStock>>.Failure(
                    "No se pudieron consultar los movimientos de stock.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<MovimientoStock>> GetByIdAsync(int id)
        {
            try
            {
                var entity = await _repository.Query()
                    .AsNoTracking()
                    .Include(m => m.Producto)
                    .Include(m => m.Deposito)
                    .Include(m => m.Campania)
                    .FirstOrDefaultAsync(m => m.Id == id);
                if (entity == null)
                    return OperationResult<MovimientoStock>.Failure("No se encontró el registro", "NOT_FOUND");

                return OperationResult<MovimientoStock>.SuccessResult(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer el movimiento de stock con ID {Id}", id);
                return OperationResult<MovimientoStock>.Failure("No se pudo leer el registro.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<List<MovimientoStock>>> GetAllWithDetailsAsync()
        {
            return await BuscarAsync();
        }

        public override async Task<OperationResult<MovimientoStock>> GetByIdWithDetailsAsync(int id)
        {
            return await GetByIdAsync(id);
        }

        public async Task<OperationResult<MovimientoStock>> RegistrarAjusteAsync(
            int idProducto,
            int? idDeposito,
            decimal cantidad,
            string? observacion)
        {
            IDbContextTransaction? transaccion = null;
            try
            {
                if (cantidad == 0)
                    return OperationResult<MovimientoStock>.Failure(
                        "La cantidad del ajuste no puede ser cero.", "VALIDATION_ERROR");

                if (string.IsNullOrWhiteSpace(observacion))
                    return OperationResult<MovimientoStock>.Failure(
                        "El motivo del ajuste es obligatorio.", "VALIDATION_ERROR");

                var productoResult = await ValidarProductoAsync(idProducto);
                if (!productoResult.Success)
                    return OperationResult<MovimientoStock>.Failure(productoResult.ErrorMessage, productoResult.ErrorCode);

                var depositoResult = await ResolverDepositoAsync(idDeposito);
                if (!depositoResult.Success)
                    return OperationResult<MovimientoStock>.Failure(depositoResult.ErrorMessage, depositoResult.ErrorCode);

                var campaniaResult = await ObtenerCampaniaActivaAsync();
                if (!campaniaResult.Success)
                    return OperationResult<MovimientoStock>.Failure(campaniaResult.ErrorMessage, campaniaResult.ErrorCode);

                transaccion = _unitOfWork.Context.Database.IsRelational()
                    && _unitOfWork.Context.Database.CurrentTransaction == null
                    ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                    : null;

                var producto = productoResult.Data;
                var deposito = depositoResult.Data;
                var campania = campaniaResult.Data;

                var stock = await ObtenerStockParaActualizarAsync(producto.Id, deposito.Id);
                stock.Cantidad += cantidad;

                var costo = await ObtenerCostoUnitarioAsync(producto);
                var movimiento = await AgregarMovimientoAsync(
                    producto,
                    deposito.Id,
                    TipoMovimientoStockEnum.Ajuste,
                    cantidad,
                    campania,
                    DateOnly.FromDateTime(TimeHelper.GetArgentinaTime()),
                    costo,
                    (int)_userContext.User.Moneda,
                    observacion!.Trim(),
                    idLabor: null,
                    idTipoActividad: null,
                    idCompraProducto: null,
                    idCompraDetalle: null);

                await _unitOfWork.SaveAsync();

                if (transaccion != null)
                    await transaccion.CommitAsync();

                return OperationResult<MovimientoStock>.SuccessResult(movimiento);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar ajuste de stock para producto {IdProducto}", idProducto);
                return OperationResult<MovimientoStock>.Failure(
                    "No se pudo registrar el ajuste de stock.", "DATABASE_ERROR");
            }
            finally
            {
                if (transaccion != null)
                    await transaccion.DisposeAsync();
            }
        }

        public async Task<OperationResult<List<MovimientoStock>>> RegistrarTransferenciaAsync(
            int idProducto,
            int idDepositoOrigen,
            int idDepositoDestino,
            decimal cantidad,
            string? observacion)
        {
            IDbContextTransaction? transaccion = null;
            try
            {
                if (cantidad <= 0)
                {
                    return OperationResult<List<MovimientoStock>>.Failure(
                        "La cantidad de la transferencia debe ser mayor a cero.", "VALIDATION_ERROR");
                }

                if (idDepositoOrigen <= 0 || idDepositoDestino <= 0 || idDepositoOrigen == idDepositoDestino)
                {
                    return OperationResult<List<MovimientoStock>>.Failure(
                        "Los depósitos de origen y destino deben ser distintos y válidos.", "VALIDATION_ERROR");
                }

                var productoResult = await ValidarProductoAsync(idProducto);
                if (!productoResult.Success)
                    return OperationResult<List<MovimientoStock>>.Failure(productoResult.ErrorMessage, productoResult.ErrorCode);

                var origenResult = await ResolverDepositoAsync(idDepositoOrigen);
                if (!origenResult.Success)
                    return OperationResult<List<MovimientoStock>>.Failure(origenResult.ErrorMessage, origenResult.ErrorCode);

                var destinoResult = await ResolverDepositoAsync(idDepositoDestino);
                if (!destinoResult.Success)
                    return OperationResult<List<MovimientoStock>>.Failure(destinoResult.ErrorMessage, destinoResult.ErrorCode);

                var campaniaResult = await ObtenerCampaniaActivaAsync();
                if (!campaniaResult.Success)
                    return OperationResult<List<MovimientoStock>>.Failure(campaniaResult.ErrorMessage, campaniaResult.ErrorCode);

                transaccion = _unitOfWork.Context.Database.IsRelational()
                    && _unitOfWork.Context.Database.CurrentTransaction == null
                    ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                    : null;

                var producto = productoResult.Data;
                var origen = origenResult.Data;
                var destino = destinoResult.Data;
                var campania = campaniaResult.Data;
                var fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime());
                var monedaId = (int)_userContext.User.Moneda;
                var costo = await ObtenerCostoUnitarioAsync(producto);
                var motivo = string.IsNullOrWhiteSpace(observacion)
                    ? "Transferencia entre depósitos"
                    : observacion!.Trim();

                // Bloquear siempre en orden de IdDeposito para evitar deadlocks
                // entre transferencias cruzadas concurrentes.
                var idPrimero = Math.Min(origen.Id, destino.Id);
                var idSegundo = Math.Max(origen.Id, destino.Id);
                var stockPrimero = await ObtenerStockParaActualizarAsync(producto.Id, idPrimero);
                var stockSegundo = await ObtenerStockParaActualizarAsync(producto.Id, idSegundo);
                var stockOrigen = origen.Id == idPrimero ? stockPrimero : stockSegundo;
                var stockDestino = destino.Id == idPrimero ? stockPrimero : stockSegundo;
                stockOrigen.Cantidad -= cantidad;
                stockDestino.Cantidad += cantidad;

                var salida = await AgregarMovimientoAsync(
                    producto,
                    origen.Id,
                    TipoMovimientoStockEnum.Transferencia,
                    -cantidad,
                    campania,
                    fecha,
                    costo,
                    monedaId,
                    motivo);
                var entrada = await AgregarMovimientoAsync(
                    producto,
                    destino.Id,
                    TipoMovimientoStockEnum.Transferencia,
                    cantidad,
                    campania,
                    fecha,
                    costo,
                    monedaId,
                    motivo);

                await _unitOfWork.SaveAsync();

                if (transaccion != null)
                    await transaccion.CommitAsync();

                return OperationResult<List<MovimientoStock>>.SuccessResult(new List<MovimientoStock> { salida, entrada });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al transferir stock del producto {IdProducto}", idProducto);
                return OperationResult<List<MovimientoStock>>.Failure(
                    "No se pudo registrar la transferencia de stock.", "DATABASE_ERROR");
            }
            finally
            {
                if (transaccion != null)
                    await transaccion.DisposeAsync();
            }
        }

        public async Task<OperationResult<MovimientoStock>> RegistrarEntradaCompraAsync(
            CompraProducto compra,
            CompraProductoDetalle detalle)
        {
            try
            {
                if (compra == null || detalle == null || compra.Id <= 0 || detalle.Id <= 0)
                {
                    return OperationResult<MovimientoStock>.Failure(
                        "La compra o su detalle no son válidos.", "VALIDATION_ERROR");
                }

                if (detalle.Cantidad <= 0)
                {
                    return OperationResult<MovimientoStock>.Failure(
                        "La cantidad de la compra debe ser mayor a cero.", "VALIDATION_ERROR");
                }

                var productoResult = await ValidarProductoAsync(detalle.IdProducto);
                if (!productoResult.Success)
                    return OperationResult<MovimientoStock>.Failure(productoResult.ErrorMessage, productoResult.ErrorCode);

                var depositoResult = await ResolverDepositoAsync(compra.IdDeposito);
                if (!depositoResult.Success)
                    return OperationResult<MovimientoStock>.Failure(depositoResult.ErrorMessage, depositoResult.ErrorCode);

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .FirstOrDefaultAsync(c => c.Id == compra.IdCampania);
                if (campania == null)
                {
                    return OperationResult<MovimientoStock>.Failure(
                        "La campaña de la compra no existe o no pertenece a su licencia.", "NOT_FOUND");
                }

                var producto = productoResult.Data;
                var deposito = depositoResult.Data;
                var stock = await ObtenerStockParaActualizarAsync(producto.Id, deposito.Id);
                stock.Cantidad += detalle.Cantidad;

                var movimiento = await AgregarMovimientoAsync(
                    producto,
                    deposito.Id,
                    TipoMovimientoStockEnum.Compra,
                    detalle.Cantidad,
                    campania,
                    compra.Fecha,
                    detalle.PrecioUnitario,
                    compra.IdMoneda,
                    $"Compra de {producto.Nombre}",
                    idLabor: null,
                    idTipoActividad: null,
                    idCompraProducto: compra.Id,
                    idCompraDetalle: detalle.Id);

                await _unitOfWork.SaveAsync();

                return OperationResult<MovimientoStock>.SuccessResult(movimiento);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar la entrada de stock de la compra");
                return OperationResult<MovimientoStock>.Failure(
                    "No se pudo registrar la entrada de stock de la compra.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<MovimientoStock>> RegistrarReversionCompraAsync(
            CompraProducto compra,
            CompraProductoDetalle detalle,
            DateOnly fecha)
        {
            try
            {
                if (compra == null || detalle == null || detalle.IdProducto <= 0)
                {
                    return OperationResult<MovimientoStock>.Failure(
                        "La compra o su detalle no son válidos.", "VALIDATION_ERROR");
                }

                var productoResult = await ValidarProductoAsync(detalle.IdProducto);
                if (!productoResult.Success)
                    return OperationResult<MovimientoStock>.Failure(productoResult.ErrorMessage, productoResult.ErrorCode);

                var depositoResult = await ResolverDepositoAsync(compra.IdDeposito);
                if (!depositoResult.Success)
                    return OperationResult<MovimientoStock>.Failure(depositoResult.ErrorMessage, depositoResult.ErrorCode);

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .FirstOrDefaultAsync(c => c.Id == compra.IdCampania);
                if (campania == null)
                {
                    return OperationResult<MovimientoStock>.Failure(
                        "La campaña de la compra no existe o no pertenece a su licencia.", "NOT_FOUND");
                }

                var producto = productoResult.Data;
                var deposito = depositoResult.Data;
                var stock = await ObtenerStockParaActualizarAsync(producto.Id, deposito.Id);
                stock.Cantidad -= detalle.Cantidad;

                var movimiento = await AgregarMovimientoAsync(
                    producto,
                    deposito.Id,
                    TipoMovimientoStockEnum.Devolucion,
                    -detalle.Cantidad,
                    campania,
                    fecha,
                    detalle.PrecioUnitario,
                    compra.IdMoneda,
                    $"Reversión de compra: {producto.Nombre}",
                    idLabor: null,
                    idTipoActividad: null,
                    idCompraProducto: compra.Id,
                    idCompraDetalle: detalle.Id);

                await _unitOfWork.SaveAsync();

                return OperationResult<MovimientoStock>.SuccessResult(movimiento);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al revertir stock de la compra");
                return OperationResult<MovimientoStock>.Failure(
                    "No se pudo registrar la reversión de stock de la compra.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> ValidarConsumoLaborAsync(ILabor labor)
        {
            try
            {
                if (labor is not ILaborConConsumoStock consumo)
                    return OperationResult.SuccessResult();

                if (!consumo.IdProductoStock.HasValue && !consumo.CantidadProductoStock.HasValue)
                    return OperationResult.SuccessResult();

                if (!consumo.IdProductoStock.HasValue)
                {
                    return OperationResult.Failure(
                        "Debe indicar el producto de stock consumido por la labor.", "VALIDATION_ERROR");
                }

                var productoResult = await ValidarProductoAsync(consumo.IdProductoStock.Value);
                if (!productoResult.Success)
                    return OperationResult.Failure(productoResult.ErrorMessage, productoResult.ErrorCode);

                if (!consumo.CantidadProductoStock.HasValue || consumo.CantidadProductoStock.Value <= 0)
                {
                    return OperationResult.Failure(
                        "La cantidad de producto de stock debe ser mayor a cero.", "VALIDATION_ERROR");
                }

                if (consumo.IdDepositoStock.HasValue)
                {
                    var depositoResult = await ResolverDepositoAsync(consumo.IdDepositoStock);
                    if (!depositoResult.Success)
                        return OperationResult.Failure(depositoResult.ErrorMessage, depositoResult.ErrorCode);
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar el consumo de stock de la labor");
                return OperationResult.Failure("No se pudo validar el consumo de stock.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> SincronizarConsumoLaborAsync(ILabor labor)
        {
            try
            {
                var validacion = await ValidarConsumoLaborAsync(labor);
                if (!validacion.Success)
                    return validacion;

                if (labor is not ILaborConConsumoStock consumo)
                    return OperationResult.SuccessResult();

                if (labor.Id <= 0)
                {
                    return OperationResult.Failure(
                        "La labor no está guardada para registrar su consumo de stock.", "VALIDATION_ERROR");
                }

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .FirstOrDefaultAsync(c => c.Id == labor.IdCampania);
                if (campania == null)
                {
                    return OperationResult.Failure(
                        "La campaña de la labor no existe o no pertenece a su licencia.", "NOT_FOUND");
                }

                var movimientos = await _repository.Query()
                    .AsNoTracking()
                    .Where(m => m.IdLabor == labor.Id && m.IdTipoActividad == labor.IdTipoActividad)
                    .ToListAsync();

                var actual = movimientos
                    .GroupBy(m => (m.IdProducto, m.IdDeposito))
                    .ToDictionary(g => g.Key, g => g.Sum(m => m.Cantidad));

                var deseados = new Dictionary<(int IdProducto, int IdDeposito), decimal>();
                if (consumo.IdProductoStock.HasValue)
                {
                    var producto = (await ValidarProductoAsync(consumo.IdProductoStock.Value)).Data!;
                    var depositoResult = await ResolverDepositoAsync(consumo.IdDepositoStock);
                    if (!depositoResult.Success)
                        return OperationResult.Failure(depositoResult.ErrorMessage, depositoResult.ErrorCode);

                    deseados[(producto.Id, depositoResult.Data.Id)] =
                        -(consumo.CantidadProductoStock ?? 0m);
                }

                var fecha = labor.Fecha == default
                    ? DateOnly.FromDateTime(TimeHelper.GetArgentinaTime())
                    : DateOnly.FromDateTime(labor.Fecha);
                var monedaId = (int)_userContext.User.Moneda;

                foreach (var clave in actual.Keys.Union(deseados.Keys).ToList())
                {
                    var cantidadActual = actual.TryGetValue(clave, out var valorActual) ? valorActual : 0m;
                    var cantidadDeseada = deseados.TryGetValue(clave, out var valorDeseado) ? valorDeseado : 0m;
                    var delta = cantidadDeseada - cantidadActual;
                    if (delta == 0)
                        continue;

                    var productoResult = await ValidarProductoAsync(clave.IdProducto);
                    if (!productoResult.Success)
                        return OperationResult.Failure(productoResult.ErrorMessage, productoResult.ErrorCode);

                    var depositoResult = await ResolverDepositoAsync(clave.IdDeposito);
                    if (!depositoResult.Success)
                        return OperationResult.Failure(depositoResult.ErrorMessage, depositoResult.ErrorCode);

                    var stock = await ObtenerStockParaActualizarAsync(clave.IdProducto, clave.IdDeposito);
                    stock.Cantidad += delta;

                    var costo = await ObtenerCostoUnitarioAsync(productoResult.Data);
                    var tipo = cantidadActual == 0
                        ? TipoMovimientoStockEnum.Consumo
                        : cantidadDeseada == 0
                            ? TipoMovimientoStockEnum.Devolucion
                            : TipoMovimientoStockEnum.Ajuste;
                    var observacion = tipo switch
                    {
                        TipoMovimientoStockEnum.Consumo => "Consumo por labor",
                        TipoMovimientoStockEnum.Devolucion => "Reversión de consumo por edición de labor",
                        _ => "Ajuste de consumo por edición de labor"
                    };

                    await AgregarMovimientoAsync(
                        productoResult.Data,
                        clave.IdDeposito,
                        tipo,
                        delta,
                        campania,
                        fecha,
                        costo,
                        monedaId,
                        observacion,
                        idLabor: labor.Id,
                        idTipoActividad: labor.IdTipoActividad,
                        idCompraProducto: null,
                        idCompraDetalle: null);
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al sincronizar el consumo de stock de la labor {Id}", labor.Id);
                return OperationResult.Failure(
                    "No se pudo registrar el consumo de stock de la labor.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> RevertirConsumoLaborAsync(int idLabor, int idTipoActividad)
        {
            try
            {
                var movimientos = await _repository.Query()
                    .AsNoTracking()
                    .Where(m => m.IdLabor == idLabor && m.IdTipoActividad == idTipoActividad)
                    .ToListAsync();
                if (movimientos.Count == 0)
                    return OperationResult.SuccessResult();

                var porProductoDeposito = movimientos
                    .GroupBy(m => (m.IdProducto, m.IdDeposito))
                    .Select(g => new { Clave = g.Key, Cantidad = g.Sum(m => m.Cantidad) })
                    .Where(x => x.Cantidad != 0)
                    .ToList();
                if (porProductoDeposito.Count == 0)
                    return OperationResult.SuccessResult();

                if (!_userContext.IdCampaña.HasValue)
                {
                    return OperationResult.Failure(
                        "No hay una campaña activa para revertir el consumo de stock.", "NO_CAMPAIGN");
                }

                var idCampania = _userContext.IdCampaña.Value;
                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .FirstOrDefaultAsync(c => c.Id == idCampania);
                if (campania == null)
                {
                    return OperationResult.Failure(
                        "La campaña activa no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                }

                var fecha = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime());
                var monedaId = (int)_userContext.User.Moneda;

                foreach (var item in porProductoDeposito)
                {
                    var productoResult = await ValidarProductoAsync(item.Clave.IdProducto);
                    if (!productoResult.Success)
                        return OperationResult.Failure(productoResult.ErrorMessage, productoResult.ErrorCode);

                    var depositoResult = await ResolverDepositoAsync(item.Clave.IdDeposito);
                    if (!depositoResult.Success)
                        return OperationResult.Failure(depositoResult.ErrorMessage, depositoResult.ErrorCode);

                    var delta = -item.Cantidad;
                    var stock = await ObtenerStockParaActualizarAsync(item.Clave.IdProducto, item.Clave.IdDeposito);
                    stock.Cantidad += delta;

                    var costo = await ObtenerCostoUnitarioAsync(productoResult.Data);
                    await AgregarMovimientoAsync(
                        productoResult.Data,
                        item.Clave.IdDeposito,
                        TipoMovimientoStockEnum.Devolucion,
                        delta,
                        campania,
                        fecha,
                        costo,
                        monedaId,
                        "Reversión de consumo por eliminación de labor",
                        idLabor: idLabor,
                        idTipoActividad: idTipoActividad,
                        idCompraProducto: null,
                        idCompraDetalle: null);
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al revertir el consumo de stock de la labor {Id}", idLabor);
                return OperationResult.Failure(
                    "No se pudo revertir el consumo de stock de la labor.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult> ValidarFiltrosStockAsync(int? idProducto, int? idDeposito)
        {
            if (idProducto.HasValue)
            {
                var producto = await ValidarProductoAsync(idProducto.Value);
                if (!producto.Success)
                    return OperationResult.Failure(producto.ErrorMessage, producto.ErrorCode);
            }

            if (idDeposito.HasValue)
            {
                if (idDeposito.Value <= 0)
                {
                    return OperationResult.Failure(
                        "El depósito no existe o no pertenece a su licencia.", "NOT_FOUND");
                }

                var existe = await _unitOfWork.Repository<Deposito>().Query()
                    .AnyAsync(d => d.Id == idDeposito.Value);
                if (!existe)
                {
                    return OperationResult.Failure(
                        "El depósito no existe o no pertenece a su licencia.", "NOT_FOUND");
                }
            }

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult<Producto>> ValidarProductoAsync(int idProducto)
        {
            if (idProducto <= 0)
            {
                return OperationResult<Producto>.Failure(
                    "El producto no existe o no pertenece a su licencia.", "NOT_FOUND");
            }

            var producto = await _unitOfWork.Repository<Producto>().Query()
                .FirstOrDefaultAsync(p => p.Id == idProducto);
            if (producto == null)
            {
                return OperationResult<Producto>.Failure(
                    "El producto no existe o no pertenece a su licencia.", "NOT_FOUND");
            }

            return OperationResult<Producto>.SuccessResult(producto);
        }

        private async Task<OperationResult<Deposito>> ResolverDepositoAsync(int? idDeposito)
        {
            if (idDeposito.HasValue)
            {
                if (idDeposito.Value <= 0)
                {
                    return OperationResult<Deposito>.Failure(
                        "El depósito no existe o no pertenece a su licencia.", "NOT_FOUND");
                }

                var deposito = await _unitOfWork.Repository<Deposito>().Query()
                    .FirstOrDefaultAsync(d => d.Id == idDeposito.Value);
                if (deposito == null)
                {
                    return OperationResult<Deposito>.Failure(
                        "El depósito no existe o no pertenece a su licencia.", "NOT_FOUND");
                }

                return OperationResult<Deposito>.SuccessResult(deposito);
            }

            return await _depositoService.ObtenerDepositoPredeterminadoAsync();
        }

        private async Task<OperationResult<Campania>> ObtenerCampaniaActivaAsync()
        {
            if (!_userContext.IdCampaña.HasValue)
            {
                return OperationResult<Campania>.Failure(
                    "No hay una campaña activa para registrar el movimiento de stock.", "NO_CAMPAIGN");
            }

            var idCampania = _userContext.IdCampaña.Value;
            var campania = await _unitOfWork.Repository<Campania>().Query()
                .FirstOrDefaultAsync(c => c.Id == idCampania);
            if (campania == null)
            {
                return OperationResult<Campania>.Failure(
                    "La campaña activa no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
            }

            return OperationResult<Campania>.SuccessResult(campania);
        }

        private async Task<StockProductoDeposito> ObtenerStockParaActualizarAsync(int idProducto, int idDeposito)
        {
            var local = _unitOfWork.Context.ChangeTracker.Entries<StockProductoDeposito>()
                .FirstOrDefault(e => e.State != EntityState.Deleted
                    && e.Entity.IdProducto == idProducto
                    && e.Entity.IdDeposito == idDeposito);
            if (local != null)
                return local.Entity;

            var repo = _unitOfWork.Repository<StockProductoDeposito>();
            StockProductoDeposito? stock;
            if (_unitOfWork.Context.Database.IsRelational())
            {
                // Lectura con bloqueo de actualización y de rango (HOLDLOCK) sobre
                // el índice único: serializa incrementos concurrentes y también la
                // creación simultánea de la primera fila producto/depósito.
                stock = await _unitOfWork.Context.Set<StockProductoDeposito>()
                    .FromSqlInterpolated($@"SELECT * FROM dbo.StockProductoDeposito WITH (UPDLOCK, HOLDLOCK)
                        WHERE IdProducto = {idProducto} AND IdDeposito = {idDeposito}")
                    .FirstOrDefaultAsync();
            }
            else
            {
                stock = await repo.Query()
                    .FirstOrDefaultAsync(s => s.IdProducto == idProducto && s.IdDeposito == idDeposito);
            }

            if (stock == null)
            {
                stock = new StockProductoDeposito
                {
                    IdProducto = idProducto,
                    IdDeposito = idDeposito,
                    Cantidad = 0m
                };
                await repo.AddAsync(stock);
            }

            return stock;
        }

        private async Task<decimal?> ObtenerCostoUnitarioAsync(Producto producto)
        {
            if (producto.CostoReferencia.HasValue)
                return producto.CostoReferencia;

            return await _repository.Query()
                .AsNoTracking()
                .Where(m => m.IdProducto == producto.Id
                    && m.Tipo == TipoMovimientoStockEnum.Compra
                    && m.CostoUnitario != null)
                .OrderByDescending(m => m.Fecha)
                .ThenByDescending(m => m.Id)
                .Select(m => m.CostoUnitario)
                .FirstOrDefaultAsync();
        }

        private async Task<MovimientoStock> AgregarMovimientoAsync(
            Producto producto,
            int idDeposito,
            TipoMovimientoStockEnum tipo,
            decimal cantidad,
            Campania campania,
            DateOnly fecha,
            decimal? costoUnitario,
            int idMoneda,
            string observacion,
            int? idLabor = null,
            int? idTipoActividad = null,
            int? idCompraProducto = null,
            int? idCompraDetalle = null)
        {
            if (observacion.Length > 500)
                observacion = observacion[..500];

            var movimiento = new MovimientoStock
            {
                IdProducto = producto.Id,
                IdDeposito = idDeposito,
                Tipo = tipo,
                Cantidad = cantidad,
                CostoUnitario = costoUnitario,
                CostoTotal = costoUnitario.HasValue ? costoUnitario.Value * Math.Abs(cantidad) : null,
                IdMoneda = idMoneda,
                IdCampania = campania.Id,
                IdLabor = idLabor,
                IdTipoActividad = idTipoActividad,
                IdCompraProducto = idCompraProducto,
                IdCompraProductoDetalle = idCompraDetalle,
                Observacion = observacion,
                Fecha = fecha
            };
            await _repository.AddAsync(movimiento);
            return movimiento;
        }
    }
}
