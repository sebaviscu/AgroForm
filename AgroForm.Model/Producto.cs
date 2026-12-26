using AgroForm.Model.Actividades;

namespace AgroForm.Model
{
    /// <summary>
    /// Producto/insumo de stock de una licencia. Puede vincularse opcionalmente
    /// a un catálogo existente (agroquímico/nutriente) para compatibilidad.
    /// </summary>
    public class Producto : EntityBaseWithLicencia
    {
        public string Nombre { get; set; } = string.Empty;
        public TipoProductoStockEnum Tipo { get; set; } = TipoProductoStockEnum.Otro;
        public int? IdUnidadMedida { get; set; }
        public Unidades.UnidadMedida? UnidadMedida { get; set; }
        public int? IdCatalogo { get; set; }
        public Catalogo? Catalogo { get; set; }
        public decimal? StockMinimo { get; set; }
        public decimal? CostoReferencia { get; set; }
        public string? Observacion { get; set; }
        public string? RegistroSENASA { get; set; }
        public string? PrincipioActivo { get; set; }
        public int? CarenciaDias { get; set; }
        public int? PeriodoReingresoHoras { get; set; }
        public bool Activo { get; set; } = true;
    }
}
