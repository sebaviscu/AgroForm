namespace AgroForm.Model
{
    public enum UnidadVentaGrano
    {
        Tonelada = 1,
        Kilogramo = 2
    }

    /// <summary>
    /// Venta/ingreso real de granos de una campaña. Guarda la cantidad en la
    /// unidad elegida, la cantidad normalizada a toneladas y el precio/importe
    /// en la moneda original y convertido a ARS/USD con la cotización del momento.
    /// </summary>
    public class VentaGrano : EntityBaseWithLicencia, IEntityBaseWithCampania, IEntityBaseWithMoneda
    {
        public DateOnly Fecha { get; set; }
        public int IdCampania { get; set; }
        public Campania? Campania { get; set; }
        public int IdCultivo { get; set; }
        public Cultivo? Cultivo { get; set; }
        public int? IdLote { get; set; }
        public Lote? Lote { get; set; }
        public decimal Cantidad { get; set; }
        public UnidadVentaGrano Unidad { get; set; } = UnidadVentaGrano.Tonelada;
        public decimal CantidadToneladas { get; set; }
        public decimal PrecioTonelada { get; set; }
        public decimal TipoCambio { get; set; } = 1m;
        public decimal PrecioToneladaARS { get; set; }
        public decimal PrecioToneladaUSD { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
        public int IdMoneda { get; set; }
        public Moneda? Moneda { get; set; }
        public string? Comprador { get; set; }
        public string? Observacion { get; set; }
        public bool Anulada { get; set; }
        public DateTime? FechaAnulacion { get; set; }
        public string? MotivoAnulacion { get; set; }
    }

    /// <summary>
    /// Cotización de referencia de mercado obtenida de granos.ar y cacheada
    /// localmente. Es global (no pertenece a una licencia).
    /// </summary>
    public class PrecioMercadoGrano : EntityBase, Tenancy.IGlobalEntity
    {
        public DateOnly Fecha { get; set; }
        public string Cultivo { get; set; } = string.Empty;
        public string Plaza { get; set; } = "Rosario";
        public decimal? PrecioARS { get; set; }
        public decimal? PrecioUSD { get; set; }
        public decimal? VariacionPct { get; set; }
        public decimal? TipoCambio { get; set; }
        public string Fuente { get; set; } = "granos.ar";
        public string? FuentePrecios { get; set; }
        public DateTime FetchedAt { get; set; }
        public string? PayloadJson { get; set; }
    }
}
