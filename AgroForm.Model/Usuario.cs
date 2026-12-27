using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AgroForm.Model.Configuracion;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Model
{
    public class Usuario : OptionalTenantEntity
    {
        public string Nombre { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; } = string.Empty;
        public Roles Rol { get; set; }
        public bool Activo { get; set; } = true;

        // La confirmación de email solo la cambia el flujo de activación (o un alta
        // administrativa); no debe sobrescribirse desde un DTO en Update.
        [NonUpdatable]
        public bool EmailConfirmed { get; set; } = false;

        [NonUpdatable]
        public bool SuperAdmin { get; set; } = false;

        [NonUpdatable]
        public string PasswordHash { get; set; } = string.Empty;
        [NonUpdatable]
        public byte[] PasswordSalt { get; set; } = Array.Empty<byte>();
        
        public int? IdMonedaReferencia { get; set; }

        // Cliente de la cartera del asesor al que se acota un usuario
        // Productor/Lectura. La asignación la valida UsuarioService contra la
        // licencia activa; no debe copiarse desde un DTO genérico.
        [NonUpdatable]
        public int? IdClienteAsesor { get; set; }
    }
}
