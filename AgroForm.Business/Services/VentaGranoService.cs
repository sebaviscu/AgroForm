using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Ventas e ingresos reales de granos. La campaña activa sale de IUserContext
    /// y nunca del payload; los importes en ARS/USD se derivan en el servidor con
    /// la cotización oficial vigente. Las anulaciones son lógicas y auditadas.
    /// </summary>
    public class VentaGranoService : ServiceBase<VentaGrano>, IVentaGranoService
    {
        private const int MaxComprador = 200;
        private const int MaxObservacion = 500;
        private const int MaxMotivoAnulacion = 300;

        public VentaGranoService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<VentaGrano>> logger,
            IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public override async Task<OperationResult<List<VentaGrano>>> GetAllByCamapniaAsync()
        {
            var result = await ListarAsync();
            if (!result.Success)
                return OperationResult<List<VentaGrano>>.Failure(result.ErrorMessage, result.ErrorCode);
            return result;
        }

        public async Task<OperationResult<List<VentaGrano>>> ListarAsync(int? idCampania = null)
        {
            try
            {
                var campania = await ResolverCampaniaAsync(idCampania);
                if (!campania.Success)
                    return OperationResult<List<VentaGrano>>.Failure(campania.ErrorMessage, campania.ErrorCode);

                var list = await GetQuery()
                    .AsNoTracking()
                    .Include(v => v.Cultivo)
                    .Include(v => v.Lote)
                    .Include(v => v.Moneda)
                    .Where(v => v.IdCampania == campania.Data!.Id)
                    .OrderByDescending(v => v.Fecha)
                    .ThenByDescending(v => v.Id)
                    .ToListAsync();

                return OperationResult<List<VentaGrano>>.SuccessResult(list);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar las ventas de grano");
                return OperationResult<List<VentaGrano>>.Failure(
                    "No se pudieron obtener las ventas de grano.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<VentaGrano>> GetByIdAsync(int id)
        {
            try
            {
                var venta = await GetQuery()
                    .AsNoTracking()
                    .Include(v => v.Cultivo)
                    .Include(v => v.Lote)
                    .Include(v => v.Moneda)
                    .FirstOrDefaultAsync(v => v.Id == id);

                return venta == null
                    ? OperationResult<VentaGrano>.Failure("No se encontró la venta de grano.", "NOT_FOUND")
                    : OperationResult<VentaGrano>.SuccessResult(venta);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer la venta de grano con ID {Id}", id);
                return OperationResult<VentaGrano>.Failure("No se pudo leer la venta de grano.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<VentaGrano>> CreateAsync(VentaGrano entity)
        {
            if (entity == null)
                return OperationResult<VentaGrano>.Failure("Los datos de la venta son inválidos.", "VALIDATION_ERROR");

            if (!_userContext.IdCampaña.HasValue)
                return OperationResult<VentaGrano>.Failure(
                    "No hay una campaña activa para registrar la venta de grano.", "NO_CAMPAIGN");

            try
            {
                entity.Id = 0;
                entity.IdLicencia = _userContext.IdLicencia;
                entity.IdCampania = _userContext.IdCampaña.Value;
                entity.Anulada = false;
                entity.FechaAnulacion = null;
                entity.MotivoAnulacion = null;

                var validacion = await ValidateAsync(entity);
                if (!validacion.Success)
                    return OperationResult<VentaGrano>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                await _repository.AddAsync(entity);
                var result = await _unitOfWork.SaveAsync();
                if (result > 0)
                    return OperationResult<VentaGrano>.SuccessResult(entity);

                return OperationResult<VentaGrano>.Failure(
                    "No se pudo insertar la venta de grano en la base de datos.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar la venta de grano");
                return OperationResult<VentaGrano>.Failure("No se pudo registrar la venta de grano.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<VentaGrano>> UpdateAsync(VentaGrano entity)
        {
            if (entity == null)
                return OperationResult<VentaGrano>.Failure("Los datos de la venta son inválidos.", "VALIDATION_ERROR");

            try
            {
                var original = await GetQuery().FirstOrDefaultAsync(v => v.Id == entity.Id);
                if (original == null)
                    return OperationResult<VentaGrano>.Failure(
                        "La venta de grano no existe o no pertenece a su licencia.", "NOT_FOUND");

                if (original.Anulada)
                    return OperationResult<VentaGrano>.Failure(
                        "La venta está anulada y no se puede modificar.", "VALIDATION_ERROR");

                var candidata = new VentaGrano
                {
                    Id = original.Id,
                    IdLicencia = original.IdLicencia,
                    IdCampania = original.IdCampania,
                    Fecha = entity.Fecha,
                    IdCultivo = entity.IdCultivo,
                    IdLote = entity.IdLote,
                    Cantidad = entity.Cantidad,
                    Unidad = entity.Unidad,
                    PrecioTonelada = entity.PrecioTonelada,
                    IdMoneda = entity.IdMoneda == 0 ? original.IdMoneda : entity.IdMoneda,
                    Comprador = entity.Comprador,
                    Observacion = entity.Observacion
                };

                var validacion = await ValidateAsync(candidata);
                if (!validacion.Success)
                    return OperationResult<VentaGrano>.Failure(validacion.ErrorMessage, validacion.ErrorCode);

                original.Fecha = candidata.Fecha;
                original.IdCultivo = candidata.IdCultivo;
                original.IdLote = candidata.IdLote;
                original.Cantidad = candidata.Cantidad;
                original.Unidad = candidata.Unidad;
                original.CantidadToneladas = candidata.CantidadToneladas;
                original.PrecioTonelada = candidata.PrecioTonelada;
                original.TipoCambio = candidata.TipoCambio;
                original.PrecioToneladaARS = candidata.PrecioToneladaARS;
                original.PrecioToneladaUSD = candidata.PrecioToneladaUSD;
                original.TotalARS = candidata.TotalARS;
                original.TotalUSD = candidata.TotalUSD;
                original.IdMoneda = candidata.IdMoneda;
                original.Comprador = candidata.Comprador;
                original.Observacion = candidata.Observacion;

                var result = await _unitOfWork.SaveAsync();
                if (result > 0)
                    return OperationResult<VentaGrano>.SuccessResult(original);

                return OperationResult<VentaGrano>.Failure(
                    "No se pudo actualizar la venta de grano en la base de datos.", "SAVE_FAILED");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar la venta de grano con ID {Id}", entity.Id);
                return OperationResult<VentaGrano>.Failure("No se pudo actualizar la venta de grano.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> AnularAsync(int id, string? motivo)
        {
            if (string.IsNullOrWhiteSpace(motivo))
                return OperationResult.Failure("El motivo de anulación es obligatorio.", "VALIDATION_ERROR");

            var motivoLimpio = motivo.Trim();
            if (motivoLimpio.Length > MaxMotivoAnulacion)
                return OperationResult.Failure(
                    $"El motivo de anulación no puede superar los {MaxMotivoAnulacion} caracteres.", "VALIDATION_ERROR");

            try
            {
                var venta = await GetQuery().FirstOrDefaultAsync(v => v.Id == id);
                if (venta == null)
                    return OperationResult.Failure(
                        "La venta de grano no existe o no pertenece a su licencia.", "NOT_FOUND");

                if (venta.Anulada)
                    return OperationResult.Failure("La venta de grano ya está anulada.", "VALIDATION_ERROR");

                venta.Anulada = true;
                venta.FechaAnulacion = TimeHelper.GetArgentinaTime();
                venta.MotivoAnulacion = motivoLimpio;
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al anular la venta de grano con ID {Id}", id);
                return OperationResult.Failure("No se pudo anular la venta de grano.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<VentaGranoResumenDto>> ObtenerResumenAsync(int? idCampania = null)
        {
            try
            {
                var campania = await ResolverCampaniaAsync(idCampania);
                if (!campania.Success)
                    return OperationResult<VentaGranoResumenDto>.Failure(campania.ErrorMessage, campania.ErrorCode);

                var id = campania.Data!.Id;
                var ventas = await GetQuery()
                    .AsNoTracking()
                    .Include(v => v.Cultivo)
                    .Include(v => v.Lote)
                    .Where(v => v.IdCampania == id && !v.Anulada)
                    .ToListAsync();

                var dto = new VentaGranoResumenDto
                {
                    IdCampania = id,
                    NombreCampania = campania.Data.Nombre,
                    CantidadVentas = ventas.Count,
                    ToneladasVendidas = Math.Round(ventas.Sum(v => v.CantidadToneladas), 2),
                    IngresoTotalARS = Math.Round(ventas.Sum(v => v.TotalARS), 2),
                    IngresoTotalUSD = Math.Round(ventas.Sum(v => v.TotalUSD), 2),
                    PorCultivo = ventas
                        .GroupBy(v => new { v.IdCultivo, Nombre = v.Cultivo!.Nombre })
                        .Select(g =>
                        {
                            var toneladas = g.Sum(v => v.CantidadToneladas);
                            var totalARS = g.Sum(v => v.TotalARS);
                            var totalUSD = g.Sum(v => v.TotalUSD);
                            return new VentaGranoResumenCultivoDto
                            {
                                IdCultivo = g.Key.IdCultivo,
                                Cultivo = g.Key.Nombre,
                                Toneladas = Math.Round(toneladas, 2),
                                TotalARS = Math.Round(totalARS, 2),
                                TotalUSD = Math.Round(totalUSD, 2),
                                PrecioPromedioARS = toneladas > 0 ? Math.Round(totalARS / toneladas, 2) : 0m,
                                PrecioPromedioUSD = toneladas > 0 ? Math.Round(totalUSD / toneladas, 2) : 0m,
                                CantidadVentas = g.Count()
                            };
                        })
                        .OrderByDescending(x => x.TotalARS)
                        .ThenBy(x => x.Cultivo)
                        .ToList(),
                    PorLote = ventas
                        .GroupBy(v => new { v.IdLote, Nombre = v.Lote?.Nombre ?? "Sin lote" })
                        .Select(g => new VentaGranoResumenLoteDto
                        {
                            IdLote = g.Key.IdLote,
                            Lote = g.Key.Nombre,
                            Toneladas = Math.Round(g.Sum(v => v.CantidadToneladas), 2),
                            TotalARS = Math.Round(g.Sum(v => v.TotalARS), 2),
                            TotalUSD = Math.Round(g.Sum(v => v.TotalUSD), 2),
                            CantidadVentas = g.Count()
                        })
                        .OrderByDescending(x => x.TotalARS)
                        .ThenBy(x => x.Lote)
                        .ToList()
                };

                return OperationResult<VentaGranoResumenDto>.SuccessResult(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener el resumen de ventas de grano");
                return OperationResult<VentaGranoResumenDto>.Failure(
                    "No se pudo obtener el resumen de ventas de grano.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult> ValidateAsync(VentaGrano entity)
        {
            if (entity == null)
                return OperationResult.Failure("Los datos de la venta son inválidos.", "VALIDATION_ERROR");

            if (entity.Fecha == default)
                return OperationResult.Failure("La fecha de la venta es obligatoria.", "VALIDATION_ERROR");

            var campania = entity.IdCampania <= 0
                ? null
                : await _unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == entity.IdCampania);
            if (campania == null)
                return OperationResult.Failure(
                    "La campaña no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
            if (campania.EstadosCampania == EstadosCamapaña.Cancelada)
                return OperationResult.Failure(
                    "No se pueden registrar ventas en una campaña cancelada.", "VALIDATION_ERROR");

            if (!await ExisteEnLicenciaAsync<Cultivo>(entity.IdCultivo))
                return OperationResult.Failure("El cultivo no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

            if (entity.IdLote.HasValue)
            {
                if (entity.IdLote.Value <= 0)
                    return OperationResult.Failure("El lote no existe o no pertenece a su licencia.", "VALIDATION_ERROR");

                var lote = await _unitOfWork.Repository<Lote>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == entity.IdLote.Value);
                if (lote == null)
                    return OperationResult.Failure("El lote no existe o no pertenece a su licencia.", "VALIDATION_ERROR");
                if (lote.IdCampania != entity.IdCampania)
                    return OperationResult.Failure("El lote no pertenece a la campaña de la venta.", "VALIDATION_ERROR");
            }

            if (entity.Cantidad <= 0)
                return OperationResult.Failure("La cantidad de la venta debe ser mayor a cero.", "VALIDATION_ERROR");

            if (!Enum.IsDefined(typeof(UnidadVentaGrano), entity.Unidad))
                return OperationResult.Failure("La unidad de la venta no es válida.", "VALIDATION_ERROR");

            if (entity.PrecioTonelada <= 0)
                return OperationResult.Failure("El precio por tonelada debe ser mayor a cero.", "VALIDATION_ERROR");

            var monedaId = entity.IdMoneda == 0 ? (int)_userContext.User.Moneda : entity.IdMoneda;
            if (monedaId != (int)Monedas.Peso && monedaId != (int)Monedas.DolarOficial)
                return OperationResult.Failure("La moneda de la venta debe ser pesos o dólares.", "VALIDATION_ERROR");

            var dolar = await _unitOfWork.Repository<Moneda>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == (int)Monedas.DolarOficial);
            var tipoCambio = dolar?.TipoCambioReferencia ?? 0m;
            if (tipoCambio <= 0)
                return OperationResult.Failure(
                    "No hay una cotización válida para convertir la venta de grano.", "VALIDATION_ERROR");

            var comprador = string.IsNullOrWhiteSpace(entity.Comprador) ? null : entity.Comprador.Trim();
            if (comprador?.Length > MaxComprador)
                return OperationResult.Failure(
                    $"El comprador no puede superar los {MaxComprador} caracteres.", "VALIDATION_ERROR");

            var observacion = string.IsNullOrWhiteSpace(entity.Observacion) ? null : entity.Observacion.Trim();
            if (observacion?.Length > MaxObservacion)
                return OperationResult.Failure(
                    $"La observación no puede superar los {MaxObservacion} caracteres.", "VALIDATION_ERROR");

            var esDolar = monedaId == (int)Monedas.DolarOficial;
            entity.IdMoneda = monedaId;
            entity.TipoCambio = tipoCambio;
            entity.PrecioToneladaARS = esDolar ? entity.PrecioTonelada * tipoCambio : entity.PrecioTonelada;
            entity.PrecioToneladaUSD = esDolar ? entity.PrecioTonelada : entity.PrecioTonelada / tipoCambio;
            entity.CantidadToneladas = entity.Unidad == UnidadVentaGrano.Kilogramo
                ? entity.Cantidad / 1000m
                : entity.Cantidad;
            entity.TotalARS = Math.Round(entity.CantidadToneladas * entity.PrecioToneladaARS, 2);
            entity.TotalUSD = Math.Round(entity.CantidadToneladas * entity.PrecioToneladaUSD, 2);
            entity.Comprador = comprador;
            entity.Observacion = observacion;

            return OperationResult.SuccessResult();
        }

        private async Task<OperationResult<Campania>> ResolverCampaniaAsync(int? idCampania)
        {
            if (idCampania.HasValue)
            {
                if (idCampania.Value <= 0)
                    return OperationResult<Campania>.Failure(
                        "La campaña no existe o no pertenece a su licencia.", "NOT_FOUND");

                var campania = await _unitOfWork.Repository<Campania>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == idCampania.Value);
                return campania == null
                    ? OperationResult<Campania>.Failure(
                        "La campaña no existe o no pertenece a su licencia.", "NOT_FOUND")
                    : OperationResult<Campania>.SuccessResult(campania);
            }

            if (!_userContext.IdCampaña.HasValue)
                return OperationResult<Campania>.Failure(
                    "No hay una campaña activa para consultar las ventas de grano.", "NO_CAMPAIGN");

            var activa = await _unitOfWork.Repository<Campania>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == _userContext.IdCampaña.Value);
            return activa == null
                ? OperationResult<Campania>.Failure(
                    "La campaña activa no existe o no pertenece a su licencia.", "VALIDATION_ERROR")
                : OperationResult<Campania>.SuccessResult(activa);
        }
    }
}
