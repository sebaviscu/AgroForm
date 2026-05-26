using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Business.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AgroForm.Business.Services
{
    public class UsuarioService : ServiceBase<Usuario>, IUsuarioService
    {
        private readonly PasswordHasher<Usuario> _passwordHasher;

        public UsuarioService(IUnitOfWork unitOfWork, ILogger<ServiceBase<Usuario>> logger, IUserContext userContext)
            : base(unitOfWork, logger, userContext)
        {
            _passwordHasher = new PasswordHasher<Usuario>();
        }

        public override async Task<OperationResult<Usuario>> CreateAsync(Usuario entity)
        {
            var validaEmail = await  base.GetQuery().SingleOrDefaultAsync(x => x.Email == entity.Email);

            if (validaEmail != null)
            {
                return OperationResult<Usuario>.Failure("El email ingresado, ya existe");
            }

            return await base.CreateAsync(entity);
        }

        public async Task<Usuario?> GetUserByEmailAsync(string email)
        {
            return await base.GetQueryWithoutFilters().SingleOrDefaultAsync(x => x.Email == email);
        }

        public async Task<bool> ValidateUserAsync(string email, string password)
        {
            var user = await GetUserByEmailAsync(email);
            if (user == null)
                return false;

            return await VerifyPasswordHash(password, user);
        }

        public async Task<bool> VerifyPasswordHash(string password, Usuario user)
        {
            // Intentar con el nuevo PasswordHasher (PBKDF2)
            var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
            if (result == PasswordVerificationResult.Success)
                return true;

            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = _passwordHasher.HashPassword(user, password);
                await _repository.UpdateAsync(user);
                await _unitOfWork.SaveAsync();
                return true;
            }

            // Fallback: verificar con HMACSHA512 antiguo para compatibilidad
            if (user.PasswordSalt != null && user.PasswordSalt.Length > 0)
            {
                using var hmac = new System.Security.Cryptography.HMACSHA512(user.PasswordSalt);
                var computedHash = hmac.ComputeHash(System.Text.Encoding.UTF8.GetBytes(password));
                var oldHashMatch = Convert.ToBase64String(computedHash) == user.PasswordHash;

                if (oldHashMatch)
                {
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
            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
                throw new ArgumentException("La contraseña debe tener al menos 8 caracteres.", nameof(password));

            var hasher = new PasswordHasher<Usuario>();
            return hasher.HashPassword(null!, password);
        }

        public async Task<OperationResult<Usuario>> UpdateUserProfileAsync(int id, string nombre, string email, string phoneNumber)
        {
            try
            {
                var getResult = await GetByIdAsync(id);
                if (!getResult.Success)
                {
                    return OperationResult<Usuario>.Failure("Usuario no encontrado", "NOT_FOUND");
                }

                var usuario = getResult.Data;
                
                var existingUser = await GetUserByEmailAsync(email);
                if (existingUser != null && existingUser.Id != id)
                {
                    return OperationResult<Usuario>.Failure("El email ya está siendo utilizado por otro usuario", "EMAIL_EXISTS");
                }

                usuario.Nombre = nombre;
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
                return OperationResult<Usuario>.Failure($"Ocurrió un problema al actualizar el perfil: {ex.Message}", "DATABASE_ERROR");
            }
        }
    }
}
