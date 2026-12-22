namespace AgroForm.Model
{
    /// <summary>
    /// Precio de grano por tonelada configurado para una licencia, una campaña
    /// y un cultivo. Guarda el importe ingresado y su conversión a ARS y USD
    /// para que los reportes no dependan de la cotización al momento de leer.
    /// </summary>
    public class PrecioGrano : EntityBaseWithLicencia, IEntityBaseWithCampania
    {
        public decimal PrecioTonelada { get; set; }
        public decimal PrecioToneladaARS { get; set; }
        public decimal PrecioToneladaUSD { get; set; }
        public DateOnly FechaVigencia { get; set; }

        public int IdMoneda { get; set; }
        public Moneda? Moneda { get; set; }

        public int IdCampania { get; set; }
        public Campania? Campania { get; set; }

        public int IdCultivo { get; set; }
        public Cultivo? Cultivo { get; set; }
    }
}
