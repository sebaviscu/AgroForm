using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Registro de compras de productos. Una compra con campaña activa crea un
    /// único Gasto de campaña (TipoGasto.Insumos) y aumenta el stock del depósito
    /// dentro de la misma transacción. Eliminar la compra revierte stock, borra
    /// el gasto asociado y conserva los movimientos compensatorios como historial.
    /// </summary>
    public class CompraProductoService : ServiceBase<CompraProducto>, ICompraProductoService
    {
        private readonly IMonedaService _monedaService;
        private readonly IStockService _stockService;

        public CompraProductoService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<CompraProducto>> logger,
            IUserContext userContext,
            IMonedaService monedaService,
            IStockService stockService)
            : base(unitOfWork, logger, userContext)
        {
            _monedaService = monedaService;
            _stockService = stockService;
        }

        public override async Task<OperationResult<List<CompraProducto>>> GetAllAsync()
        {
            try
            {
                var list = await GetQuery()
                    .AsNoTracking()
                    .Include(c => c.Detalles)
                        .ThenInclude(d => d.Producto)
                    .Include(c => c.Deposito)
                    .Include(c => c.Campania)
                    .Include(c => c.Gasto)
                    .OrderByDescending(c => c.Fecha)
                    .ThenByDescending(c => c.Id)
                    .ToListAsync();
                return OperationResult<List<CompraProducto>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar compras de productos");
                return OperationResult<List<CompraProducto>>.Failure(
                    "No se pudieron leer las compras.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<List<CompraProducto>>> GetAllByCamapniaAsync()
        {
            try
            {
                if (!_userContext.IdCampaña.HasValue)
                    return OperationResult<List<CompraProducto>>.SuccessResult(new List<CompraProducto>());

                var idCampania = _userContext.IdCampaña.Value;
                var list = await GetQuery()
                    .AsNoTracking()
                    .Where(c => c.IdCampania == idCampania)
                    .Include(c => c.Detalles)
                        .ThenInclude(d => d.Producto)
                    .Include(c => c.Deposito)
                    .Include(c => c.Campania)
                    .Include(c => c.Gasto)
                    .OrderByDescending(c => c.Fecha)
                    .ThenByDescending(c => c.Id)
                    .ToListAsync();
                return OperationResult<List<CompraProducto>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar compras de la campaña activa");
                return OperationResult<List<CompraProducto>>.Failure(
                    "No se pudieron leer las compras.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<CompraProducto>> GetByIdAsync(int id)
        {
            try
            {
                var entity = await GetQuery()
                    .AsNoTracking()
                    .Include(c => c.Detalles)
                        .ThenInclude(d => d.Producto)
                    .Include(c => c.Deposito)
                    .Include(c => c.Campania)
                    .Include(c => c.Gasto)
                    .FirstOrDefaultAsync(c => c.Id == id);
                if (entity == null)
                    return OperationResult<CompraProducto>.Failure("No se encontró el registro", "NOT_FOUND");

                return OperationResult<CompraProducto>.SuccessResult(entity);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer la compra con ID {Id}", id);
                return OperationResult<CompraProducto>.Failure("No se pudo leer el registro.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<CompraProducto>> CreateAsync(CompraProducto entity)
        {
            if (entity == null)
                return OperationResult<CompraProducto>.Failure("La compra es inválida.", "VALIDATION_ERROR");

            try
            {
                return await EfTransactionHelper.ExecuteAsync(_unitOfWork.Context, async () =>
                {
                    if (!_userContext.IdCampaña.HasValue)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "No hay una campaña activa para registrar la compra.", "NO_CAMPAIGN");
                    }

                    var campania = await _unitOfWork.Repository<Campania>().Query()
                        .FirstOrDefaultAsync(c => c.Id == _userContext.IdCampaña.Value);
                    if (campania == null)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "La campaña activa no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                    }

                    if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                        || campania.EstadosCampania == EstadosCamapaña.Cancelada)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "La campaña activa está finalizada o cancelada; no se pueden registrar compras.",
                            "VALIDATION_ERROR");
                    }

                    if (entity.Fecha == default)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "La fecha de la compra es obligatoria.", "VALIDATION_ERROR");
                    }

                    if (entity.IdMoneda != (int)Monedas.Peso && entity.IdMoneda != (int)Monedas.DolarOficial)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "La moneda de la compra debe ser pesos o dólares.", "VALIDATION_ERROR");
                    }

                    if (entity.IdDeposito <= 0
                        || !await _unitOfWork.Repository<Deposito>().Query().AnyAsync(d => d.Id == entity.IdDeposito))
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "El depósito no existe o no pertenece a su licencia.", "NOT_FOUND");
                    }

                    if (entity.Proveedor != null && entity.Proveedor.Length > 200)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "El proveedor no puede superar los 200 caracteres.", "VALIDATION_ERROR");
                    }

                    if (entity.NumeroComprobante != null && entity.NumeroComprobante.Length > 100)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "El número de comprobante no puede superar los 100 caracteres.", "VALIDATION_ERROR");
                    }

                    entity.NumeroRemito = string.IsNullOrWhiteSpace(entity.NumeroRemito)
                        ? null
                        : entity.NumeroRemito.Trim();
                    if (entity.NumeroRemito != null && entity.NumeroRemito.Length > 100)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "El número de remito no puede superar los 100 caracteres.", "VALIDATION_ERROR");
                    }

                    if (entity.FechaRemito.HasValue && entity.FechaRemito.Value == default)
                        entity.FechaRemito = null;

                    if (entity.Observacion != null && entity.Observacion.Length > 500)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "La observación no puede superar los 500 caracteres.", "VALIDATION_ERROR");
                    }

                    if (entity.Detalles == null || entity.Detalles.Count == 0)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "La compra debe tener al menos un detalle.", "VALIDATION_ERROR");
                    }

                    decimal total = 0m;
                    foreach (var detalle in entity.Detalles)
                    {
                        if (detalle == null)
                        {
                            return OperationResult<CompraProducto>.Failure(
                                "La compra contiene un detalle inválido.", "VALIDATION_ERROR");
                        }

                        if (detalle.IdProducto <= 0
                            || !await _unitOfWork.Repository<Producto>().Query().AnyAsync(p => p.Id == detalle.IdProducto))
                        {
                            return OperationResult<CompraProducto>.Failure(
                                "El producto no existe o no pertenece a su licencia.", "NOT_FOUND");
                        }

                        if (detalle.Cantidad <= 0)
                        {
                            return OperationResult<CompraProducto>.Failure(
                                "La cantidad de cada detalle debe ser mayor a cero.", "VALIDATION_ERROR");
                        }

                        if (detalle.PrecioUnitario <= 0)
                        {
                            return OperationResult<CompraProducto>.Failure(
                                "El precio unitario de cada detalle debe ser mayor a cero.", "VALIDATION_ERROR");
                        }

                        detalle.Subtotal = detalle.Cantidad * detalle.PrecioUnitario;
                        total += detalle.Subtotal;
                    }

                    var moneda = await _monedaService.ObtenerTipoCambioActualAsync();
                    var tipoCambio = moneda.TipoCambioReferencia;
                    if (tipoCambio <= 0m)
                    {
                        return OperationResult<CompraProducto>.Failure(
                            "La cotización del dólar debe ser mayor a cero.", "VALIDATION_ERROR");
                    }

                    var esDolar = entity.IdMoneda == (int)Monedas.DolarOficial;
                    entity.Id = 0;
                    entity.IdLicencia = null;
                    entity.IdGasto = null;
                    entity.IdCampania = campania.Id;
                    entity.Total = total;
                    entity.TotalARS = esDolar ? total * tipoCambio : total;
                    entity.TotalUSD = esDolar ? total : total / tipoCambio;
                    entity.RegistrationDate = null;
                    entity.RegistrationUser = null;
                    entity.ModificationDate = null;
                    entity.ModificationUser = null;
                    // En un reintento las navegaciones pueden apuntar a
                    // instancias desprendidas del intento anterior.
                    entity.Moneda = null;
                    entity.Campania = null;
                    entity.Deposito = null;
                    entity.Gasto = null;

                    foreach (var detalle in entity.Detalles)
                    {
                        detalle.Id = 0;
                        detalle.IdLicencia = null;
                        detalle.IdCompraProducto = 0;
                        detalle.RegistrationDate = null;
                        detalle.RegistrationUser = null;
                        detalle.ModificationDate = null;
                        detalle.ModificationUser = null;
                        detalle.CompraProducto = null;
                        detalle.Producto = null;
                    }

                    var gasto = new Gasto
                    {
                        TipoGasto = TipoGastoEnum.Insumos,
                        Observacion = ConstruirObservacionGasto(entity),
                        Fecha = entity.Fecha,
                        Costo = entity.Total,
                        CostoARS = entity.TotalARS,
                        CostoUSD = entity.TotalUSD,
                        IdMoneda = entity.IdMoneda,
                        IdCampania = campania.Id
                    };
                    await _unitOfWork.Repository<Gasto>().AddAsync(gasto);
                    await _unitOfWork.SaveAsync();

                    entity.IdGasto = gasto.Id;
                    await _repository.AddAsync(entity);
                    await _unitOfWork.SaveAsync();

                    foreach (var detalle in entity.Detalles.OrderBy(d => d.IdProducto).ThenBy(d => d.Id))
                    {
                        var stockResult = await _stockService.RegistrarEntradaCompraAsync(entity, detalle);
                        if (!stockResult.Success)
                        {
                            return OperationResult<CompraProducto>.Failure(
                                stockResult.ErrorMessage, stockResult.ErrorCode);
                        }
                    }

                    return OperationResult<CompraProducto>.SuccessResult(entity);
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar la compra de productos");
                return OperationResult<CompraProducto>.Failure(
                    "No se pudo registrar la compra.", "DATABASE_ERROR");
            }
        }

        public override Task<OperationResult<CompraProducto>> UpdateAsync(CompraProducto entity)
        {
            return Task.FromResult(OperationResult<CompraProducto>.Failure(
                "Las compras no se pueden editar; elimínelas y registre una nueva.", "VALIDATION_ERROR"));
        }

        public override Task<OperationResult<List<CompraProducto>>> CreateRangeAsync(List<CompraProducto> entityList)
        {
            return Task.FromResult(OperationResult<List<CompraProducto>>.Failure(
                "El registro de compras múltiples no está soportado; registre cada compra por separado.",
                "VALIDATION_ERROR"));
        }

        public override Task<OperationResult<List<CompraProducto>>> UpdateRangeAsync(List<CompraProducto> entityList)
        {
            return Task.FromResult(OperationResult<List<CompraProducto>>.Failure(
                "Las compras no se pueden editar; elimínelas y registre una nueva.", "VALIDATION_ERROR"));
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            try
            {
                return await EfTransactionHelper.ExecuteAsync(_unitOfWork.Context, async () =>
                {
                    var compra = await _repository.Query()
                        .Include(c => c.Detalles)
                        .FirstOrDefaultAsync(c => c.Id == id);
                    if (compra == null)
                    {
                        return OperationResult.Failure(
                            "El registro que intenta eliminar no existe.", "NOT_FOUND");
                    }

                    if (compra.IdCampania > 0)
                    {
                        var campania = await _unitOfWork.Repository<Campania>().Query()
                            .AsNoTracking()
                            .FirstOrDefaultAsync(c => c.Id == compra.IdCampania);
                        if (campania == null)
                        {
                            return OperationResult.Failure(
                                "La campaña de la compra no existe o no pertenece a su licencia.", "NOT_FOUND");
                        }

                        if (campania.EstadosCampania == EstadosCamapaña.Finalizada
                            || campania.EstadosCampania == EstadosCamapaña.Cancelada)
                        {
                            return OperationResult.Failure(
                                "La campaña de la compra está finalizada o cancelada; no se puede eliminar.",
                                "VALIDATION_ERROR");
                        }
                    }

                    // Las FKs por licencia de movimientos -> compra/detalle son NO ACTION:
                    // se desvinculan antes de borrar para conservar el historial sin IDs colgantes.
                    var detallesIds = compra.Detalles.Select(d => d.Id).ToList();
                    var movimientosCompra = await _unitOfWork.Repository<MovimientoStock>().Query()
                        .Where(m => m.IdCompraProducto == compra.Id
                            || (m.IdCompraProductoDetalle.HasValue && detallesIds.Contains(m.IdCompraProductoDetalle.Value)))
                        .ToListAsync();
                    if (movimientosCompra.Count > 0)
                    {
                        foreach (var movimiento in movimientosCompra)
                        {
                            movimiento.IdCompraProducto = null;
                            movimiento.IdCompraProductoDetalle = null;
                        }
                        await _unitOfWork.SaveAsync();
                    }

                    var fechaReversion = DateOnly.FromDateTime(TimeHelper.GetArgentinaTime());
                    foreach (var detalle in compra.Detalles.OrderBy(d => d.IdProducto).ThenBy(d => d.Id))
                    {
                        var reversion = await _stockService.RegistrarReversionCompraAsync(compra, detalle, fechaReversion);
                        if (!reversion.Success)
                        {
                            return OperationResult.Failure(reversion.ErrorMessage, reversion.ErrorCode);
                        }
                    }

                    // Los movimientos de reversión también referencian compra/detalle:
                    // se desvinculan antes de borrar para cumplir las FKs por licencia.
                    var movimientosRestantes = await _unitOfWork.Repository<MovimientoStock>().Query()
                        .Where(m => m.IdCompraProducto == compra.Id
                            || (m.IdCompraProductoDetalle.HasValue && detallesIds.Contains(m.IdCompraProductoDetalle.Value)))
                        .ToListAsync();
                    if (movimientosRestantes.Count > 0)
                    {
                        foreach (var movimiento in movimientosRestantes)
                        {
                            movimiento.IdCompraProducto = null;
                            movimiento.IdCompraProductoDetalle = null;
                        }
                        await _unitOfWork.SaveAsync();
                    }

                    if (compra.IdGasto.HasValue)
                    {
                        var gasto = await _unitOfWork.Repository<Gasto>().Query()
                            .FirstOrDefaultAsync(g => g.Id == compra.IdGasto.Value);
                        if (gasto != null)
                        {
                            var repoAdjuntos = _unitOfWork.Repository<AdjuntoOperacion>();
                            var adjuntos = await repoAdjuntos.Query()
                                .Where(a => a.TipoEntidad == TiposAdjuntoOperacion.Gasto
                                    && a.IdEntidad == gasto.Id)
                                .ToListAsync();
                            if (adjuntos.Count > 0)
                                await repoAdjuntos.DeleteRangeAsync(adjuntos);

                            await _unitOfWork.Repository<Gasto>().DeleteAsync(gasto);
                        }
                    }

                    if (compra.Detalles.Count > 0)
                        await _unitOfWork.Repository<CompraProductoDetalle>().DeleteRangeAsync(compra.Detalles);

                    await _repository.DeleteAsync(compra);
                    await _unitOfWork.SaveAsync();
                    return OperationResult.SuccessResult();
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar la compra con ID {Id}", id);
                return OperationResult.Failure("No se pudo eliminar la compra.", "DATABASE_ERROR");
            }
        }

        private static string ConstruirObservacionGasto(CompraProducto compra)
        {
            var partes = new List<string> { "Compra de productos" };
            if (!string.IsNullOrWhiteSpace(compra.Proveedor))
                partes.Add($"Proveedor: {compra.Proveedor}");
            if (!string.IsNullOrWhiteSpace(compra.NumeroComprobante))
                partes.Add($"Comprobante: {compra.NumeroComprobante}");
            if (!string.IsNullOrWhiteSpace(compra.NumeroRemito))
                partes.Add($"Remito: {compra.NumeroRemito}");
            if (!string.IsNullOrWhiteSpace(compra.Observacion))
                partes.Add(compra.Observacion);
            var observacion = string.Join(" - ", partes);
            return observacion;
        }
    }
}
