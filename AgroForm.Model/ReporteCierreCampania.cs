using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AgroForm.Model
{
    public class ReporteCierreCampania : EntityBaseWithLicencia, IEntityBaseWithCampania
    {
        public int IdCampania { get; set; }
        public Campania Campania { get; set; } = null!;

        // Datos generales
        public string NombreCampania { get; set; } = string.Empty;
        public DateTime FechaInicio { get; set; }
        public DateTime FechaFin { get; set; }
        public DateTime FechaCreacion { get; set; }

        // Resumen global
        public decimal SuperficieTotalHa { get; set; }
        public decimal ToneladasProducidas { get; set; }
        public decimal CostoTotalArs => AnalisisSueloArs+CostoSiembrasArs+CostoRiegosArs+CostoPulverizacionesArs+
                                       CostoCosechasArs+CostoMonitoreosArs+CostoFertilizantesArs+CostoOtrasLaboresArs+
                                       CostoAcopiosArs;
        public decimal CostoTotalUsd => AnalisisSueloUsd+CostoSiembrasUsd+CostoRiegosUsd+CostoPulverizacionesUsd+
                                       CostoCosechasUsd+CostoMonitoreosUsd+CostoFertilizantesUsd+CostoOtrasLaboresUsd+
                                       CostoAcopiosUsd;
        
        public decimal CostoPorHaArs { get; set; }
        public decimal CostoPorToneladaArs { get; set; }

        public decimal CostoPorHaUsd { get; set; }
        public decimal CostoPorToneladaUsd { get; set; }

        public decimal RendimientoPromedioHa { get; set; }

        // Margen y rentabilidad (snapshot con los PrecioGrano de la campaña)
        public decimal? MargenBrutoARS { get; set; }
        public decimal? MargenBrutoUSD { get; set; }
        public decimal? RentabilidadProyectada { get; set; }
        public bool PrecioConfigurado { get; set; }
        public bool MargenDisponible { get; set; }
        public string? MensajeMargen { get; set; }

        // Ingresos reales por ventas de grano de la campaña (sin anuladas)
        public decimal ToneladasVendidas { get; set; }
        public int CantidadVentas { get; set; }
        public decimal? IngresoRealARS { get; set; }
        public decimal? IngresoRealUSD { get; set; }
        public decimal? MargenRealARS { get; set; }
        public decimal? MargenRealUSD { get; set; }
        public decimal? RentabilidadReal { get; set; }


        // Cantidad de labores por tipo
        public decimal AnalisisSueloArs { get; set; }
        public decimal AnalisisSueloUsd { get; set; }

        public decimal CostoSiembrasArs { get; set; }
        public decimal CostoSiembrasUsd { get; set; }

        public decimal CostoRiegosArs { get; set; }
        public decimal CostoRiegosUsd { get; set; }

        public decimal CostoPulverizacionesArs { get; set; }
        public decimal CostoPulverizacionesUsd { get; set; }

        public decimal CostoCosechasArs { get; set; }
        public decimal CostoCosechasUsd { get; set; }

        public decimal CostoMonitoreosArs { get; set; }
        public decimal CostoMonitoreosUsd { get; set; }

        public decimal CostoFertilizantesArs { get; set; }
        public decimal CostoFertilizantesUsd { get; set; }

        public decimal CostoOtrasLaboresArs { get; set; }
        public decimal CostoOtrasLaboresUsd { get; set; }

        public decimal CostoAcopiosArs { get; set; }
        public decimal CostoAcopiosUsd { get; set; }

        // Gastos

        public decimal GastosTotalesArs { get; set; }
        public decimal GastosTotalesUsd { get; set; }
        public string GastosPorCategoriaJson { get; set; } = string.Empty;

        // Datos climáticos
        public decimal LluviaAcumuladaTotal { get; set; }
        public string LluviasPorMesJson { get; set; } = string.Empty; // JSON con { "Mes": "Enero", "Lluvia": 150.5 }
        public string EventosExtremosJson { get; set; } = string.Empty; // JSON con eventos climáticos

        // Datos detallados (JSON para evitar tablas excesivas)
        public string ResumenPorCultivoJson { get; set; } = string.Empty;
        public string ResumenPorCampoJson { get; set; } = string.Empty;
        public string ResumenPorLoteJson { get; set; } = string.Empty;
        public string ResumenAcopioJson { get; set; } = string.Empty;

    }

    // Modelos para los datos JSON
    public class ResumenCultivo
    {
        public string NombreCultivo { get; set; } = string.Empty;
        public decimal SuperficieHa { get; set; }
        public decimal ToneladasProducidas { get; set; }
        public decimal CostoTotalArs { get; set; }
        public decimal CostoTotalUsd { get; set; }
        public decimal RendimientoHa { get; set; }
        public Dictionary<string, decimal> CostosPorTipo { get; set; } = new();
        public Dictionary<string, int> LaboresPorTipo { get; set; } = new();
    }

    public class ResumenCampo
    {
        public int IdCampo { get; set; }
        public string NombreCampo { get; set; } = string.Empty;
        public decimal SuperficieHa { get; set; }
        public decimal ToneladasProducidas { get; set; }
        public decimal CostoTotalArs { get; set; }
        public decimal CostoTotalUsd { get; set; }
        public List<ResumenLote> Lotes { get; set; } = new();
    }

    public class ResumenLote
    {
        public string NombreLote { get; set; } = string.Empty;
        public string? Cultivo { get; set; }
        public string? Epoca { get; set; }
        public int? IdCicloCultivo { get; set; }
        public decimal SuperficieHa { get; set; }
        public decimal ToneladasProducidas { get; set; }
        public decimal CostoTotalArs { get; set; }
        public decimal CostoTotalUsd { get; set; }
        public decimal RendimientoHa { get; set; }
    }

    public class ResumenGasto
    {
        public string Categoria { get; set; } = string.Empty;
        public decimal CostoArs { get; set; }
        public decimal CostoUsd { get; set; }
    }

    public class ResumenClima
    {
        public int IdCampo { get; set; }
        public string Mes { get; set; } = string.Empty;
        public decimal Lluvia { get; set; }
    }

    public class ResumenEventoExtremo
    {
        public int IdCampo { get; set; }
        public DateTime Fecha { get; set; }
        public string Tipo { get; set; } = string.Empty;
    }

    public class ResumenAcopio
    {
        public string TipoAcopio { get; set; } = string.Empty;
        public string Codigo { get; set; } = string.Empty;
        public string Cultivo { get; set; } = string.Empty;
        public string Lote { get; set; } = string.Empty;
        public string Campo { get; set; } = string.Empty;
        public string? Epoca { get; set; }
        public DateTime Fecha { get; set; }
        public DateTime? FechaIngreso { get; set; }
        public decimal? CantidadActualTn { get; set; }
        public decimal? CapacidadTotalTn { get; set; }
        public decimal? HumedadGrano { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string Ubicacion { get; set; } = string.Empty;
        public string? Observacion { get; set; } = string.Empty;
        public decimal CostoARS { get; set; }
        public decimal CostoUSD { get; set; }

        // Silo Bolsa
        public decimal? Longitud { get; set; }
        public decimal? Diametro { get; set; }
        public DateTime? FechaEmbolsado { get; set; }

        // Silo
        public string? TipoSilo { get; set; }
        public bool? Aireacion { get; set; }
        public decimal? TemperaturaGrano { get; set; }

        // Planta Externa
        public string? Empresa { get; set; }
        public string? NumeroContrato { get; set; }
        public decimal? TarifaAlmacenaje { get; set; }
    }
}
