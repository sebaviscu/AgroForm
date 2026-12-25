using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Business.Services;
using AgroForm.Model.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class UsuarioService : ServiceBase<Usuario>, IUsuarioService
    {
        public const int MinPasswordLength = 8;
        public const int MaxPasswordLength = 128;

        private static readonly Usuario DummyPasswordUser = new();
        private static readonly string DummyPasswordHash =
            new PasswordHasher<Usuario>().HashPassword(DummyPasswordUser, "dummy-password-not-used-for-login");

        private readonly PasswordHasher<Usuario> _passwordHasher;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IPlanLicenciaService _planLicenciaService;

        public UsuarioService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<Usuario>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            IPlanLicenciaService planLicenciaService)
            : base(unitOfWork, logger, userContext)
        {
            _passwordHasher = new PasswordHasher<Usuario>();
            _tenantAccessor = tenantAccessor;
            _planLicenciaService = planLicenciaService;
        }

        public override async Task<OperationResult<Usuario>> CreateAsync(Usuario entity)
        {
            // El alta genérica debe recibir una contraseña ya hasheada por el
            // controlador; nunca se acepta el hash que venga del cliente.
            if (string.IsNullOrWhiteSpace(entity.PasswordHash))
            {
                return OperationResult<Usuario>.Failure(
                    "La contraseña es obligatoria para crear un usuario.",
                    "VALIDATION_ERROR");
            }

            if (!_userContext.IsSuperAdmin && (entity.Rol == Roles.SuperAdmin || entity.SuperAdmin))
            {
                return OperationResult<Usuario>.Failure(
                    "No tiene permisos para crear un SuperAdmin.",
                    "FORBIDDEN");
            }

            entity.Email = NormalizarEmail(entity.Email);

            // El alta administrativa no pasa por el flujo de activación por mail:
            // la cuenta queda confirmada para poder iniciar sesión.
            entity.EmailConfirmed = true;

            // El email es único a nivel global: el login resuelve por email.
            var validaEmail = await GetUserByEmailAsync(entity.Email);

            if (validaEmail != null)
            {
                return OperationResult<Usuario>.Failure("El email ingresado, ya existe");
            }

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                entity.Id = 0;

                var validacionPlan = await _planLicenciaService.ValidarCreacionUsuarioAsync(entity);
                if (!validacionPlan.Success)
                {
                    return OperationResult<Usuario>.Failure(
                        validacionPlan.ErrorMessage, validacionPlan.ErrorCode);
                }

                return await base.CreateAsync(entity);
            });
        }

        public override async Task<OperationResult<List<Usuario>>> CreateRangeAsync(List<Usuario> entityList)
        {
            foreach (var entity in entityList)
            {
                if (string.IsNullOrWhiteSpace(entity.PasswordHash))
                {
                    return OperationResult<List<Usuario>>.Failure(
                        "La contraseña es obligatoria para crear un usuario.",
                        "VALIDATION_ERROR");
                }

                if (!_userContext.IsSuperAdmin && (entity.Rol == Roles.SuperAdmin || entity.SuperAdmin))
                {
                    return OperationResult<List<Usuario>>.Failure(
                        "No tiene permisos para crear un SuperAdmin.",
                        "FORBIDDEN");
                }

                entity.Email = NormalizarEmail(entity.Email);
                entity.EmailConfirmed = true;

                var validaEmail = await GetUserByEmailAsync(entity.Email);
                if (validaEmail != null)
                {
                    return OperationResult<List<Usuario>>.Failure("El email ingresado, ya existe");
                }
            }

            await using var bloqueo = await PlanLicenciaLock.AdquirirAsync(
                _unitOfWork, _userContext.IdLicencia.GetValueOrDefault());

            return await bloqueo.EjecutarAsync(async () =>
            {
                foreach (var entity in entityList)
                    entity.Id = 0;

                var validacionPlan = await _planLicenciaService.ValidarCreacionUsuariosAsync(entityList);
                if (!validacionPlan.Success)
                {
                    return OperationResult<List<Usuario>>.Failure(
                        validacionPlan.ErrorMessage, validacionPlan.ErrorCode);
                }

                return await base.CreateRangeAsync(entityList);
            });
        }

        public override async Task<OperationResult<Usuario>> UpdateAsync(Usuario entity)
        {
            if (!_userContext.IsSuperAdmin && entity.Rol == Roles.SuperAdmin)
            {
                return OperationResult<Usuario>.Failure(
                    "No tiene permisos para asignar el rol SuperAdmin.",
                    "FORBIDDEN");
            }

            entity.Email = NormalizarEmail(entity.Email);

            var existenteConEmail = await GetUserByEmailAsync(entity.Email);
            if (existenteConEmail != null && existenteConEmail.Id != entity.Id)
            {
                return OperationResult<Usuario>.Failure("El email ingresado ya existe");
            }

            return await base.UpdateAsync(entity);
        }

        public static string NormalizarEmail(string? email)
            => (email ?? string.Empty).Trim().ToLowerInvariant();

        public override async Task<OperationResult<List<Usuario>>> GetAllAsync()
        {
            if (_userContext.IsSuperAdmin)
                return await base.GetAllAsync();

            try
            {
                // Un usuario de licencia no debe ver las cuentas globales
                // (SuperAdmin) aunque el filtro opcional las permita.
                var lista = await _repository.Query()
                    .Where(u => u.IdLicencia == _userContext.IdLicencia)
                    .AsNoTracking()
                    .ToListAsync();

                return OperationResult<List<Usuario>>.SuccessResult(lista);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al listar usuarios de la licencia");
                return OperationResult<List<Usuario>>.Failure(
                    "No se pudieron leer los usuarios.", "DATABASE_ERROR");
            }
        }

        public override async Task<OperationResult<Usuario>> GetByIdAsync(int id)
        {
            var result = await base.GetByIdAsync(id);

            if (result.Success
                && result.Data is { IdLicencia: null }
                && !_userContext.IsSuperAdmin)
            {
                return OperationResult<Usuario>.Failure("No se encontró el registro", "NOT_FOUND");
            }

            return result;
        }

        public async Task<Usuario?> GetUserByEmailAsync(string email)
        {
            // Se ejecuta antes de conocer la licencia (login) y también para
            // validar unicidad global de email: requiere scope de sistema.
            var emailNormalizado = NormalizarEmail(email);
            using var _ = _tenantAccessor.BeginSystemScope("login/consulta de usuario por email");
            return await _repository.Query()
                .FirstOrDefaultAsync(x => x.Email == emailNormalizado);
        }

        public async Task<bool> ValidateUserAsync(string email, string password)
        {
            var user = await GetUserByEmailAsync(email);
            if (string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength)
                return false;

            if (user == null)
            {
                // La cuenta no existe: verificar contra un hash dummy con el
                // mismo costo PBKDF2 para no filtrar existencia por timing.
                _passwordHasher.VerifyHashedPassword(DummyPasswordUser, DummyPasswordHash, password);
                return false;
            }

            return await VerifyPasswordHash(password, user);
        }

        public async Task<bool> VerifyPasswordHash(string password, Usuario user)
        {
            if (string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength)
                return false;

            // Intentar con el nuevo PasswordHasher (PBKDF2)
            var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
            if (result == PasswordVerificationResult.Success)
                return true;

            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                // El login corre sin claims todavía: el rehash es una escritura
                // de sistema explícita sobre el usuario ya autenticado.
                using var _ = _tenantAccessor.BeginSystemScope("rehash de contraseña");
                user.PasswordHash = _passwordHasher.HashPassword(user, password);
                await _repository.UpdateAsync(user);
                await _unitOfWork.SaveAsync();
                return true;
            }

            // Fallback: verificar con HMACSHA512 antiguo para compatibilidad
            if (user.PasswordSalt != null && user.PasswordSalt.Length > 0)
            {
                using var hmac = new HMACSHA512(user.PasswordSalt);
                var computedHash = hmac.ComputeHash(Encoding.UTF8.GetBytes(password));
                var computedHashBase64 = Convert.ToBase64String(computedHash);
                var expectedBytes = Encoding.UTF8.GetBytes(user.PasswordHash ?? string.Empty);
                var computedBytes = Encoding.UTF8.GetBytes(computedHashBase64);
                var oldHashMatch = expectedBytes.Length == computedBytes.Length
                    && CryptographicOperations.FixedTimeEquals(computedBytes, expectedBytes);

                if (oldHashMatch)
                {
                    using var _ = _tenantAccessor.BeginSystemScope("rehash de contraseña legacy");
                    user.PasswordHash = _passwordHasher.HashPassword(user, password);
                    user.PasswordSalt = Array.Empty<byte>();
                    await _repository.UpdateAsync(user);
                    await _unitOfWork.SaveAsync();
                    return true;
                }
            }

            return false;
        }

        public static string HashPassword(string password)
        {
            if (string.IsNullOrWhiteSpace(password) || password.Length < MinPasswordLength)
                throw new ArgumentException("La contraseña debe tener al menos 8 caracteres.", nameof(password));

            if (password.Length > MaxPasswordLength)
                throw new ArgumentException($"La contraseña no puede superar los {MaxPasswordLength} caracteres.", nameof(password));

            var hasher = new PasswordHasher<Usuario>();
            return hasher.HashPassword(new Usuario(), password);
        }

        public async Task<OperationResult<Usuario>> UpdateUserProfileAsync(int id, string nombre, string email, string phoneNumber)
        {
            try
            {
                if (!_userContext.IsSuperAdmin && id != _userContext.IdUsuario)
                {
                    return OperationResult<Usuario>.Failure(
                        "No tiene permisos para modificar el perfil de otro usuario.",
                        "FORBIDDEN");
                }

                var getResult = await GetByIdAsync(id);
                if (!getResult.Success)
                {
                    return OperationResult<Usuario>.Failure("Usuario no encontrado", "NOT_FOUND");
                }

                var usuario = getResult.Data;
                var emailNormalizado = NormalizarEmail(email);
                
                var existingUser = await GetUserByEmailAsync(emailNormalizado);
                if (existingUser != null && existingUser.Id != id)
                {
                    return OperationResult<Usuario>.Failure("El email ya está siendo utilizado por otro usuario", "EMAIL_EXISTS");
                }

                usuario.Nombre = nombre;
                usuario.Email = emailNormalizado;
                usuario.PhoneNumber = phoneNumber;

                var updateResult = await UpdateAsync(usuario);
                
                if (updateResult.Success)
                {
                    return OperationResult<Usuario>.SuccessResult(usuario);
                }
                else
                {
                    return OperationResult<Usuario>.Failure(updateResult.ErrorMessage, updateResult.ErrorCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al actualizar el perfil del usuario con ID {Id}", id);
                return OperationResult<Usuario>.Failure($"Ocurrió un problema al actualizar el perfil.", "DATABASE_ERROR");
            }
        }
    }
}
