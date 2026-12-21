using AgroForm.Model.Configuracion;

namespace AgroForm.Model
{
    /// <summary>
    /// Token de un solo uso asociado a un usuario (activación de cuenta, y a futuro
    /// recuperación de contraseña). Pertenece estrictamente a la licencia del usuario,
    /// por lo que aplica RLS. En base se guarda solo el hash SHA-256 del token.
    /// </summary>
    public class TokenUsuario : EntityBaseWithLicencia
    {
        [NonUpdatable]
        public int IdUsuario { get; set; }

        [NonUpdatable]
        public string Tipo { get; set; } = string.Empty;

        [NonUpdatable]
        public string TokenHash { get; set; } = string.Empty;

        [NonUpdatable]
        public DateTime FechaCreacion { get; set; }

        [NonUpdatable]
        public DateTime FechaExpiracion { get; set; }

        public DateTime? FechaUso { get; set; }

        public Usuario? Usuario { get; set; }
    }

    public static class TipoTokenUsuario
    {
        public const string ActivacionCuenta = "ActivacionCuenta";
    }
}
