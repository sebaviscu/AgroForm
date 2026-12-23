using AgroForm.Model.Configuracion;

namespace AgroForm.Model
{
    /// <summary>
    /// Enlace público de solo lectura a un campo/campaña. El token plano se
    /// muestra solo al crearlo; en base se guarda únicamente su hash SHA-256.
    /// </summary>
    public class EnlacePortalPublico : EntityBaseWithLicencia, IEntityBaseWithCampania
    {
        [NonUpdatable]
        public int IdCampania { get; set; }
        public Campania? Campania { get; set; }
        [NonUpdatable]
        public int? IdCampo { get; set; }
        public Campo? Campo { get; set; }
        [NonUpdatable]
        public string TokenHash { get; set; } = string.Empty;
        [NonUpdatable]
        public DateTime FechaCreacion { get; set; }
        [NonUpdatable]
        public DateTime FechaExpiracion { get; set; }
        [NonUpdatable]
        public int DiasVigencia { get; set; } = 30;
        public bool Revocado { get; set; }
        public DateTime? FechaRevocacion { get; set; }
        public DateTime? UltimoAcceso { get; set; }
    }
}
