using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AgroForm.Business.Contracts;
using AgroForm.Business.Services;

namespace AgroForm.Business.Externos.IA
{
    public class ItemCatalogoIA
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    public class CatalogosIA
    {
        public int? IdCampaniaActiva { get; set; }
        public List<ItemCatalogoIA> Lotes { get; set; } = new();
        public List<ItemCatalogoIA> Cultivos { get; set; } = new();
        public List<ItemCatalogoIA> ProductosAgroquimicos { get; set; } = new();
        public List<ItemCatalogoIA> Nutrientes { get; set; } = new();
        public List<ItemCatalogoIA> TiposFertilizante { get; set; } = new();
        public List<ItemCatalogoIA> MetodosAplicacion { get; set; } = new();
        public List<ItemCatalogoIA> MetodosSiembra { get; set; } = new();
        public List<ItemCatalogoIA> Unidades { get; set; } = new();
        public List<ItemCatalogoIA> Depositos { get; set; } = new();
        public List<ItemCatalogoIA> ProductosStock { get; set; } = new();
    }

    public class ExtraccionLaborRequest
    {
        public string? Texto { get; set; }
        public byte[]? Imagen { get; set; }
        public string? ImagenContentType { get; set; }
        public DateTime FechaReferencia { get; set; }
        public CatalogosIA Catalogos { get; set; } = new();
    }

    public class ResultadoExtraccionIA
    {
        public BorradorCapturaDto Borrador { get; set; } = new();
        public long TokensEntrada { get; set; }
        public long TokensSalida { get; set; }
        public decimal CostoEstimadoUsd { get; set; }
        public string Proveedor { get; set; } = "Reglas";
    }

    public class ResultadoTranscripcion
    {
        public string Texto { get; set; } = string.Empty;
        public long TokensEntrada { get; set; }
        public long TokensSalida { get; set; }
        public decimal CostoEstimadoUsd { get; set; }
    }

    /// <summary>Abstracción de transcripción de audio (proveedor real o fake).</summary>
    public interface ITranscriptorAudio
    {
        Task<OperationResult<ResultadoTranscripcion>> TranscribirAsync(
            byte[] audio,
            string contentType,
            CancellationToken cancellationToken = default);
    }

    /// <summary>Variante auto-registrada por convención (ServiceExtensions).</summary>
    public interface ITranscripcionAudioService : ITranscriptorAudio
    {
    }

    /// <summary>Abstracción de extracción estructurada de labor/gasto.</summary>
    public interface IExtractorLaborIA
    {
        Task<OperationResult<ResultadoExtraccionIA>> ExtraerAsync(
            ExtraccionLaborRequest request,
            CancellationToken cancellationToken = default);
    }

    /// <summary>Variante auto-registrada por convención (ServiceExtensions).</summary>
    public interface IExtraccionLaborIAService : IExtractorLaborIA
    {
    }
}
