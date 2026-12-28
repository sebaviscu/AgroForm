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

            if (!PermisosRol.EsRolDefinido(entity.Rol))
            {
                return OperationResult<Usuario>.Failure(
                    "El rol seleccionado no es válido.",
                    "VALIDATION_ERROR");
            }

            if (!_userContext.IsSuperAdmin && (entity.Rol == Roles.SuperAdmin || entity.SuperAdmin))
            {
                return OperationResult<Usuario>.Failure(
                    "No tiene permisos para crear un SuperAdmin.",
                    "FORBIDDEN");
            }

            var validacionCliente = await ValidarYNormalizarClienteAsesorAsync(entity);
            if (!validacionCliente.Success)
            {
                return OperationResult<Usuario>.Failure(validacionCliente.ErrorMessage, validacionCliente.ErrorCode);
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
            if (entityList == null)
                return OperationResult<List<Usuario>>.Failure("La lista de usuarios es obligatoria.", "VALIDATION_ERROR");
            if (entityList.Count == 0)
                return OperationResult<List<Usuario>>.Failure("La lista de usuarios no puede estar vacía.", "VALIDATION_ERROR");
            if (entityList.Any(e => e == null))
                return OperationResult<List<Usuario>>.Failure("La lista de usuarios contiene elementos nulos.", "VALIDATION_ERROR");

            foreach (var entity in entityList)
            {
                if (string.IsNullOrWhiteSpace(entity.PasswordHash))
                {
                    return OperationResult<List<Usuario>>.Failure(
                        "La contraseña es obligatoria para crear un usuario.",
                        "VALIDATION_ERROR");
                }

                if (!PermisosRol.EsRolDefinido(entity.Rol))
                {
                    return OperationResult<List<Usuario>>.Failure(
                        "El rol seleccionado no es válido.",
                        "VALIDATION_ERROR");
                }

                if (!_userContext.IsSuperAdmin && (entity.Rol == Roles.SuperAdmin || entity.SuperAdmin))
                {
                    return OperationResult<List<Usuario>>.Failure(
                        "No tiene permisos para crear un SuperAdmin.",
                        "FORBIDDEN");
                }

                var validacionCliente = await ValidarYNormalizarClienteAsesorAsync(entity);
                if (!validacionCliente.Success)
                {
                    return OperationResult<List<Usuario>>.Failure(
                        validacionCliente.ErrorMessage, validacionCliente.ErrorCode);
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
            if (!PermisosRol.EsRolDefinido(entity.Rol))
            {
                return OperationResult<Usuario>.Failure(
                    "El rol seleccionado no es válido.",
                    "VALIDATION_ERROR");
            }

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

            // La invalidación de sesión sólo aplica a campos que afectan la
            // autorización/validez de la cookie (rol, activo, email y cliente
            // asignado). IdLicencia y EmailConfirmed son [NonUpdatable] y
            // UpdateAsync no los copia; sus cambios pasan por flujos dedicados.
            Usuario? existente = null;
            var lecturaPreviaFallida = false;
            try
            {
                existente = await _repository.Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == entity.Id);
            }
            catch (Exception ex)
            {
                // La lectura previa es sólo para decidir la invalidación; el
                // resultado de la operación lo reporta base.UpdateAsync. Si la
                // lectura falla, se invalida conservadoramente ante un update exitoso.
                lecturaPreviaFallida = true;
                _logger.LogWarning(ex, "No se pudo leer el estado previo del usuario {Id}", entity.Id);
            }

            int? clienteDeseado = null;
            if (PermisosRol.EsSoloLectura(entity.Rol))
            {
                if (entity.IdClienteAsesor.HasValue)
                {
                    var validacionCliente = await ValidarClienteAsesorActivoAsync(entity.IdClienteAsesor.Value);
                    if (!validacionCliente.Success)
                    {
                        return OperationResult<Usuario>.Failure(
                            validacionCliente.ErrorMessage, validacionCliente.ErrorCode);
                    }
                    clienteDeseado = entity.IdClienteAsesor.Value;
                }
                else
                {
                    // Sin cliente en el payload se conserva el existente (o null,
                    // que opera fail-closed en el alcance). El alta/cambio se hace
                    // con AsignarClienteAsesorAsync.
                    clienteDeseado = existente?.IdClienteAsesor;
                }
            }
            else
            {
                // Administrador/Operador/Contador/SuperAdmin no se acotan por cliente.
                entity.IdClienteAsesor = null;
                clienteDeseado = null;
            }

            var cambiaAutorizacion = existente != null
                && (existente.Rol != entity.Rol
                    || existente.Activo != entity.Activo
                    || !string.Equals(existente.Email, entity.Email, StringComparison.OrdinalIgnoreCase)
                    || existente.IdClienteAsesor != clienteDeseado);

            var result = await base.UpdateAsync(entity);
            if (result.Success && result.Data != null && result.Data.IdClienteAsesor != clienteDeseado)
            {
                try
                {
                    result.Data.IdClienteAsesor = clienteDeseado;
                    await _unitOfWork.SaveAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al actualizar el cliente asignado del usuario {Id}", entity.Id);
                    return OperationResult<Usuario>.Failure(
                        "No se pudo actualizar el usuario.", "DATABASE_ERROR");
                }
            }

            if (result.Success && (cambiaAutorizacion || lecturaPreviaFallida))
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

            if (entityList.Any(u => u != null && !PermisosRol.EsRolDefinido(u.Rol)))
            {
                return OperationResult<List<Usuario>>.Failure(
                    "El rol seleccionado no es válido.",
                    "VALIDATION_ERROR");
            }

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
            {
                var validacionCliente = await ValidarYNormalizarClienteAsesorAsync(entidad);
                if (!validacionCliente.Success)
                {
                    return OperationResult<List<Usuario>>.Failure(
                        validacionCliente.ErrorMessage, validacionCliente.ErrorCode);
                }

                entidad.Email = NormalizarEmail(entidad.Email);
            }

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
            var clientesDeseados = new Dictionary<int, int?>();
            var lecturaPreviaFallida = false;
            try
            {
                var ids = entityList.Where(u => u != null).Select(u => u.Id).Distinct().ToList();
                if (ids.Count > 0)
                {
                    var existentes = await _repository.Query()
                        .AsNoTracking()
                        .Where(u => ids.Contains(u.Id))
                        .Select(u => new { u.Id, u.Rol, u.Activo, u.Email, u.IdClienteAsesor })
                        .ToListAsync();

                    foreach (var entidad in entityList.Where(u => u != null))
                    {
                        var existente = existentes.FirstOrDefault(e => e.Id == entidad.Id);
                        int? clienteDeseado = null;
                        if (PermisosRol.EsSoloLectura(entidad.Rol))
                        {
                            // Sin cliente en el payload se conserva el existente;
                            // el cambio explícito se valida en ValidarYNormalizar.
                            clienteDeseado = entidad.IdClienteAsesor ?? existente?.IdClienteAsesor;
                        }
                        clientesDeseados[entidad.Id] = clienteDeseado;

                        if (existente != null
                            && (existente.Rol != entidad.Rol
                                || existente.Activo != entidad.Activo
                                || !string.Equals(
                                    existente.Email,
                                    NormalizarEmail(entidad.Email),
                                    StringComparison.OrdinalIgnoreCase)
                                || existente.IdClienteAsesor != clienteDeseado))
                        {
                            cambianAutorizacion.Add(entidad.Id);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                lecturaPreviaFallida = true;
                _logger.LogWarning(ex, "No se pudo leer el estado previo de los usuarios a actualizar");
            }

            var result = await base.UpdateRangeAsync(entityList);
            if (result.Success && result.Data != null && clientesDeseados.Count > 0)
            {
                var cambioCliente = false;
                foreach (var original in result.Data)
                {
                    if (clientesDeseados.TryGetValue(original.Id, out var deseado)
                        && original.IdClienteAsesor != deseado)
                    {
                        original.IdClienteAsesor = deseado;
                        cambioCliente = true;
                    }
                }

                if (cambioCliente)
                {
                    try
                    {
                        var guardados = await _unitOfWork.SaveAsync();
                        if (guardados <= 0)
                        {
                            return OperationResult<List<Usuario>>.Failure(
                                "No se pudo actualizar el cliente asignado de los usuarios.",
                                "SAVE_FAILED");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al actualizar el cliente asignado en lote de usuarios");
                        return OperationResult<List<Usuario>>.Failure(
                            "No se pudo actualizar el usuario.", "DATABASE_ERROR");
                    }
                }
            }

            if (result.Success)
            {
                if (lecturaPreviaFallida)
                {
                    foreach (var entidad in entidades)
                        _sesionInvalidacion?.InvalidarUsuario(entidad.Id);
                }
                else
                {
                    foreach (var id in cambianAutorizacion)
                        _sesionInvalidacion?.InvalidarUsuario(id);
                }
            }

            return result;
        }

        public static string NormalizarEmail(string? email)
            => (email ?? string.Empty).Trim().ToLowerInvariant();

        private async Task<OperationResult> ValidarYNormalizarClienteAsesorAsync(Usuario entity)
        {
            if (!PermisosRol.EsSoloLectura(entity.Rol))
            {
                // Roles no acotados (incluido SuperAdmin): se ignora cualquier
                // cliente que venga del payload para no quedar acotados.
                entity.IdClienteAsesor = null;
                return OperationResult.SuccessResult();
            }

            if (!entity.IdClienteAsesor.HasValue)
            {
                // Se permite null: el alcance de lectura falla cerrado y el
                // administrador debe asignar un cliente activo desde la UI.
                return OperationResult.SuccessResult();
            }

            return await ValidarClienteAsesorActivoAsync(entity.IdClienteAsesor.Value);
        }

        private async Task<OperationResult> ValidarClienteAsesorActivoAsync(int idClienteAsesor)
        {
            if (idClienteAsesor <= 0)
            {
                return OperationResult.Failure(
                    "El cliente asignado no es válido.", "VALIDATION_ERROR");
            }

            var cliente = await _unitOfWork.Repository<ClienteAsesor>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == idClienteAsesor);

            if (cliente == null)
            {
                return OperationResult.Failure(
                    "El cliente asignado no existe o no pertenece a su licencia.", "NOT_FOUND");
            }

            if (!cliente.Activo)
            {
                return OperationResult.Failure(
                    "El cliente asignado no está activo.", "VALIDATION_ERROR");
            }

            return OperationResult.SuccessResult();
        }

        public async Task<OperationResult<Usuario>> AsignarClienteAsesorAsync(
            int idUsuario,
            int? idClienteAsesor)
        {
            if (idUsuario <= 0)
            {
                return OperationResult<Usuario>.Failure(
                    "El usuario es inválido.", "VALIDATION_ERROR");
            }

            if (!PermisosRol.PuedeAdministrar(_userContext.User?.IdRol))
            {
                return OperationResult<Usuario>.Failure(
                    AlcanceClienteAsesor.MensajeSinPermisoEscritura, "FORBIDDEN");
            }

            if (!idClienteAsesor.HasValue)
            {
                return OperationResult<Usuario>.Failure(
                    "Debe seleccionar un cliente activo.", "VALIDATION_ERROR");
            }

            try
            {
                var usuario = await _repository.Query()
                    .FirstOrDefaultAsync(u => u.Id == idUsuario);
                if (usuario == null)
                {
                    return OperationResult<Usuario>.Failure(
                        "No se encontró el usuario.", "NOT_FOUND");
                }

                if (!PermisosRol.EsSoloLectura(usuario.Rol))
                {
                    return OperationResult<Usuario>.Failure(
                        "Solo los usuarios Productor o Lectura pueden tener un cliente asignado.",
                        "VALIDATION_ERROR");
                }

                var validacionCliente = await ValidarClienteAsesorActivoAsync(idClienteAsesor.Value);
                if (!validacionCliente.Success)
                {
                    return OperationResult<Usuario>.Failure(
                        validacionCliente.ErrorMessage, validacionCliente.ErrorCode);
                }

                if (usuario.IdClienteAsesor == idClienteAsesor.Value)
                    return OperationResult<Usuario>.SuccessResult(usuario);

                usuario.IdClienteAsesor = idClienteAsesor.Value;
                await _unitOfWork.SaveAsync();
                _sesionInvalidacion?.InvalidarUsuario(idUsuario);

                return OperationResult<Usuario>.SuccessResult(usuario);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al asignar el cliente {IdCliente} al usuario {IdUsuario}",
                    idClienteAsesor, idUsuario);
                return OperationResult<Usuario>.Failure(
                    "No se pudo asignar el cliente al usuario.", "DATABASE_ERROR");
            }
        }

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
