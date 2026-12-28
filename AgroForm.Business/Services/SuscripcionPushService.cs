using System.Net;
using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Gestión de suscripciones Web Push del usuario de la sesión. El endpoint
    /// activo es único por licencia mediante el hash SHA-256 del endpoint.
    /// </summary>
    public class SuscripcionPushService : ServiceBase<SuscripcionPush>, ISuscripcionPushService
    {
        private const int MaxEndpoint = 2048;
        private const int MaxP256dh = 512;
        private const int MaxAuth = 256;
        private const int MaxUserAgent = 300;

        private readonly IConfiguration _configuration;

        public SuscripcionPushService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<SuscripcionPush>> logger,
            IUserContext userContext,
            IConfiguration configuration)
            : base(unitOfWork, logger, userContext)
        {
            _configuration = configuration;
        }

        public Task<OperationResult<string>> ObtenerVapidPublicKeyAsync(CancellationToken cancellationToken = default)
        {
            var key = (_configuration["WebPush:PublicKey"] ?? string.Empty).Trim();
            return Task.FromResult(OperationResult<string>.SuccessResult(key));
        }

        public async Task<OperationResult<SuscripcionPushDto>> SuscribirAsync(
            SuscribirPushRequest? request,
            string? userAgent = null,
            CancellationToken cancellationToken = default)
        {
            if (request == null)
                return OperationResult<SuscripcionPushDto>.Failure("Los datos de la suscripción son inválidos.", "VALIDATION_ERROR");

            var endpoint = (request.Endpoint ?? string.Empty).Trim();
            var p256dh = (request.P256dh ?? string.Empty).Trim();
            var auth = (request.Auth ?? string.Empty).Trim();
            var agente = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent.Trim();

            if (!EsEndpointValido(endpoint))
                return OperationResult<SuscripcionPushDto>.Failure("El endpoint de la suscripción no es una URL HTTP(S) válida.", "VALIDATION_ERROR");

            if (string.IsNullOrEmpty(p256dh) || p256dh.Length > MaxP256dh)
                return OperationResult<SuscripcionPushDto>.Failure($"La clave P256dh es obligatoria (máximo {MaxP256dh} caracteres).", "VALIDATION_ERROR");

            if (string.IsNullOrEmpty(auth) || auth.Length > MaxAuth)
                return OperationResult<SuscripcionPushDto>.Failure($"La clave Auth es obligatoria (máximo {MaxAuth} caracteres).", "VALIDATION_ERROR");

            if (agente != null && agente.Length > MaxUserAgent)
                return OperationResult<SuscripcionPushDto>.Failure($"El User-Agent no puede superar los {MaxUserAgent} caracteres.", "VALIDATION_ERROR");

            if (_userContext.IdUsuario <= 0)
                return OperationResult<SuscripcionPushDto>.Failure("No se pudo identificar al usuario de la sesión.", "VALIDATION_ERROR");

            try
            {
                var hash = CalcularHashEndpoint(endpoint);
                var repo = _unitOfWork.Repository<SuscripcionPush>();
                var existente = await repo.Query()
                    .FirstOrDefaultAsync(s => s.EndpointHash == hash, cancellationToken);

                if (existente == null)
                {
                    existente = new SuscripcionPush
                    {
                        IdUsuario = _userContext.IdUsuario,
                        Endpoint = endpoint,
                        EndpointHash = hash,
                        P256dh = p256dh,
                        Auth = auth,
                        UserAgent = agente,
                        Activa = true,
                        FechaBaja = null
                    };
                    await repo.AddAsync(existente);
                }
                else
                {
                    // Endpoint único por licencia: se actualiza el registro y se
                    // reactiva. El dueño pasa a ser el usuario autenticado actual.
                    existente.IdUsuario = _userContext.IdUsuario;
                    existente.Endpoint = endpoint;
                    existente.P256dh = p256dh;
                    existente.Auth = auth;
                    existente.UserAgent = agente;
                    existente.Activa = true;
                    existente.FechaBaja = null;
                }

                await _unitOfWork.SaveAsync();
                return OperationResult<SuscripcionPushDto>.SuccessResult(MapearDto(existente));
            }
            catch (TenantViolationException)
            {
                return OperationResult<SuscripcionPushDto>.Failure("No se pudo guardar la suscripción.", "VALIDATION_ERROR");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al suscribir push para el usuario {IdUsuario}", _userContext.IdUsuario);
                return OperationResult<SuscripcionPushDto>.Failure("No se pudo guardar la suscripción push.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> DesuscribirAsync(
            DesuscribirPushRequest? request,
            CancellationToken cancellationToken = default)
        {
            var endpoint = (request?.Endpoint ?? string.Empty).Trim();
            if (!EsEndpointValido(endpoint))
                return OperationResult.Failure("El endpoint de la suscripción no es una URL HTTP(S) válida.", "VALIDATION_ERROR");

            try
            {
                var hash = CalcularHashEndpoint(endpoint);
                var suscripcion = await _unitOfWork.Repository<SuscripcionPush>().Query()
                    .FirstOrDefaultAsync(s => s.EndpointHash == hash
                                           && s.IdUsuario == _userContext.IdUsuario,
                        cancellationToken);

                // No se revela si el endpoint pertenece a otro usuario u otra licencia.
                if (suscripcion == null)
                    return OperationResult.Failure("No se encontró la suscripción push.", "NOT_FOUND");

                if (suscripcion.Activa)
                {
                    suscripcion.Activa = false;
                    suscripcion.FechaBaja = TimeHelper.GetArgentinaTime();
                    await _unitOfWork.SaveAsync();
                }

                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al desuscribir push para el usuario {IdUsuario}", _userContext.IdUsuario);
                return OperationResult.Failure("No se pudo dar de baja la suscripción push.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<List<SuscripcionPushDto>>> ListarAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var suscripciones = await _repository.Query()
                    .AsNoTracking()
                    .Where(s => s.IdUsuario == _userContext.IdUsuario)
                    .OrderByDescending(s => s.Id)
                    .Take(20)
                    .ToListAsync(cancellationToken);

                return OperationResult<List<SuscripcionPushDto>>.SuccessResult(
                    suscripciones.Select(MapearDto).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar suscripciones push del usuario {IdUsuario}", _userContext.IdUsuario);
                return OperationResult<List<SuscripcionPushDto>>.Failure(
                    "No se pudieron obtener las suscripciones push.", "DATABASE_ERROR");
            }
        }

        public static bool EsEndpointValido(string? endpoint)
        {
            if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Length > MaxEndpoint)
                return false;

            if (endpoint.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
                return false;

            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
                return false;

            // Web Push sólo por HTTPS (evita SSRF por http interno y cumple los
            // servicios push estándar). No se aceptan hosts locales/internos ni
            // direcciones IP privadas/loopback/link-local.
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                return false;

            var host = uri.Host.Trim().ToLowerInvariant().TrimEnd('.');
            if (string.IsNullOrWhiteSpace(host)
                || host == "localhost"
                || host.EndsWith(".local", StringComparison.Ordinal)
                || host.EndsWith(".internal", StringComparison.Ordinal))
                return false;

            if (IPAddress.TryParse(host, out var ip))
            {
                if (IPAddress.IsLoopback(ip) || EsIpPrivadaOLinkLocal(ip))
                    return false;
            }

            return true;
        }

        internal static bool EsIpPrivadaOLinkLocal(IPAddress ip)
        {
            if (ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();

            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
            {
                var bytes = ip.GetAddressBytes();
                var b0 = bytes[0];
                var b1 = bytes[1];
                return b0 == 10
                    || (b0 == 172 && b1 >= 16 && b1 <= 31)
                    || (b0 == 192 && b1 == 168)
                    || (b0 == 169 && b1 == 254)
                    || b0 == 127
                    || b0 == 0;
            }

            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal)
                    return true;
                return ip.Equals(IPAddress.IPv6Loopback) || ip.Equals(IPAddress.IPv6Any);
            }

            return false;
        }

        public static string CalcularHashEndpoint(string endpoint)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(endpoint));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private static SuscripcionPushDto MapearDto(SuscripcionPush s) => new()
        {
            Id = s.Id,
            Activa = s.Activa,
            UserAgent = s.UserAgent,
            FechaAlta = s.RegistrationDate,
            FechaBaja = s.FechaBaja
        };
    }
}
