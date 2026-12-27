namespace AgroForm.Business.Contracts
{
    public class CrearEnlacePortalRequest
    {
        public int IdCampania { get; set; }
        public int? IdCampo { get; set; }
        public int? DiasVigencia { get; set; }
    }

    public class RevocarEnlacePortalRequest
    {
        public int Id { get; set; }
    }

    public class CrearEnlacePortalDto
    {
        public int Id { get; set; }
        public string Url { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public DateTime FechaExpiracion { get; set; }
        public int DiasVigencia { get; set; }
    }

    public class EnlacePortalItemDto
    {
        public int Id { get; set; }
        public int IdCampania { get; set; }
        public string? NombreCampania { get; set; }
        public int? IdCampo { get; set; }
        public string? NombreCampo { get; set; }
        public DateTime FechaCreacion { get; set; }
        public DateTime FechaExpiracion { get; set; }
        public int DiasVigencia { get; set; }
        public bool Revocado { get; set; }
        public DateTime? FechaRevocacion { get; set; }
        public DateTime? UltimoAcceso { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string? CreadoPor { get; set; }
    }

    public class PortalPublicoDto
    {
        public string Token { get; set; } = string.Empty;
        public string NombreCampania { get; set; } = string.Empty;
        public string? NombreCampo { get; set; }
        public DateTime FechaInicio { get; set; }
        public DateTime? FechaFin { get; set; }
        public string EstadoCampania { get; set; } = string.Empty;
        public DateTime FechaExpiracion { get; set; }
        public bool EsPortalAutenticado { get; set; }
        public MarcaAsesorPublicaDto Marca { get; set; } = new();

        public decimal SuperficieTotalHa { get; set; }
        public int CantidadLotes { get; set; }
        public int CantidadCampos { get; set; }
        public decimal ToneladasProducidas { get; set; }
        public decimal RendimientoPromedioHa { get; set; }
        public decimal CostoLaboresARS { get; set; }
        public decimal CostoLaboresUSD { get; set; }
        public decimal GastosTotalesARS { get; set; }
        public decimal GastosTotalesUSD { get; set; }
        public bool GastosDisponibles { get; set; }
        public decimal CostoTotalARS { get; set; }
        public decimal CostoTotalUSD { get; set; }

        public List<PortalLoteDto> Lotes { get; set; } = new();
        public List<PortalLaborDto> Labores { get; set; } = new();
        public PortalComprasResumenDto Compras { get; set; } = new();
        public PortalVentasResumenDto Ventas { get; set; } = new();
        public List<PortalConsumoDto> Consumos { get; set; } = new();
        public PortalCierreDto Cierre { get; set; } = new();
    }

    public class PortalProductorCampaniaDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public DateTime FechaInicio { get; set; }
        public DateTime? FechaFin { get; set; }
        public int CantidadCampos { get; set; }
        public int CantidadLotes { get; set; }
    }

    public class PortalLoteDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Campo { get; set; } = string.Empty;
        public decimal? SuperficieHa { get; set; }
        public string? Cultivo { get; set; }
    }

    public class PortalLaborDto
    {
        public DateTime Fecha { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string Lote { get; set; } = string.Empty;
        public decimal? CostoARS { get; set; }
        public decimal? CostoUSD { get; set; }
    }

    public class PortalComprasResumenDto
    {
        public int Cantidad { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
    }

    public class PortalVentaDto
    {
        public DateOnly Fecha { get; set; }
        public string Cultivo { get; set; } = string.Empty;
        public string? Lote { get; set; }
        public decimal CantidadToneladas { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
    }

    public class PortalVentasResumenDto
    {
        public int Cantidad { get; set; }
        public decimal ToneladasVendidas { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
        public List<PortalVentaDto> Detalle { get; set; } = new();
    }

    public class PortalConsumoDto
    {
        public string Producto { get; set; } = string.Empty;
        public decimal Cantidad { get; set; }
        public string Unidad { get; set; } = string.Empty;
        public decimal CostoTotal { get; set; }
        public string Moneda { get; set; } = string.Empty;
    }

    public class PortalCierreDto
    {
        public bool TieneReporte { get; set; }
        public DateTime? FechaCierre { get; set; }
        public decimal? CostoTotalARS { get; set; }
        public decimal? CostoTotalUSD { get; set; }
        public decimal? IngresoRealARS { get; set; }
        public decimal? IngresoRealUSD { get; set; }
        public decimal? MargenBrutoARS { get; set; }
        public decimal? MargenBrutoUSD { get; set; }
        public decimal? MargenRealARS { get; set; }
        public decimal? MargenRealUSD { get; set; }
        public decimal? RentabilidadReal { get; set; }
        public bool PdfDisponible { get; set; }
    }
}
