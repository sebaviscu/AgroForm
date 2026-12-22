using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// API keys por licencia: se genera un prefijo público y un secreto
    /// aleatorio (CSPRNG), se guarda sólo el hash SHA-256 y se valida en
    /// tiempo constante. La licencia se resuelve desde la propia clave, nunca
    /// desde un idLicencia enviado por el cliente.
    /// </summary>
    public class ApiKeyService : ServiceBase<ApiKeyLicencia>, IApiKeyService
    {
        public const string PrefijoFormato = "agf_";
        public const int LongitudPrefijo = 16;
        public const int LongitudClave = 64;
        public const int LongitudMaximaNombre = 150;
        public const int LongitudMaximaMotivo = 300;

        private readonly ITenantScopeAccessor _tenantAccessor;

        public ApiKeyService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<ApiKeyLicencia>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor)
            : base(unitOfWork, logger, userContext)
        {
            _tenantAccessor = tenantAccessor;
        }

        public async Task<OperationResult<ApiKeyLicenciaCreadaDto>> CrearAsync(
            int idLicencia,
            string? nombre,
            DateTime? fechaExpiracion)
        {
            if (!_userContext.IsSuperAdmin)
                return OperacionProhibida<ApiKeyLicenciaCreadaDto>();

            var nombreNormalizado = (nombre ?? string.Empty).Trim();
            if (nombreNormalizado.Length == 0)
                return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                    "El nombre de la API key es obligatorio.", "VALIDATION_ERROR");

            if (nombreNormalizado.Length > LongitudMaximaNombre)
                return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                    $"El nombre no puede superar los {LongitudMaximaNombre} caracteres.", "VALIDATION_ERROR");

            if (idLicencia <= 0)
                return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                    "La licencia indicada no es válida.", "VALIDATION_ERROR");

            var ahora = TimeHelper.GetArgentinaTime();
            var expiracionNormalizada = NormalizarFechaArgentina(fechaExpiracion);
            if (expiracionNormalizada.HasValue && expiracionNormalizada.Value <= ahora)
                return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                    "La fecha de expiración debe ser posterior al momento actual.", "VALIDATION_ERROR");

            try
            {
                using (_tenantAccessor.BeginSystemScope("administración de api key"))
                {
                    if (!await _unitOfWork.Repository<Licencia>().Query().AnyAsync(l => l.Id == idLicencia))
                        return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                            "La licencia indicada no existe.", "NOT_FOUND");

                    return await CrearInternoAsync(idLicencia, nombreNormalizado, expiracionNormalizada, ahora);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear una API key para la licencia {IdLicencia}", idLicencia);
                return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                    "No se pudo crear la API key.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<ApiKeyLicenciaDto>>> ListarAsync(int idLicencia)
        {
            if (!_userContext.IsSuperAdmin)
                return OperacionProhibida<List<ApiKeyLicenciaDto>>();

            if (idLicencia <= 0)
                return OperationResult<List<ApiKeyLicenciaDto>>.Failure(
                    "La licencia indicada no es válida.", "VALIDATION_ERROR");

            try
            {
                using (_tenantAccessor.BeginSystemScope("consulta de api keys"))
                {
                    if (!await _unitOfWork.Repository<Licencia>().Query().AnyAsync(l => l.Id == idLicencia))
                        return OperationResult<List<ApiKeyLicenciaDto>>.Failure(
                            "La licencia indicada no existe.", "NOT_FOUND");

                    var claves = await _repository.Query()
                        .AsNoTracking()
                        .Where(k => k.IdLicencia == idLicencia)
                        .OrderByDescending(k => k.Id)
                        .ToListAsync();

                    return OperationResult<List<ApiKeyLicenciaDto>>.SuccessResult(
                        claves.Select(MapearDto).ToList());
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar API keys de la licencia {IdLicencia}", idLicencia);
                return OperationResult<List<ApiKeyLicenciaDto>>.Failure(
                    "No se pudieron obtener las API keys.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> RevocarAsync(int id, string? motivo)
        {
            if (!_userContext.IsSuperAdmin)
                return OperationResult.Failure(
                    "Solo un SuperAdmin puede administrar API keys.", "FORBIDDEN");

            if (id <= 0)
                return OperationResult.Failure("La API key indicada no es válida.", "VALIDATION_ERROR");

            var motivoNormalizado = string.IsNullOrWhiteSpace(motivo) ? "Revocada manualmente" : motivo.Trim();
            if (motivoNormalizado.Length > LongitudMaximaMotivo)
                return OperationResult.Failure(
                    $"El motivo no puede superar los {LongitudMaximaMotivo} caracteres.", "VALIDATION_ERROR");

            try
            {
                using (_tenantAccessor.BeginSystemScope("revocación de api key"))
                {
                    var clave = await _repository.Query().FirstOrDefaultAsync(k => k.Id == id);
                    if (clave == null)
                        return OperationResult.Failure("La API key no existe.", "NOT_FOUND");

                    if (!clave.Activo || clave.FechaRevocacion.HasValue)
                        return OperationResult.SuccessResult();

                    clave.Activo = false;
                    clave.FechaRevocacion = TimeHelper.GetArgentinaTime();
                    clave.MotivoRevocacion = motivoNormalizado;

                    await _unitOfWork.SaveAsync();
                    return OperationResult.SuccessResult();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al revocar la API key {Id}", id);
                return OperationResult.Failure("No se pudo revocar la API key.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ApiKeyLicenciaCreadaDto>> RotarAsync(int id)
        {
            if (!_userContext.IsSuperAdmin)
                return OperacionProhibida<ApiKeyLicenciaCreadaDto>();

            if (id <= 0)
                return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                    "La API key indicada no es válida.", "VALIDATION_ERROR");

            try
            {
                using (_tenantAccessor.BeginSystemScope("rotación de api key"))
                {
                    var clave = await _repository.Query().FirstOrDefaultAsync(k => k.Id == id);
                    if (clave == null)
                        return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                            "La API key no existe.", "NOT_FOUND");

                    if (!clave.Activo || clave.FechaRevocacion.HasValue)
                        return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                            "La API key ya está revocada; creá una nueva en lugar de rotarla.", "API_KEY_REVOKED");

                    var ahora = TimeHelper.GetArgentinaTime();
                    var (prefijo, apiKey, hash) = await GenerarCredencialUnicaAsync();

                    clave.Activo = false;
                    clave.FechaRevocacion = ahora;
                    clave.MotivoRevocacion = "Rotación";

                    var nueva = new ApiKeyLicencia
                    {
                        IdLicencia = clave.IdLicencia,
                        Nombre = clave.Nombre,
                        Prefijo = prefijo,
                        Hash = hash,
                        Activo = true,
                        FechaExpiracion = clave.FechaExpiracion
                    };

                    await _repository.AddAsync(nueva);
                    await _unitOfWork.SaveAsync();

                    ApiKeyPrefixRegistry.Registrar(prefijo);

                    return OperationResult<ApiKeyLicenciaCreadaDto>.SuccessResult(new ApiKeyLicenciaCreadaDto
                    {
                        Id = nueva.Id,
                        IdLicencia = nueva.IdLicencia ?? 0,
                        Nombre = nueva.Nombre,
                        Prefijo = nueva.Prefijo,
                        FechaCreacion = nueva.RegistrationDate,
                        FechaExpiracion = nueva.FechaExpiracion,
                        ApiKey = apiKey
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al rotar la API key {Id}", id);
                return OperationResult<ApiKeyLicenciaCreadaDto>.Failure(
                    "No se pudo rotar la API key.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<ApiKeyValidadaDto>> ValidarAsync(string? apiKey)
        {
            if (!TryParsearApiKey(apiKey, out var claveNormalizada, out var prefijo, out var errorFormato))
                return OperationResult<ApiKeyValidadaDto>.Failure("API key inválida.", errorFormato);

            try
            {
                using (_tenantAccessor.BeginSystemScope("validación de api key"))
                {
                    var registro = await _repository.Query()
                        .FirstOrDefaultAsync(k => k.Prefijo == prefijo);

                    if (registro == null || !HashCoincide(claveNormalizada, registro.Hash))
                    {
                        _logger.LogWarning(
                            "Intento de autenticación con API key inválida (prefijo {Prefijo}).",
                            prefijo);
                        return OperationResult<ApiKeyValidadaDto>.Failure(
                            "API key inválida.", "API_KEY_INVALID");
                    }

                    if (!registro.Activo || registro.FechaRevocacion.HasValue)
                        return OperationResult<ApiKeyValidadaDto>.Failure(
                            "API key revocada.", "API_KEY_REVOKED");

                    var ahora = TimeHelper.GetArgentinaTime();
                    if (registro.FechaExpiracion.HasValue && registro.FechaExpiracion.Value <= ahora)
                        return OperationResult<ApiKeyValidadaDto>.Failure(
                            "API key expirada.", "API_KEY_EXPIRED");

                    ApiKeyPrefixRegistry.Registrar(prefijo);

                    registro.UltimoUso = ahora;
                    registro.CantidadUsos += 1;

                    try
                    {
                        await _unitOfWork.SaveAsync();
                    }
                    catch (Exception ex)
                    {
                        // El uso se registra como auditoría; si falla el
                        // update no se rechaza una clave ya validada.
                        _logger.LogWarning(
                            ex,
                            "No se pudo registrar el último uso de la API key {Prefijo}.",
                            prefijo);
                    }

                    _logger.LogInformation(
                        "API key {Prefijo} validada para la licencia {IdLicencia}.",
                        prefijo,
                        registro.IdLicencia);

                    return OperationResult<ApiKeyValidadaDto>.SuccessResult(new ApiKeyValidadaDto
                    {
                        Id = registro.Id,
                        IdLicencia = registro.IdLicencia ?? 0,
                        Prefijo = registro.Prefijo,
                        Nombre = registro.Nombre
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al validar una API key (prefijo {Prefijo})", prefijo);
                return OperationResult<ApiKeyValidadaDto>.Failure(
                    "No se pudo validar la API key.", "DATABASE_ERROR");
            }
        }

        private async Task<OperationResult<ApiKeyLicenciaCreadaDto>> CrearInternoAsync(
            int idLicencia,
            string nombreNormalizado,
            DateTime? fechaExpiracion,
            DateTime ahora)
        {
            var (prefijo, apiKey, hash) = await GenerarCredencialUnicaAsync();

            var entidad = new ApiKeyLicencia
            {
                IdLicencia = idLicencia,
                Nombre = nombreNormalizado,
                Prefijo = prefijo,
                Hash = hash,
                Activo = true,
                FechaExpiracion = fechaExpiracion
            };

            await _repository.AddAsync(entidad);
            await _unitOfWork.SaveAsync();

            ApiKeyPrefixRegistry.Registrar(prefijo);

            _logger.LogInformation(
                "API key {Prefijo} creada para la licencia {IdLicencia}.",
                prefijo,
                idLicencia);

            return OperationResult<ApiKeyLicenciaCreadaDto>.SuccessResult(new ApiKeyLicenciaCreadaDto
            {
                Id = entidad.Id,
                IdLicencia = idLicencia,
                Nombre = entidad.Nombre,
                Prefijo = entidad.Prefijo,
                FechaCreacion = entidad.RegistrationDate ?? ahora,
                FechaExpiracion = entidad.FechaExpiracion,
                ApiKey = apiKey
            });
        }

        private async Task<(string Prefijo, string ApiKey, string Hash)> GenerarCredencialUnicaAsync()
        {
            while (true)
            {
                var (prefijo, apiKey, hash) = GenerarCredencial();
                var existe = await _repository.Query().AnyAsync(k => k.Prefijo == prefijo);
                if (!existe)
                    return (prefijo, apiKey, hash);
            }
        }

        private static (string Prefijo, string ApiKey, string Hash) GenerarCredencial()
        {
            var prefijo = Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
            var secreto = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');

            var apiKey = $"{PrefijoFormato}{prefijo}_{secreto}";
            return (prefijo, apiKey, Hashear(apiKey));
        }

        private static string Hashear(string apiKey)
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)))
                .ToLowerInvariant();
        }

        private static bool HashCoincide(string apiKey, string hashGuardado)
        {
            byte[] esperado;
            try
            {
                esperado = Convert.FromHexString(hashGuardado);
            }
            catch (FormatException)
            {
                return false;
            }

            var calculado = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
            return esperado.Length == calculado.Length
                && CryptographicOperations.FixedTimeEquals(esperado, calculado);
        }

        private static bool TryParsearApiKey(
            string? apiKey,
            out string claveNormalizada,
            out string prefijo,
            out string errorCode)
        {
            claveNormalizada = (apiKey ?? string.Empty).Trim();
            prefijo = string.Empty;
            errorCode = "API_KEY_INVALID";

            if (claveNormalizada.Length == 0)
            {
                errorCode = "API_KEY_MISSING";
                return false;
            }

            if (claveNormalizada.Length != LongitudClave
                || !claveNormalizada.StartsWith(PrefijoFormato, StringComparison.Ordinal)
                || claveNormalizada[PrefijoFormato.Length + LongitudPrefijo] != '_')
            {
                return false;
            }

            var prefijoInicio = PrefijoFormato.Length;
            var prefijoCandidato = claveNormalizada.Substring(prefijoInicio, LongitudPrefijo);
            if (!prefijoCandidato.All(EsHexMayuscula))
                return false;

            var secretoInicio = prefijoInicio + LongitudPrefijo + 1;
            var secreto = claveNormalizada.AsSpan(secretoInicio);
            foreach (var caracter in secreto)
            {
                if (!(char.IsAsciiLetterOrDigit(caracter) || caracter == '-' || caracter == '_'))
                    return false;
            }

            prefijo = prefijoCandidato;
            return true;
        }

        private static bool EsHexMayuscula(char caracter)
            => caracter is >= '0' and <= '9' or >= 'A' and <= 'F';

        private static DateTime? NormalizarFechaArgentina(DateTime? fecha)
        {
            if (!fecha.HasValue)
                return null;

            if (fecha.Value.Kind == DateTimeKind.Utc)
            {
                return TimeZoneInfo.ConvertTimeFromUtc(
                    fecha.Value,
                    TimeZoneInfo.FindSystemTimeZoneById("Argentina Standard Time"));
            }

            return fecha.Value;
        }

        private static ApiKeyLicenciaDto MapearDto(ApiKeyLicencia entidad) => new()
        {
            Id = entidad.Id,
            IdLicencia = entidad.IdLicencia ?? 0,
            Nombre = entidad.Nombre,
            Prefijo = entidad.Prefijo,
            Activo = entidad.Activo && !entidad.FechaRevocacion.HasValue,
            FechaCreacion = entidad.RegistrationDate,
            FechaExpiracion = entidad.FechaExpiracion,
            FechaRevocacion = entidad.FechaRevocacion,
            MotivoRevocacion = entidad.MotivoRevocacion,
            UltimoUso = entidad.UltimoUso,
            CantidadUsos = entidad.CantidadUsos
        };

        private static OperationResult<T> OperacionProhibida<T>() =>
            OperationResult<T>.Failure("Solo un SuperAdmin puede administrar API keys.", "FORBIDDEN");
    }
}
