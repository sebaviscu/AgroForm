using AgroForm.Model;

namespace AgroForm.Web.Models
{
    public class CrearReporteCompartidoRequest
    {
        public int IdCampania { get; set; }
        public int? DiasVigencia { get; set; }
    }

    public class CrearReporteCompartidoVM
    {
        public int Id { get; set; }
        public string Url { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public DateTime FechaExpiracion { get; set; }
        public int DiasVigencia { get; set; }
    }

    public class ReporteCompartidoItemVM
    {
        public int Id { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public bool Revocado { get; set; }
        public string Estado { get; set; } = string.Empty;
    }

    public class RevocarReporteCompartidoRequest
    {
        public int Id { get; set; }
    }

    public class ReporteCompartidoMarcaVM
    {
        public string? NombreComercial { get; set; }
        public string? EmailContacto { get; set; }
        public string? TelefonoContacto { get; set; }
        public string? LogoDataUri { get; set; }
        public string? ColorPrimario { get; set; }
        public string? ColorSecundario { get; set; }
        public string? TextoPie { get; set; }
    }

    public class ReporteCompartidoVerVM
    {
        public string Token { get; set; } = string.Empty;
        public string NombreCampania { get; set; } = string.Empty;
        public DateTime FechaInicio { get; set; }
        public DateTime FechaFin { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public ReporteCompartidoMarcaVM Marca { get; set; } = new();

        public decimal SuperficieTotalHa { get; set; }
        public decimal ToneladasProducidas { get; set; }
        public decimal RendimientoPromedioHa { get; set; }
        public decimal CostoTotalArs { get; set; }
        public decimal CostoTotalUsd { get; set; }
        public decimal CostoPorHaArs { get; set; }
        public decimal CostoPorHaUsd { get; set; }
        public decimal CostoPorToneladaArs { get; set; }
        public decimal CostoPorToneladaUsd { get; set; }
        public decimal? MargenBrutoARS { get; set; }
        public decimal? MargenBrutoUSD { get; set; }
        public decimal? RentabilidadProyectada { get; set; }
        public bool VentasDisponibles { get; set; }
        public decimal ToneladasVendidas { get; set; }
        public int CantidadVentas { get; set; }
        public decimal? IngresoRealARS { get; set; }
        public decimal? IngresoRealUSD { get; set; }
        public decimal? MargenRealARS { get; set; }
        public decimal? MargenRealUSD { get; set; }
        public decimal? RentabilidadReal { get; set; }
        public bool PrecioConfigurado { get; set; }
        public bool MargenDisponible { get; set; }
        public string? MensajeMargen { get; set; }

        public List<ResumenCultivo> Cultivos { get; set; } = new();
        public List<ResumenCampo> Campos { get; set; } = new();
    }
}
