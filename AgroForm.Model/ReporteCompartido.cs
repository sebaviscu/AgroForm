using AgroForm.Model.Configuracion;

namespace AgroForm.Model
{
    /// <summary>
    /// Enlace público de solo lectura al cierre de una campaña. El token se
    /// guarda únicamente como hash SHA-256 en hexadecimal y puede expirar o
    /// revocarse. Pertenece a una licencia y a una campaña.
    /// </summary>
    public class ReporteCompartido : EntityBaseWithLicencia, IEntityBaseWithCampania
    {
        [NonUpdatable]
        public int IdCampania { get; set; }
        public Campania? Campania { get; set; }

        [NonUpdatable]
        public string TokenHash { get; set; } = string.Empty;
        [NonUpdatable]
        public DateTime FechaCreacion { get; set; }
        [NonUpdatable]
        public DateTime FechaExpiracion { get; set; }
        [NonUpdatable]
        public int DiasVigencia { get; set; }
        public bool Revocado { get; set; }
        public DateTime? FechaRevocacion { get; set; }
    }
}
