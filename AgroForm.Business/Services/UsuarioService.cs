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
        private readonly ISesionInvalidacionService? _sesionInvalidacion;

        public UsuarioService(
            IUnitOfWork unitOfWork,
            ILogger<ServiceBase<Usuario>> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor,
            IPlanLicenciaService planLicenciaService,
            ISesionInvalidacionService? sesionInvalidacion = null)
            : base(unitOfWork, logger, userContext)
        {
            _passwordHasher = new PasswordHasher<Usuario>();
            _tenantAccessor = tenantAccessor;
            _planLicenciaService = planLicenciaService;
            _sesionInvalidacion = sesionInvalidacion;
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

            // La invalidación de sesión sólo aplica a campos mutables que
            // afectan la autorización/validez de la cookie (rol, activo, email).
            // IdLicencia y EmailConfirmed son [NonUpdatable] y UpdateAsync no
            // los copia; sus cambios pasan por flujos dedicados.
            var cambiaAutorizacion = false;
            try
            {
                var existente = await _repository.Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == entity.Id);
                if (existente != null)
                {
                    cambiaAutorizacion = existente.Rol != entity.Rol
                        || existente.Activo != entity.Activo
                        || !string.Equals(existente.Email, entity.Email, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                // La lectura previa es sólo para decidir la invalidación; el
                // resultado de la operación lo reporta base.UpdateAsync.
                _logger.LogWarning(ex, "No se pudo leer el estado previo del usuario {Id}", entity.Id);
            }

            var result = await base.UpdateAsync(entity);
            if (result.Success && cambiaAutorizacion)
                _sesionInvalidacion?.InvalidarUsuario(entity.Id);

            return result;
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            var result = await base.DeleteAsync(id);
            if (result.Success)
                _sesionInvalidacion?.InvalidarUsuario(id);
            return result;
        }

        public override async Task<OperationResult> DeleteRangeAsync(List<int> ids)
        {
            var result = await base.DeleteRangeAsync(ids);
            if (result.Success && ids != null)
            {
                foreach (var id in ids.Distinct())
                    _sesionInvalidacion?.InvalidarUsuario(id);
            }
            return result;
        }

        public override async Task<OperationResult<List<Usuario>>> UpdateRangeAsync(List<Usuario> entityList)
        {
            if (entityList == null)
                return await base.UpdateRangeAsync(entityList);

            // UpdateAsync bloquea la escalada a SuperAdmin para usuarios de
            // licencia; el rango debe aplicar la misma regla antes de copiar
            // propiedades mutables.
            if (!_userContext.IsSuperAdmin
                && entityList.Any(u => u != null && (u.Rol == Roles.SuperAdmin || u.SuperAdmin)))
            {
                return OperationResult<List<Usuario>>.Failure(
                    "No tiene permisos para asignar el rol SuperAdmin.",
                    "FORBIDDEN");
            }

            // Paridad con UpdateAsync: normalizar el email antes de comparar y
            // de persistir, y rechazar duplicados dentro del rango o contra la base.
            var entidades = entityList.Where(u => u != null).ToList();
            foreach (var entidad in entidades)
                entidad.Email = NormalizarEmail(entidad.Email);

            var emailsNoVacios = entidades
                .Select(u => u.Email)
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .ToList();
            if (emailsNoVacios.Count != emailsNoVacios.Distinct(StringComparer.OrdinalIgnoreCase).Count())
            {
                return OperationResult<List<Usuario>>.Failure("El email ingresado ya existe");
            }

            foreach (var entidad in entidades.Where(u => !string.IsNullOrWhiteSpace(u.Email)))
            {
                var existenteConEmail = await GetUserByEmailAsync(entidad.Email);
                if (existenteConEmail != null && existenteConEmail.Id != entidad.Id)
                {
                    return OperationResult<List<Usuario>>.Failure("El email ingresado ya existe");
                }
            }

            var cambianAutorizacion = new HashSet<int>();
            try
            {
                var ids = entityList.Where(u => u != null).Select(u => u.Id).Distinct().ToList();
                if (ids.Count > 0)
                {
                    var existentes = await _repository.Query()
                        .AsNoTracking()
                        .Where(u => ids.Contains(u.Id))
                        .Select(u => new { u.Id, u.Rol, u.Activo, u.Email })
                        .ToListAsync();

                    foreach (var entidad in entityList.Where(u => u != null))
                    {
                        var existente = existentes.FirstOrDefault(e => e.Id == entidad.Id);
                        if (existente != null
                            && (existente.Rol != entidad.Rol
                                || existente.Activo != entidad.Activo
                                || !string.Equals(
                                    existente.Email,
                                    NormalizarEmail(entidad.Email),
                                    StringComparison.OrdinalIgnoreCase)))
                        {
                            cambianAutorizacion.Add(entidad.Id);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo leer el estado previo de los usuarios a actualizar");
            }

            var result = await base.UpdateRangeAsync(entityList);
            if (result.Success)
            {
                foreach (var id in cambianAutorizacion)
                    _sesionInvalidacion?.InvalidarUsuario(id);
            }

            return result;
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
