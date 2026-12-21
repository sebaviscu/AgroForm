using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    /// <summary>Datos del formulario público de registro.</summary>
    public sealed class RegistroUsuarioRequest
    {
        public string Nombre { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string RazonSocial { get; set; } = string.Empty;
        public string? Telefono { get; set; }
        public bool AceptaTerminos { get; set; }
    }

    public interface IRegistroService
    {
        /// <summary>
        /// Alta pública: crea licencia gratuita + usuario Administrador sin confirmar +
        /// token de activación y envía el mail. Devuelve EMAIL_ALREADY_EXISTS si el
        /// email ya está registrado (el controller responde igual de genérico).
        /// </summary>
        Task<OperationResult> RegistrarAsync(RegistroUsuarioRequest request);

        /// <summary>Consume el token de activación y marca EmailConfirmed = true.</summary>
        Task<OperationResult> ActivarCuentaAsync(string? token);

        /// <summary>
        /// Reenvía el mail de activación si el usuario existe y está sin confirmar.
        /// Siempre devuelve éxito para no revelar si el email está registrado.
        /// </summary>
        Task<OperationResult> ReenviarActivacionAsync(string? email);
    }
}
