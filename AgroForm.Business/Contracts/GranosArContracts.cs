using AgroForm.Business.Services;

namespace AgroForm.Business.Contracts
{
    public class GranosArPizarraDto
    {
        public DateOnly? Fecha { get; set; }
        public decimal? TipoCambioBnaDivisas { get; set; }
        public string? FuentePrecios { get; set; }
        public string Fuente { get; set; } = "granos.ar";
        public string Atribucion { get; set; } = string.Empty;
        public DateTime? FetchedAt { get; set; }
        public bool Desactualizado { get; set; }
        public string? MensajeError { get; set; }
        public Dictionary<string, GranosArGranoDto> Granos { get; set; } = new();
    }

    public class GranosArGranoDto
    {
        public decimal? ArsTn { get; set; }
        public decimal? UsdTn { get; set; }
        public decimal? VariacionPct { get; set; }
    }

    public class GranosArHistoricoDto
    {
        public DateOnly Fecha { get; set; }
        public Dictionary<string, decimal?> PreciosArsTn { get; set; } = new();
    }

    public class PrecioMercadoHistoricoDto
    {
        public string? Cultivo { get; set; }
        public int Dias { get; set; }
        public string Fuente { get; set; } = "granos.ar";
        public string Atribucion { get; set; } = string.Empty;
        public DateTime? FetchedAt { get; set; }
        public bool Desactualizado { get; set; }
        public string? MensajeError { get; set; }
        public List<GranosArHistoricoDto> Serie { get; set; } = new();
    }

    public class GranosArDolarDto
    {
        public decimal? OficialVenta { get; set; }
        public decimal? OficialCompra { get; set; }
        public decimal? BlueVenta { get; set; }
        public decimal? BnaDivisasMayorista { get; set; }
        public decimal? BrechaPct { get; set; }
        public string Fuente { get; set; } = "granos.ar";
        public string Atribucion { get; set; } = string.Empty;
        public DateTime? FetchedAt { get; set; }
        public bool Desactualizado { get; set; }
        public string? MensajeError { get; set; }
    }

    public class GranosArFasTeoricoDto
    {
        public DateOnly? Fecha { get; set; }
        public string? Fuente { get; set; }
        public Dictionary<string, GranosArFasGranoDto> Granos { get; set; } = new();
        public string Atribucion { get; set; } = string.Empty;
        public DateTime? FetchedAt { get; set; }
        public bool Desactualizado { get; set; }
        public string? MensajeError { get; set; }
    }

    public class GranosArFasGranoDto
    {
        public decimal? FobUsd { get; set; }
        public decimal? FasArs { get; set; }
        public string? FobVar { get; set; }
        public string? FasVar { get; set; }
    }

    public class PrecioMercadoGranoItemDto
    {
        public string Cultivo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public decimal? PrecioArsTn { get; set; }
        public decimal? PrecioUsdTn { get; set; }
        public decimal? VariacionPct { get; set; }
    }

    public interface IGranosArClient
    {
        Task<OperationResult<GranosArPizarraDto>> ObtenerPizarraAsync(CancellationToken cancellationToken = default);
        Task<OperationResult<List<GranosArHistoricoDto>>> ObtenerHistoricoAsync(int dias = 30, CancellationToken cancellationToken = default);
        Task<OperationResult<GranosArDolarDto>> ObtenerDolarAsync(CancellationToken cancellationToken = default);
        Task<OperationResult<GranosArFasTeoricoDto>> ObtenerFasTeoricoAsync(CancellationToken cancellationToken = default);
    }
}
