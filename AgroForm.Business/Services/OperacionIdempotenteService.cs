using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    public class OperacionIdempotenteService : ServiceBase<OperacionIdempotente>, IOperacionIdempotenteService
    {
        public const int LongitudMaximaClave = 64;

        public OperacionIdempotenteService(
            IUnitOfWork unitOfWork,
            ILogger<OperacionIdempotenteService> logger,
            IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
        }

        public OperationResult<string> NormalizarClave(string? clave)
        {
            if (string.IsNullOrWhiteSpace(clave))
                return OperationResult<string>.Failure("La clave de idempotencia es obligatoria.", "VALIDATION_ERROR");

            var normalizada = clave.Trim();
            if (normalizada.Length > LongitudMaximaClave)
            {
                return OperationResult<string>.Failure(
                    $"La clave de idempotencia no puede superar los {LongitudMaximaClave} caracteres.",
                    "VALIDATION_ERROR");
            }

            return OperationResult<string>.SuccessResult(normalizada);
        }

        private static OperationResult<string> ValidarTipo(string? tipo)
        {
            if (!TiposOperacionIdempotente.EsValido(tipo))
            {
                return OperationResult<string>.Failure(
                    "El tipo de operación idempotente no es válido.",
                    "VALIDATION_ERROR");
            }

            return OperationResult<string>.SuccessResult(tipo!);
        }

        public async Task<OperationResult<OperacionIdempotenteDto?>> BuscarAsync(string clave, string tipo)
        {
            var claveNormalizada = NormalizarClave(clave);
            if (!claveNormalizada.Success)
                return OperationResult<OperacionIdempotenteDto?>.Failure(claveNormalizada.ErrorMessage, claveNormalizada.ErrorCode);

            var tipoValidado = ValidarTipo(tipo);
            if (!tipoValidado.Success)
                return OperationResult<OperacionIdempotenteDto?>.Failure(tipoValidado.ErrorMessage, tipoValidado.ErrorCode);

            try
            {
                // La unicidad es (IdLicencia, Tipo, ClaveIdempotencia); el query
                // filter global restringe a la licencia activa.
                var entidad = await GetQuery()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => o.Tipo == tipo && o.ClaveIdempotencia == claveNormalizada.Data);

                return OperationResult<OperacionIdempotenteDto?>.SuccessResult(
                    entidad == null ? null : MapDto(entidad));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al buscar la operación idempotente");
                return OperationResult<OperacionIdempotenteDto?>.Failure(
                    "No se pudo consultar la operación idempotente.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<OperacionIdempotenteDto>> RegistrarAsync(
            string clave,
            string tipo,
            int? idResultado = null)
        {
            var claveNormalizada = NormalizarClave(clave);
            if (!claveNormalizada.Success)
                return OperationResult<OperacionIdempotenteDto>.Failure(claveNormalizada.ErrorMessage, claveNormalizada.ErrorCode);

            var tipoValidado = ValidarTipo(tipo);
            if (!tipoValidado.Success)
                return OperationResult<OperacionIdempotenteDto>.Failure(tipoValidado.ErrorMessage, tipoValidado.ErrorCode);

            try
            {
                var claveLimpia = claveNormalizada.Data;
                var existe = await GetQuery()
                    .AsNoTracking()
                    .AnyAsync(o => o.Tipo == tipo && o.ClaveIdempotencia == claveLimpia);

                if (existe)
                    return OperationResult<OperacionIdempotenteDto>.Failure("La operación ya fue sincronizada.", "DUPLICATE");

                var entidad = new OperacionIdempotente
                {
                    ClaveIdempotencia = claveLimpia,
                    Tipo = tipo,
                    IdResultado = idResultado,
                    Fecha = TimeHelper.GetArgentinaTime()
                };

                await _repository.AddAsync(entidad);
                await _unitOfWork.SaveAsync();

                return OperationResult<OperacionIdempotenteDto>.SuccessResult(MapDto(entidad));
            }
            catch (DbUpdateException ex) when (EsColisionClaveIdempotente(ex))
            {
                _logger.LogWarning("Clave de idempotencia duplicada en una solicitud concurrente");
                DescartarOperacionesAgregadas();
                return OperationResult<OperacionIdempotenteDto>.Failure("La operación ya fue sincronizada.", "DUPLICATE");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar la operación idempotente");
                DescartarOperacionesAgregadas();
                return OperationResult<OperacionIdempotenteDto>.Failure(
                    "No se pudo registrar la operación idempotente.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<IdempotenciaResultado<T>>> EjecutarConIdempotenciaAsync<T>(
            string clave,
            string tipo,
            Func<Task<OperationResult<T>>> operacion,
            Func<T, int?>? obtenerIdResultado = null,
            CancellationToken cancellationToken = default)
        {
            var claveNormalizada = NormalizarClave(clave);
            if (!claveNormalizada.Success)
                return OperationResult<IdempotenciaResultado<T>>.Failure(claveNormalizada.ErrorMessage, claveNormalizada.ErrorCode);

            var tipoValidado = ValidarTipo(tipo);
            if (!tipoValidado.Success)
                return OperationResult<IdempotenciaResultado<T>>.Failure(tipoValidado.ErrorMessage, tipoValidado.ErrorCode);

            var claveLimpia = claveNormalizada.Data;

            try
            {
                var strategy = _unitOfWork.Context.Database.CreateExecutionStrategy();

                return await strategy.ExecuteAsync(async () =>
                {
                    var context = _unitOfWork.Context;
                    // Si la estrategia reintenta tras un error transitorio, no
                    // debe quedar nada trackeado del intento anterior.
                    context.ChangeTracker.Clear();

                    var existente = await GetQuery()
                        .AsNoTracking()
                        .Where(o => o.Tipo == tipo && o.ClaveIdempotencia == claveLimpia)
                        .Select(o => new { o.IdResultado })
                        .FirstOrDefaultAsync(cancellationToken);

                    if (existente != null)
                    {
                        return OperationResult<IdempotenciaResultado<T>>.SuccessResult(
                            new IdempotenciaResultado<T>
                            {
                                YaSincronizada = true,
                                IdResultado = existente.IdResultado
                            });
                    }

                    await using var transaccion = context.Database.IsRelational()
                        ? await context.Database.BeginTransactionAsync(cancellationToken)
                        : null;

                    var entidad = new OperacionIdempotente
                    {
                        ClaveIdempotencia = claveLimpia,
                        Tipo = tipo,
                        Fecha = TimeHelper.GetArgentinaTime()
                    };
                    var idReclamo = 0;

                    try
                    {
                        await _repository.AddAsync(entidad);
                        try
                        {
                            await _unitOfWork.SaveAsync();
                            idReclamo = entidad.Id;
                        }
                        catch (DbUpdateException ex) when (EsColisionClaveIdempotente(ex))
                        {
                            // Otra transacción ganó la carrera por la misma
                            // (licencia, tipo, clave): no se crea la entidad.
                            await RevertirReclamoAsync(0, transaccion, cancellationToken);
                            var idResultadoExistente = await GetQuery()
                                .AsNoTracking()
                                .Where(o => o.Tipo == tipo && o.ClaveIdempotencia == claveLimpia)
                                .Select(o => o.IdResultado)
                                .FirstOrDefaultAsync(cancellationToken);
                            return OperationResult<IdempotenciaResultado<T>>.SuccessResult(
                                new IdempotenciaResultado<T>
                                {
                                    YaSincronizada = true,
                                    IdResultado = idResultadoExistente
                                });
                        }

                        var operacionResultado = await operacion();
                        if (!operacionResultado.Success)
                        {
                            await RevertirReclamoAsync(idReclamo, transaccion, cancellationToken);
                            return OperationResult<IdempotenciaResultado<T>>.Failure(
                                operacionResultado.ErrorMessage, operacionResultado.ErrorCode);
                        }

                        var idResultado = obtenerIdResultado?.Invoke(operacionResultado.Data);
                        if (idResultado.HasValue)
                        {
                            entidad.IdResultado = idResultado.Value;
                            await _unitOfWork.SaveAsync();
                        }

                        if (transaccion != null)
                            await transaccion.CommitAsync(cancellationToken);

                        return OperationResult<IdempotenciaResultado<T>>.SuccessResult(
                            new IdempotenciaResultado<T>
                            {
                                Data = operacionResultado.Data,
                                IdResultado = idResultado
                            });
                    }
                    catch
                    {
                        await RevertirReclamoAsync(idReclamo, transaccion, cancellationToken);
                        throw;
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al ejecutar la operación idempotente tipo {Tipo}", tipo);
                return OperationResult<IdempotenciaResultado<T>>.Failure(
                    "No se pudo sincronizar la operación idempotente.", "DATABASE_ERROR");
            }
        }

        private async Task RevertirReclamoAsync(
            int idEntidad,
            IDbContextTransaction? transaccion,
            CancellationToken cancellationToken)
        {
            if (transaccion != null)
            {
                await transaccion.RollbackAsync(cancellationToken);
                _unitOfWork.Context.ChangeTracker.Clear();
                return;
            }

            // Proveedores sin transacciones (InMemory en tests): deshacer la
            // fila reclamada y descartar cambios trackeados.
            _unitOfWork.Context.ChangeTracker.Clear();
            if (idEntidad > 0)
            {
                await _repository.DeleteByIdAsync(idEntidad);
                await _unitOfWork.SaveAsync();
            }
        }

        private void DescartarOperacionesAgregadas()
        {
            foreach (var entry in _unitOfWork.Context.ChangeTracker
                         .Entries<OperacionIdempotente>()
                         .Where(e => e.State == EntityState.Added)
                         .ToList())
            {
                entry.State = EntityState.Detached;
            }
        }

        private static bool EsColisionClaveIdempotente(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("UX_OperacionesIdempotentes", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private static OperacionIdempotenteDto MapDto(OperacionIdempotente entidad) => new()
        {
            Id = entidad.Id,
            ClaveIdempotencia = entidad.ClaveIdempotencia,
            Tipo = entidad.Tipo,
            IdResultado = entidad.IdResultado,
            Fecha = entidad.Fecha
        };
    }
}
