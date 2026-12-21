using System.ComponentModel.DataAnnotations;

namespace AgroForm.Web.Models
{
    public class RegistroVM
    {
        [Required(ErrorMessage = "Ingresá tu nombre y apellido.")]
        [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ingresá tu email.")]
        [EmailAddress(ErrorMessage = "Ingresá un email válido.")]
        [StringLength(256, ErrorMessage = "El email no puede superar los 256 caracteres.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ingresá una contraseña.")]
        [StringLength(128, MinimumLength = 8, ErrorMessage = "La contraseña debe tener entre 8 y 128 caracteres.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirmá tu contraseña.")]
        [Compare(nameof(Password), ErrorMessage = "Las contraseñas no coinciden.")]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ingresá el nombre del campo o empresa.")]
        [StringLength(200, ErrorMessage = "El nombre del campo o empresa no puede superar los 200 caracteres.")]
        public string RazonSocial { get; set; } = string.Empty;

        [StringLength(50, ErrorMessage = "El teléfono no puede superar los 50 caracteres.")]
        public string? Telefono { get; set; }

        [Range(typeof(bool), "true", "true", ErrorMessage = "Tenés que aceptar los términos y la política de privacidad.")]
        public bool AceptaTerminos { get; set; }
    }
}
