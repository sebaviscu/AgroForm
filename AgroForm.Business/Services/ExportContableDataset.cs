namespace AgroForm.Business.Services
{
    /// <summary>
    /// Dataset único de la exportación contable. Todas las salidas (CSV, XLSX y
    /// PDF) se renderizan desde esta misma foto de datos para que los totales
    /// queden conciliados entre formatos.
    /// </summary>
    internal sealed class ExportContableDataset
    {
        public const string Titulo = "Exportación contable - RindeCampo";

        public int IdCampania { get; init; }
        public int? IdCampo { get; init; }
        public int? IdLote { get; init; }
        public string CampaniaNombre { get; init; } = string.Empty;
        public string? CampoNombre { get; init; }
        public string? LoteNombre { get; init; }
        public DateTime Generado { get; init; }
        public string Slug { get; init; } = "campania";

        /// <summary>
        /// Gastos y compras son de campaña completa (no tienen campo/lote en el
        /// modelo). Labores y ventas sí se acotan cuando hay filtro de campo/lote.
        /// </summary>
        public bool FiltradoPorCampoOLote => IdCampo.HasValue || IdLote.HasValue;

        public List<ExportContableGastoFila> Gastos { get; init; } = new();
        public List<ExportContableCompraFila> Compras { get; init; } = new();
        public List<ExportContableVentaFila> Ventas { get; init; } = new();
        public List<ExportContableLaborFila> Labores { get; init; } = new();
        public ExportContableTotales Totales { get; init; } = new();
        public ExportContableResultados Resultados { get; init; } = new();
        public List<ExportContableCultivoTotales> TotalesPorCultivo { get; init; } = new();
    }

    internal sealed class ExportContableGastoFila
    {
        public string Tipo { get; init; } = string.Empty;
        public DateOnly Fecha { get; init; }
        public string? Observacion { get; init; }
        public string Moneda { get; init; } = string.Empty;
        public decimal? Costo { get; init; }
        public decimal? CostoARS { get; init; }
        public decimal? CostoUSD { get; init; }
    }

    internal sealed class ExportContableCompraFila
    {
        public DateOnly Fecha { get; init; }
        public string? Proveedor { get; init; }
        public string? NumeroComprobante { get; init; }
        public string? NumeroRemito { get; init; }
        public DateOnly? FechaRemito { get; init; }
        public string? Producto { get; init; }
        public string? RegistroSENASA { get; init; }
        public string? PrincipioActivo { get; init; }
        public int? CarenciaDias { get; init; }
        public int? PeriodoReingresoHoras { get; init; }
        public decimal? Cantidad { get; init; }
        public decimal? PrecioUnitario { get; init; }
        public decimal? Subtotal { get; init; }
        public decimal TotalARS { get; init; }
        public decimal TotalUSD { get; init; }
        public string Moneda { get; init; } = string.Empty;
        public int? IdGasto { get; init; }
    }

    internal sealed class ExportContableVentaFila
    {
        public DateOnly Fecha { get; init; }
        public string? Cultivo { get; init; }
        public string? Lote { get; init; }
        public string? Campo { get; init; }
        public decimal Cantidad { get; init; }
        public string Unidad { get; init; } = string.Empty;
        public decimal CantidadToneladas { get; init; }
        public decimal PrecioTonelada { get; init; }
        public string Moneda { get; init; } = string.Empty;
        public decimal PrecioToneladaARS { get; init; }
        public decimal PrecioToneladaUSD { get; init; }
        public decimal TipoCambio { get; init; }
        public decimal TotalARS { get; init; }
        public decimal TotalUSD { get; init; }
        public string? Comprador { get; init; }
        public string? Observacion { get; init; }
    }

    internal sealed class ExportContableLaborFila
    {
        public string Tipo { get; init; } = string.Empty;
        public DateTime Fecha { get; init; }
        public string? Cultivo { get; init; }
        public string Lote { get; init; } = string.Empty;
        public string Campo { get; init; } = string.Empty;
        public string Moneda { get; init; } = string.Empty;
        public decimal? Costo { get; init; }
        public decimal? CostoARS { get; init; }
        public decimal? CostoUSD { get; init; }
        public string? Observacion { get; init; }
    }

    internal sealed class ExportContableTotales
    {
        public decimal LaboresARS { get; init; }
        public decimal LaboresUSD { get; init; }
        public decimal GastosARS { get; init; }
        public decimal GastosUSD { get; init; }
        public decimal ComprasARS { get; init; }
        public decimal ComprasUSD { get; init; }
        public decimal CostosARS { get; init; }
        public decimal CostosUSD { get; init; }
        public decimal IngresosARS { get; init; }
        public decimal IngresosUSD { get; init; }
        public decimal MargenRealARS { get; init; }
        public decimal MargenRealUSD { get; init; }
    }

    internal sealed class ExportContableResultados
    {
        public int CantidadVentas { get; init; }
        public decimal ToneladasVendidas { get; init; }
    }

    internal sealed class ExportContableCultivoTotales
    {
        public string Cultivo { get; init; } = string.Empty;
        public decimal LaboresARS { get; set; }
        public decimal LaboresUSD { get; set; }
        public decimal GastosARS { get; set; }
        public decimal GastosUSD { get; set; }
        public decimal IngresosARS { get; set; }
        public decimal IngresosUSD { get; set; }
        public decimal MargenARS => IngresosARS - LaboresARS - GastosARS;
        public decimal MargenUSD => IngresosUSD - LaboresUSD - GastosUSD;
    }
}
