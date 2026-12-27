using System.Collections.Concurrent;
using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Business.Externos.IA;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Registro mensual de consumo por licencia y servicio (WhatsApp, IA).
    /// Una fila por (IdLicencia, Servicio, Periodo yyyyMM); el alta/actualización
    /// se hace con transacción y reintento ante colisión del índice único.
    /// </summary>
    public class ConsumoServicioService : ServiceBase<ConsumoServicio>, IConsumoServicioService
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> _registroLocks = new();
        private readonly IConfiguration? _configuration;
        private readonly ITenantScopeAccessor? _tenantAccessor;

        public ConsumoServicioService(
            IUnitOfWork unitOfWork,
            ILogger<ConsumoServicioService> logger,
            IUserContext userContext,
            IConfiguration? configuration = null,
            ITenantScopeAccessor? tenantAccessor = null)
            : base(unitOfWork, logger, userContext)
        {
            _configuration = configuration;
            _tenantAccessor = tenantAccessor;
        }

        public static string ObtenerPeriodo(DateTime fecha)
            => fecha.ToString("yyyyMM", CultureInfo.InvariantCulture);

        public async Task<OperationResult<ConsumoResumenDto>> ObtenerConsumoAsync(string servicio, DateTime? fecha = null)
        {
            var nombre = (servicio ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 50)
                return OperationResult<ConsumoResumenDto>.Failure(
                    "El servicio de consumo es inválido.", "VALIDATION_ERROR");

            var periodo = ObtenerPeriodo(fecha ?? TimeHelper.GetArgentinaTime());

            try
            {
                var entidad = await GetQuery()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Servicio == nombre && c.Periodo == periodo);

                return OperationResult<ConsumoResumenDto>.SuccessResult(new ConsumoResumenDto
                {
                    Servicio = nombre,
                    Periodo = periodo,
                    Cantidad = entidad?.Cantidad ?? 0,
                    TokensEntrada = entidad?.TokensEntrada ?? 0,
                    TokensSalida = entidad?.TokensSalida ?? 0,
                    CostoEstimadoUsd = entidad?.CostoEstimadoUsd ?? 0m
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar consumo del servicio {Servicio}", nombre);
                return OperationResult<ConsumoResumenDto>.Failure(
                    "No se pudo consultar el consumo del servicio.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ConsumoServicio>> RegistrarAsync(
            string servicio,
            int cantidad,
            long tokensEntrada = 0,
            long tokensSalida = 0,
            decimal costoEstimadoUsd = 0,
            DateTime? fecha = null)
        {
            var nombre = (servicio ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 50)
                return OperationResult<ConsumoServicio>.Failure(
                    "El servicio de consumo es inválido.", "VALIDATION_ERROR");
            if (cantidad < 0 || tokensEntrada < 0 || tokensSalida < 0 || costoEstimadoUsd < 0)
                return OperationResult<ConsumoServicio>.Failure(
                    "Los valores de consumo no pueden ser negativos.", "VALIDATION_ERROR");
            if (cantidad == 0 && tokensEntrada == 0 && tokensSalida == 0 && costoEstimadoUsd == 0)
                return OperationResult<ConsumoServicio>.Failure(
                    "El consumo no puede estar vacío.", "VALIDATION_ERROR");

            var periodo = ObtenerPeriodo(fecha ?? TimeHelper.GetArgentinaTime());

            // Serializa el contador por licencia/servicio/periodo en este proceso;
            // en SQL Server además se toma UPDLOCK/HOLDLOCK dentro de la transacción.
            var claveLock = $"{_userContext.IdLicencia}:{nombre}:{periodo}";
            var gate = _registroLocks.GetOrAdd(claveLock, _ => new SemaphoreSlim(1, 1));
            OperationResult<ConsumoServicio>? resultado = null;
            await gate.WaitAsync();
            try
            {
                for (var intento = 0; intento < 2; intento++)
                {
                    try
                    {
                        resultado = await EfTransactionHelper.ExecuteAsync<ConsumoServicio>(_unitOfWork.Context, async () =>
                        {
                            var repo = _unitOfWork.Repository<ConsumoServicio>();
                            ConsumoServicio? entidad;
                            if (_unitOfWork.Context.Database.IsRelational())
                            {
                                entidad = await _unitOfWork.Context.Set<ConsumoServicio>()
                                    .FromSqlInterpolated(
                                        $"SELECT * FROM dbo.ConsumosServicio WITH (UPDLOCK, HOLDLOCK) WHERE Servicio = {nombre} AND Periodo = {periodo}")
                                    .FirstOrDefaultAsync();
                            }
                            else
                            {
                                entidad = await GetQuery()
                                    .FirstOrDefaultAsync(c => c.Servicio == nombre && c.Periodo == periodo);
                            }

                            if (entidad == null)
                            {
                                entidad = new ConsumoServicio
                                {
                                    Servicio = nombre,
                                    Periodo = periodo,
                                    Cantidad = cantidad,
                                    TokensEntrada = tokensEntrada,
                                    TokensSalida = tokensSalida,
                                    CostoEstimadoUsd = costoEstimadoUsd
                                };
                                await repo.AddAsync(entidad);
                            }
                            else
                            {
                                entidad.Cantidad += cantidad;
                                entidad.TokensEntrada += tokensEntrada;
                                entidad.TokensSalida += tokensSalida;
                                entidad.CostoEstimadoUsd += costoEstimadoUsd;
                            }

                            var guardados = await _unitOfWork.SaveAsync();
                            if (guardados <= 0)
                                return OperationResult<ConsumoServicio>.Failure(
                                    "No se pudo registrar el consumo del servicio.", "SAVE_FAILED");

                            return OperationResult<ConsumoServicio>.SuccessResult(entidad);
                        });
                        break;
                    }
                    catch (DbUpdateException ex) when (intento == 0 && EsColisionConsumo(ex))
                    {
                        _unitOfWork.Context.ChangeTracker.Clear();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al registrar consumo del servicio {Servicio}", nombre);
                        _unitOfWork.Context.ChangeTracker.Clear();
                        resultado = OperationResult<ConsumoServicio>.Failure(
                            "No se pudo registrar el consumo del servicio.", "DATABASE_ERROR");
                        break;
                    }
                }

                resultado ??= OperationResult<ConsumoServicio>.Failure(
                    "No se pudo registrar el consumo del servicio.", "DATABASE_ERROR");
            }
            finally
            {
                gate.Release();
            }

            if (resultado.Success)
            {
                // Las alertas son best-effort y nunca revierten ni bloquean el
                // consumo ya persistido.
                var idLicenciaAlerta = _userContext.IdLicencia ?? _tenantAccessor?.Current?.IdLicencia;
                await AlertasConsumoIA.EvaluarAsync(
                    _logger,
                    _unitOfWork,
                    idLicenciaAlerta,
                    nombre,
                    periodo,
                    _configuration,
                    _tenantAccessor);
            }

            return resultado;
        }

        public async Task<OperationResult<EstadoConsumoPresupuestoDto>> ObtenerEstadoPresupuestoAsync(
            string servicio,
            DateTime? fecha = null,
            CancellationToken cancellationToken = default)
        {
            var nombre = (servicio ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 50)
                return OperationResult<EstadoConsumoPresupuestoDto>.Failure(
                    "El servicio de consumo es inválido.", "VALIDATION_ERROR");

            var periodo = ObtenerPeriodo(fecha ?? TimeHelper.GetArgentinaTime());
            try
            {
                var entidad = await GetQuery()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Servicio == nombre && c.Periodo == periodo, cancellationToken);

                var estado = new EstadoConsumoPresupuestoDto
                {
                    Servicio = nombre,
                    Periodo = periodo,
                    Cantidad = entidad?.Cantidad ?? 0,
                    TokensEntrada = entidad?.TokensEntrada ?? 0,
                    TokensSalida = entidad?.TokensSalida ?? 0,
                    CostoEstimadoUsd = entidad?.CostoEstimadoUsd ?? 0m
                };

                var idLicencia = _userContext.IdLicencia ?? _tenantAccessor?.Current?.IdLicencia;
                if (idLicencia.HasValue)
                {
                    var licencia = await _unitOfWork.Repository<Licencia>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(l => l.Id == idLicencia.Value, cancellationToken);
                    if (licencia != null)
                    {
                        if (nombre is Fase2ConsumoIA.ServicioIA or Fase2ConsumoIA.ServicioDocumentoIA)
                        {
                            estado.CupoMes = await PlanCapacidades.CupoIAMesAsync(_unitOfWork, licencia);
                            var cantidades = await _unitOfWork.Repository<ConsumoServicio>().Query()
                                .AsNoTracking()
                                .Where(c => c.IdLicencia == idLicencia.Value
                                    && c.Periodo == periodo
                                    && (c.Servicio == Fase2ConsumoIA.ServicioIA
                                        || c.Servicio == Fase2ConsumoIA.ServicioDocumentoIA))
                                .Select(c => c.Cantidad)
                                .ToListAsync(cancellationToken);
                            estado.ConsumoMes = cantidades.Sum();
                        }
                        else if (string.Equals(nombre, "WhatsApp", StringComparison.OrdinalIgnoreCase))
                        {
                            estado.CupoMes = await PlanCapacidades.CupoWhatsAppMesAsync(_unitOfWork, licencia);
                            var cantidades = await _unitOfWork.Repository<ConsumoServicio>().Query()
                                .AsNoTracking()
                                .Where(c => c.IdLicencia == idLicencia.Value
                                    && c.Periodo == periodo
                                    && c.Servicio == "WhatsApp")
                                .Select(c => c.Cantidad)
                                .ToListAsync(cancellationToken);
                            estado.ConsumoMes = cantidades.Sum();
                        }

                        if (estado.CupoMes.HasValue && estado.CupoMes.Value > 0 && estado.ConsumoMes.HasValue)
                        {
                            estado.PorcentajeCupo = estado.ConsumoMes.Value / (decimal)estado.CupoMes.Value;
                            estado.EstadoCupo = AlertasConsumoIA.ClasificarEstado(estado.PorcentajeCupo);
                        }
                    }

                    var precios = IAPreciosSettings.From(_configuration);
                    estado.PresupuestoMensualUsdPorLicencia = precios.PresupuestoMensualUsdPorLicencia;
                    if (precios.PresupuestoMensualUsdPorLicencia > 0m)
                    {
                        var costo = await PresupuestoIAHelper.ObtenerCostoLicenciaAsync(
                            _unitOfWork, idLicencia.Value, periodo, cancellationToken);
                        estado.PorcentajePresupuestoPorLicencia = costo / precios.PresupuestoMensualUsdPorLicencia;
                        estado.EstadoPresupuestoPorLicencia =
                            AlertasConsumoIA.ClasificarEstado(estado.PorcentajePresupuestoPorLicencia);
                    }

                    estado.PresupuestoMensualUsdGlobal = precios.PresupuestoMensualUsdGlobal;
                    if (precios.PresupuestoMensualUsdGlobal > 0m && _tenantAccessor != null)
                    {
                        var costoGlobal = await PresupuestoIAHelper.ObtenerCostoGlobalAsync(
                            _unitOfWork, _tenantAccessor, periodo, cancellationToken);
                        estado.PorcentajePresupuestoGlobal = costoGlobal / precios.PresupuestoMensualUsdGlobal;
                        estado.EstadoPresupuestoGlobal =
                            AlertasConsumoIA.ClasificarEstado(estado.PorcentajePresupuestoGlobal);
                    }
                }

                return OperationResult<EstadoConsumoPresupuestoDto>.SuccessResult(estado);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar estado de presupuesto del servicio {Servicio}", nombre);
                return OperationResult<EstadoConsumoPresupuestoDto>.Failure(
                    "No se pudo consultar el consumo del servicio.", "DATABASE_ERROR");
            }
        }

        private static bool EsColisionConsumo(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_ConsumosServicio", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }
    }
}
