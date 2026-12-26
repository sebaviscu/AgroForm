using System.Collections.Concurrent;
using System.Globalization;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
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

        public ConsumoServicioService(
            IUnitOfWork unitOfWork,
            ILogger<ConsumoServicioService> logger,
            IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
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
            await gate.WaitAsync();
            try
            {
                for (var intento = 0; intento < 2; intento++)
                {
                    try
                    {
                        return await EfTransactionHelper.ExecuteAsync<ConsumoServicio>(_unitOfWork.Context, async () =>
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
                    }
                    catch (DbUpdateException ex) when (intento == 0 && EsColisionConsumo(ex))
                    {
                        _unitOfWork.Context.ChangeTracker.Clear();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al registrar consumo del servicio {Servicio}", nombre);
                        _unitOfWork.Context.ChangeTracker.Clear();
                        return OperationResult<ConsumoServicio>.Failure(
                            "No se pudo registrar el consumo del servicio.", "DATABASE_ERROR");
                    }
                }

                return OperationResult<ConsumoServicio>.Failure(
                    "No se pudo registrar el consumo del servicio.", "DATABASE_ERROR");
            }
            finally
            {
                gate.Release();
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
