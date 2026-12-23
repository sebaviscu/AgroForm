namespace AgroForm.Business.Contracts
{
    public class VentaGranoResumenDto
    {
        public int IdCampania { get; set; }
        public string NombreCampania { get; set; } = string.Empty;
        public int CantidadVentas { get; set; }
        public decimal ToneladasVendidas { get; set; }
        public decimal IngresoTotalARS { get; set; }
        public decimal IngresoTotalUSD { get; set; }
        public List<VentaGranoResumenCultivoDto> PorCultivo { get; set; } = new();
        public List<VentaGranoResumenLoteDto> PorLote { get; set; } = new();
    }

    public class VentaGranoResumenCultivoDto
    {
        public int IdCultivo { get; set; }
        public string Cultivo { get; set; } = string.Empty;
        public decimal Toneladas { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
        public decimal PrecioPromedioARS { get; set; }
        public decimal PrecioPromedioUSD { get; set; }
        public int CantidadVentas { get; set; }
    }

    public class VentaGranoResumenLoteDto
    {
        public int? IdLote { get; set; }
        public string Lote { get; set; } = string.Empty;
        public decimal Toneladas { get; set; }
        public decimal TotalARS { get; set; }
        public decimal TotalUSD { get; set; }
        public int CantidadVentas { get; set; }
    }
}
