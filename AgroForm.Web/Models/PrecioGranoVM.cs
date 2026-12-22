namespace AgroForm.Web.Models
{
    public class PrecioGranoVM : EntityBaseWithLicenciaVM
    {
        public int IdCultivo { get; set; }
        public string? CultivoNombre { get; set; }
        public string? CampaniaNombre { get; set; }

        public decimal PrecioTonelada { get; set; }
        public decimal PrecioToneladaARS { get; set; }
        public decimal PrecioToneladaUSD { get; set; }
        public DateOnly FechaVigencia { get; set; }

        public int IdMoneda { get; set; }
        public bool EsDolar { get; set; }
        public string MonedaCodigo => EsDolar ? "USD" : "ARS";
    }
}
