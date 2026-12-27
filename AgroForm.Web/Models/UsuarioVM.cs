using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Models
{
    public class UsuarioVM : EntityBaseWithLicenciaVM
    {
        public string Nombre { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; } = string.Empty;
        public Roles Rol { get; set; }
        public bool Activo { get; set; } = true;
        public bool EmailConfirmed { get; set; } = false;
        public string? Password { get; set; }
        public int? IdClienteAsesor { get; set; }
    }

    public class AsignarClienteAsesorRequest
    {
        public int IdUsuario { get; set; }
        public int? IdClienteAsesor { get; set; }
    }
}
