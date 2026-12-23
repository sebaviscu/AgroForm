using AgroForm.Model;

namespace AgroForm.Web.Models
{
    public class VentaGranoVM : EntityBaseWithLicenciaVM
    {
        public DateOnly Fecha { get; set; }
        public int IdCultivo { get; set; }
        public string? CultivoNombre { get; set; }
        public int? IdLote { get; set; }
        public string? LoteNombre { get; set; }
        public decimal Cantidad { get; set; }
        public UnidadVentaGrano Unidad { get; set; } = UnidadVentaGrano.Tonelada;
        public decimal CantidadToneladas { get; set; }
        public decimal PrecioTonelada { get; set; }
        public int IdMoneda { get; set; }
        public bool EsDolar { get; set; }
        public decimal TipoCambio { get; set; }
        public decimal PrecioToneladaARS { get; set; }
        public decimal PrecioToneladaUSD { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
        public string? Comprador { get; set; }
        public string? Observacion { get; set; }
        public bool Anulada { get; set; }
        public DateTime? FechaAnulacion { get; set; }
        public string? MotivoAnulacion { get; set; }
        public string? MonedaCodigo { get; set; }
    }

    public class AnularVentaGranoRequest
    {
        public int Id { get; set; }
        public string? Motivo { get; set; }
    }
}
