using AgroForm.Model;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Web.Models
{
    public class RegistroClimaVM : EntityBaseWithLicenciaVM
    {
        public DateTime Fecha { get; set; }
        public decimal Milimetros { get; set; } = 0m;
        public TipoClima TipoClima { get; set; }
        public string? Observaciones { get; set; }
        public int IdCampo { get; set; }
        public CampoVM? Campo { get; set; }
        public OrigenRegistroClima Origen { get; set; } = OrigenRegistroClima.Manual;
        public string? Fuente { get; set; }
        public string? ClaveExterna { get; set; }
        public bool Confirmado { get; set; }

        public bool EsLluvia => TipoClima == TipoClima.Lluvia;
        public bool EsAutomatico => Origen == OrigenRegistroClima.Automatico;
        public string OrigenString => EsAutomatico ? "Automático" : "Manual";
        public string TipoClimaString => TipoClima.ToString();
    }
}
