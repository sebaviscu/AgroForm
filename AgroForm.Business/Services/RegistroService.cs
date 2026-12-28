using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Registro público autoservicio, activación de cuenta por token y reenvío del mail
    /// de activación. Los flujos son anónimos, por lo que abren un system scope acotado
    /// (igual que el login) y consultan siempre a través de los filtros de tenancy.
    /// </summary>
    public class RegistroService : IRegistroService
    {
        private const int TokenBytes = 32;
        private const int TokenHorasDefault = 24;
        private const string UsuarioAuditoria = "registro-web";
        private const string BaseUrlDefault = "https://localhost:7001";
        private const string MensajeErrorGenerico =
            "No se pudo completar la operación. Intentá nuevamente más tarde.";

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<RegistroService> _logger;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IEmailService _emailService;
        private readonly IConfiguration _configuration;
        private readonly ISesionInvalidacionService? _sesionInvalidacion;

        public RegistroService(
            IUnitOfWork unitOfWork,
            ILogger<RegistroService> logger,
            ITenantScopeAccessor tenantAccessor,
            IEmailService emailService,
            IConfiguration configuration,
            ISesionInvalidacionService? sesionInvalidacion = null)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _tenantAccessor = tenantAccessor;
            _emailService = emailService;
            _configuration = configuration;
            _sesionInvalidacion = sesionInvalidacion;
        }

        public async Task<OperationResult> RegistrarAsync(RegistroUsuarioRequest request)
        {
            if (request == null)
                return OperationResult.Failure("Los datos del registro son inválidos.", "VALIDATION_ERROR");

            var nombre = (request.Nombre ?? string.Empty).Trim();
            var razonSocial = (request.RazonSocial ?? string.Empty).Trim();
            var telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim();
            var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
            var password = request.Password ?? string.Empty;

            if (string.IsNullOrWhiteSpace(nombre) || nombre.Length > 150)
                return OperationResult.Failure("Ingresá tu nombre y apellido (máximo 150 caracteres).", "VALIDATION_ERROR");

            if (!EsEmailValido(email))
                return OperationResult.Failure("Ingresá un email válido.", "VALIDATION_ERROR");

            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
                return OperationResult.Failure("La contraseña debe tener al menos 8 caracteres.", "VALIDATION_ERROR");

            if (password.Length > 128)
                return OperationResult.Failure("La contraseña no puede superar los 128 caracteres.", "VALIDATION_ERROR");

            if (string.IsNullOrWhiteSpace(razonSocial) || razonSocial.Length > 200)
                return OperationResult.Failure("Ingresá el nombre del campo o empresa (máximo 200 caracteres).", "VALIDATION_ERROR");

            if (telefono is { Length: > 50 })
                return OperationResult.Failure("El teléfono no puede superar los 50 caracteres.", "VALIDATION_ERROR");

            if (!request.AceptaTerminos)
                return OperationResult.Failure("Tenés que aceptar los términos y la política de privacidad.", "VALIDATION_ERROR");

            var now = TimeHelper.GetArgentinaTime();
            var horasVigencia = HorasVigenciaToken();

            Licencia? licencia = null;
            Usuario? usuario = null;
            string rawToken = string.Empty;

            try
            {
                // La estrategia de ejecución de EF Core es obligatoria cuando el
                // DbContext usa EnableRetryOnFailure y se abren transacciones manuales.
                var strategy = _unitOfWork.Context.Database.CreateExecutionStrategy();
                var resultado = await strategy.ExecuteAsync(async () =>
                {
                    // Un reintento transitorio del execution strategy debe empezar con
                    // el change tracker limpio y los locales reiniciados: la transacción
                    // anterior se revirtió y las entidades ya no deben reinsertarse.
                    _unitOfWork.Context.ChangeTracker.Clear();
                    licencia = null;
                    usuario = null;
                    rawToken = string.Empty;

                    // Scope de sistema acotado solo a la parte de base: el mail se
                    // envía después, fuera del scope, para no sostener privilegios
                    // de sistema durante una llamada SMTP.
                    using var _ = _tenantAccessor.BeginSystemScope("registro público de cuenta");

                    var usuarioRepo = _unitOfWork.Repository<Usuario>();
                    if (await usuarioRepo.Query().AnyAsync(u => u.Email == email))
                    {
                        return OperationResult.Failure(
                            "El email ya está registrado.", "EMAIL_ALREADY_EXISTS");
                    }

                    await using var transaction = _unitOfWork.Context.Database.IsRelational()
                        ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                        : null;

                    // 1. Licencia gratuita sin vencimiento por ahora.
                    var planGratuito = await _unitOfWork.Repository<PlanLicencia>().Query()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Codigo == PlanLicencia.CodigoGratuito && p.Activo);
                    licencia = new Licencia
                    {
                        RazonSocial = razonSocial,
                        NombreContacto = nombre,
                        NumeroContacto = telefono,
                        TipoLicencia = TipoLicenciaEnum.Basica,
                        Activo = true,
                        EsPrueba = false,
                        FechaFinPrueba = null,
                        EsPlanGratuito = true,
                        IdPlan = planGratuito?.Id,
                        RegistrationDate = now,
                        RegistrationUser = UsuarioAuditoria
                    };
                    await _unitOfWork.Repository<Licencia>().AddAsync(licencia);
                    await _unitOfWork.SaveAsync();

                    // 2. Usuario administrador pendiente de activación.
                    usuario = new Usuario
                    {
                        IdLicencia = licencia.Id,
                        Nombre = nombre,
                        Email = email,
                        PhoneNumber = telefono,
                        Rol = Roles.Administrador,
                        Activo = true,
                        EmailConfirmed = false,
                        SuperAdmin = false,
                        PasswordHash = UsuarioService.HashPassword(password),
                        PasswordSalt = Array.Empty<byte>(),
                        IdMonedaReferencia = (int)Monedas.DolarOficial,
                        RegistrationDate = now,
                        RegistrationUser = UsuarioAuditoria
                    };
                    await usuarioRepo.AddAsync(usuario);
                    await _unitOfWork.SaveAsync();

                    // 3. Cultivos y catálogos globales para la licencia nueva.
                    await LicenciaProvisioningHelper.SembrarCatalogosYCultivosAsync(_unitOfWork, licencia.Id);

                    // 4. Token de activación: en base guardamos solo el hash SHA-256.
                    rawToken = GenerarToken();
                    var token = new TokenUsuario
                    {
                        IdLicencia = licencia.Id,
                        IdUsuario = usuario.Id,
                        Tipo = TipoTokenUsuario.ActivacionCuenta,
                        TokenHash = HashearToken(rawToken),
                        FechaCreacion = now,
                        FechaExpiracion = now.AddHours(horasVigencia),
                        RegistrationDate = now,
                        RegistrationUser = UsuarioAuditoria
                    };
                    await _unitOfWork.Repository<TokenUsuario>().AddAsync(token);
                    await _unitOfWork.SaveAsync();

                    if (transaction != null)
                        await transaction.CommitAsync();

                    FinalizarContextoTrasCommit();

                    return OperationResult.SuccessResult();
                });

                if (!resultado.Success)
                    return resultado;
            }
            catch (DbUpdateException ex) when (EsViolacionEmailUnico(ex))
            {
                _logger.LogWarning("Registro con email duplicado (carrera) para {Email}", email);
                return OperationResult.Failure("El email ya está registrado.", "EMAIL_ALREADY_EXISTS");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar una cuenta nueva");
                return OperationResult.Failure(MensajeErrorGenerico, "DATABASE_ERROR");
            }

            // 5. El alta ya quedó confirmada y el scope de sistema cerrado: un fallo
            // de SMTP no revierte el alta ni bloquea la respuesta.
            try
            {
                var urlActivacion = ConstruirUrlActivacion(rawToken);
                // Flujo público de activación: siempre con la marca RindeCampo (ADR 0004).
                await _emailService.EnviarActivacionCuentaAsync(
                    email,
                    nombre,
                    urlActivacion,
                    horasVigencia,
                    referencia: $"Licencia:{licencia!.Id};Usuario:{usuario!.Id}",
                    marca: null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "No se pudo enviar el mail de activación del usuario {UsuarioId}", usuario!.Id);
            }

            return OperationResult.SuccessResult();
        }

        public async Task<OperationResult> ActivarCuentaAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return OperationResult.Failure("El enlace de activación no es válido o expiró.", "INVALID_TOKEN");

            var hash = HashearToken(token.Trim());
            var now = TimeHelper.GetArgentinaTime();

            try
            {
                var strategy = _unitOfWork.Context.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                    // Limpiar tracking por si el execution strategy reintenta tras un
                    // error transitorio: la transacción previa se revirtió completa.
                    _unitOfWork.Context.ChangeTracker.Clear();

                    using var _ = _tenantAccessor.BeginSystemScope("activación de cuenta");

                    await using var transaction = _unitOfWork.Context.Database.IsRelational()
                        ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                        : null;

                    var tokenRepo = _unitOfWork.Repository<TokenUsuario>();
                    var tokenEntidad = await tokenRepo.Query()
                        .Include(t => t.Usuario)
                        .FirstOrDefaultAsync(t => t.TokenHash == hash
                                               && t.Tipo == TipoTokenUsuario.ActivacionCuenta);

                    if (tokenEntidad == null || tokenEntidad.FechaUso != null)
                        return OperationResult.Failure("El enlace de activación no es válido o expiró.", "INVALID_TOKEN");

                    if (tokenEntidad.FechaExpiracion <= now)
                        return OperationResult.Failure("El enlace de activación expiró. Pedí un reenvío.", "EXPIRED_TOKEN");

                    // La relación TokenUsuario -> Usuario es requerida (FK no nula): si el
                    // usuario no existe, el Include no devuelve la fila y se rechaza arriba.
                    var usuario = tokenEntidad.Usuario!;

                    // Un usuario desactivado o una licencia inactiva no deben poder activarse:
                    // se responde el mismo error genérico del token sin consumirlo.
                    if (!usuario.Activo || !usuario.IdLicencia.HasValue)
                        return OperationResult.Failure("El enlace de activación no es válido o expiró.", "INVALID_TOKEN");

                    var licencia = await _unitOfWork.Repository<Licencia>().Query()
                        .FirstOrDefaultAsync(l => l.Id == usuario.IdLicencia.Value);
                    if (licencia == null || !licencia.Activo)
                        return OperationResult.Failure("El enlace de activación no es válido o expiró.", "INVALID_TOKEN");

                    if (usuario.EmailConfirmed)
                        return OperationResult.Failure("Tu cuenta ya está activada. Podés iniciar sesión.", "ALREADY_CONFIRMED");

                    // En SQL Server la marca de uso es condicional (WHERE FechaUso IS NULL)
                    // para que dos POST concurrentes con el mismo token no puedan ganar ambos.
                    if (_unitOfWork.Context.Database.IsRelational())
                    {
                        var actualizados = await tokenRepo.Query()
                            .Where(t => t.Id == tokenEntidad.Id && t.FechaUso == null)
                            .ExecuteUpdateAsync(setters => setters
                                .SetProperty(t => t.FechaUso, now)
                                .SetProperty(t => t.ModificationDate, now)
                                .SetProperty(t => t.ModificationUser, UsuarioAuditoria));

                        if (actualizados != 1)
                        {
                            return OperationResult.Failure(
                                "El enlace de activación no es válido o expiró.", "INVALID_TOKEN");
                        }
                    }

                    tokenEntidad.FechaUso = now;
                    tokenEntidad.ModificationDate = now;
                    tokenEntidad.ModificationUser = UsuarioAuditoria;

                    usuario.EmailConfirmed = true;
                    usuario.ModificationDate = now;
                    usuario.ModificationUser = UsuarioAuditoria;

                    // Cualquier otro token de activación pendiente del mismo usuario queda inutilizado.
                    var otrosPendientes = await tokenRepo.Query()
                        .Where(t => t.IdUsuario == tokenEntidad.IdUsuario
                                 && t.Id != tokenEntidad.Id
                                 && t.Tipo == TipoTokenUsuario.ActivacionCuenta
                                 && t.FechaUso == null)
                        .ToListAsync();

                    foreach (var otro in otrosPendientes)
                    {
                        otro.FechaUso = now;
                        otro.ModificationDate = now;
                        otro.ModificationUser = UsuarioAuditoria;
                    }

                    await _unitOfWork.SaveAsync();

                    if (transaction != null)
                        await transaction.CommitAsync();

                    // La confirmación de email cambia un dato de autorización
                    // de la cuenta: se invalida cualquier foto cacheada.
                    _sesionInvalidacion?.InvalidarUsuario(usuario.Id);

                    FinalizarContextoTrasCommit();

                    return OperationResult.SuccessResult();
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al activar una cuenta con token");
                return OperationResult.Failure(MensajeErrorGenerico, "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> ReenviarActivacionAsync(string? email)
        {
            var emailNormalizado = (email ?? string.Empty).Trim().ToLowerInvariant();
            if (!EsEmailValido(emailNormalizado))
                return OperationResult.Failure("Ingresá un email válido.", "VALIDATION_ERROR");

            var now = TimeHelper.GetArgentinaTime();
            var horasVigencia = HorasVigenciaToken();
            Usuario? usuario = null;
            string rawToken = string.Empty;
            int nuevoTokenId = 0;

            try
            {
                var strategy = _unitOfWork.Context.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    // Reintento idempotente: no arrastrar entidades ni valores del intento fallido.
                    _unitOfWork.Context.ChangeTracker.Clear();
                    usuario = null;
                    rawToken = string.Empty;
                    nuevoTokenId = 0;

                    using var _ = _tenantAccessor.BeginSystemScope("reenvío de activación de cuenta");

                    usuario = await _unitOfWork.Repository<Usuario>().Query()
                        .FirstOrDefaultAsync(u => u.Email == emailNormalizado);

                    // Respuesta genérica: no se revela si el email existe, si está activo,
                    // si ya fue confirmado, si no tiene licencia o si la licencia está inactiva.
                    if (usuario == null || !usuario.Activo || usuario.EmailConfirmed
                        || !usuario.IdLicencia.HasValue)
                    {
                        usuario = null;
                        return true;
                    }

                    var licencia = await _unitOfWork.Repository<Licencia>().Query()
                        .FirstOrDefaultAsync(l => l.Id == usuario.IdLicencia.Value);
                    if (licencia == null || !licencia.Activo)
                    {
                        usuario = null;
                        return true;
                    }

                    await using var transaction = _unitOfWork.Context.Database.IsRelational()
                        ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                        : null;

                    // No se invalidan los tokens previos todavía: si el envío del mail
                    // nuevo falla, el enlace anterior debe seguir siendo válido.
                    rawToken = GenerarToken();
                    var token = new TokenUsuario
                    {
                        IdLicencia = usuario.IdLicencia,
                        IdUsuario = usuario.Id,
                        Tipo = TipoTokenUsuario.ActivacionCuenta,
                        TokenHash = HashearToken(rawToken),
                        FechaCreacion = now,
                        FechaExpiracion = now.AddHours(horasVigencia),
                        RegistrationDate = now,
                        RegistrationUser = UsuarioAuditoria
                    };
                    await _unitOfWork.Repository<TokenUsuario>().AddAsync(token);
                    await _unitOfWork.SaveAsync();
                    nuevoTokenId = token.Id;

                    if (transaction != null)
                        await transaction.CommitAsync();

                    FinalizarContextoTrasCommit();

                    return true;
                });

                if (usuario == null)
                    return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al reenviar la activación de cuenta");
                return OperationResult.Failure(MensajeErrorGenerico, "DATABASE_ERROR");
            }

            // El scope de sistema ya está cerrado antes de abrir SMTP.
            try
            {
                var urlActivacion = ConstruirUrlActivacion(rawToken);
                // Flujo público de activación: siempre con la marca RindeCampo (ADR 0004).
                await _emailService.EnviarActivacionCuentaAsync(
                    emailNormalizado,
                    usuario!.Nombre,
                    urlActivacion,
                    horasVigencia,
                    referencia: $"Licencia:{usuario.IdLicencia};Usuario:{usuario.Id}",
                    marca: null);
            }
            catch (Exception ex)
            {
                // El token nuevo queda pendiente aunque no haya llegado el mail; el
                // token anterior sigue vigente para no dejar al usuario sin enlace.
                _logger.LogError(ex,
                    "No se pudo reenviar el mail de activación del usuario {UsuarioId}", usuario!.Id);
                return OperationResult.SuccessResult();
            }

            // Recién con el mail nuevo enviado se invalidan los tokens anteriores.
            try
            {
                await InvalidarTokensPreviosReenvioAsync(usuario!.Id, nuevoTokenId, now);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "No se pudieron invalidar tokens de activación previos del usuario {UsuarioId}",
                    usuario!.Id);
            }

            return OperationResult.SuccessResult();
        }

        private async Task InvalidarTokensPreviosReenvioAsync(int idUsuario, int nuevoTokenId, DateTime now)
        {
            var strategy = _unitOfWork.Context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                _unitOfWork.Context.ChangeTracker.Clear();

                using var _ = _tenantAccessor.BeginSystemScope("reenvío: invalidar tokens anteriores");

                await using var transaction = _unitOfWork.Context.Database.IsRelational()
                    ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                    : null;

                var tokenRepo = _unitOfWork.Repository<TokenUsuario>();
                var anteriores = await tokenRepo.Query()
                    .Where(t => t.IdUsuario == idUsuario
                             && t.Id != nuevoTokenId
                             && t.Tipo == TipoTokenUsuario.ActivacionCuenta
                             && t.FechaUso == null)
                    .ToListAsync();

                foreach (var anterior in anteriores)
                {
                    anterior.FechaUso = now;
                    anterior.ModificationDate = now;
                    anterior.ModificationUser = UsuarioAuditoria;
                }

                if (anteriores.Count > 0)
                    await _unitOfWork.SaveAsync();

                if (transaction != null)
                    await transaction.CommitAsync();

                FinalizarContextoTrasCommit();

                return true;
            });
        }

        /// <summary>
        /// Desacopla las entidades trackeadas y cierra la conexión todavía dentro
        /// del system scope. Así el interceptor restaura la cadena de aplicación al
        /// salir del scope (antes de enviar el mail) y no quedan entidades de tenant
        /// en el change tracker del contexto compartido por el request.
        /// </summary>
        private void FinalizarContextoTrasCommit()
        {
            _unitOfWork.Context.ChangeTracker.Clear();
            if (_unitOfWork.Context.Database.IsRelational())
                _unitOfWork.Context.Database.CloseConnection();
        }

        private int HorasVigenciaToken()
        {
            var configurado = _configuration["Registro:TokenHorasVigencia"];
            if (int.TryParse(configurado, out var horas) && horas > 0 && horas <= 168)
                return horas;
            return TokenHorasDefault;
        }

        private string ConstruirUrlActivacion(string rawToken)
        {
            var baseUrl = _configuration["App:PublicBaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl))
                baseUrl = BaseUrlDefault;

            return $"{baseUrl.Trim().TrimEnd('/')}/Access/Activar?token={Uri.EscapeDataString(rawToken)}";
        }

        private static bool EsEmailValido(string email)
        {
            if (string.IsNullOrWhiteSpace(email) || email.Length > 256 || email.Any(char.IsWhiteSpace))
                return false;

            return MailAddress.TryCreate(email, out var direccion)
                && string.Equals(direccion.Address, email, StringComparison.OrdinalIgnoreCase);
        }

        private static bool EsViolacionEmailUnico(DbUpdateException ex)
        {
            var mensaje = ex.InnerException?.Message ?? ex.Message;
            return mensaje.Contains("IX_Usuarios_Email", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)
                || mensaje.Contains("UNIQUE constraint", StringComparison.OrdinalIgnoreCase);
        }

        private static string GenerarToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(TokenBytes);
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        private static string HashearToken(string token)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
    }
}
