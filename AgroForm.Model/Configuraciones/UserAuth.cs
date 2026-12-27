using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Model.Configuracion
{
    public class UserAuth
    {
        public int IdUsuario { get; set; }
        public int? IdLicencia { get; set; }
        public int? IdCampaña { get; set; }
        // Cliente de la cartera del asesor al que se acota un usuario
        // Productor/Lectura. Sale del claim emitido en el login, nunca del request.
        public int? IdClienteAsesor { get; set; }
        public Monedas Moneda { get; set; }
        public int? IdMonedaReferencia { get; set; }
        // Null = rol ausente o inválido en los claims. No se debe interpretar
        // como Roles.Administrador (el valor 0 del enum).
        public Roles? IdRol { get; set; }
        public string UserName { get; set; } = string.Empty;
        public bool Result { get; set; }
    }
}
