using System;
using System.Collections.Generic;

namespace AgroForm.Model
{
    /// <summary>
    /// Importación asincrónica de mapas de rinde/cosecha por campaña.
    /// </summary>
    public class ImportacionMapa : EntityBaseWithLicencia
    {
        public int IdCampania { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string Formato { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public string? MensajeError { get; set; }
        public int IdUsuario { get; set; }
        public int FilasProcesadas { get; set; }
        public ICollection<MapaLoteResumen> Resumenes { get; set; } = new List<MapaLoteResumen>();
    }

    public class MapaLoteResumen : EntityBaseWithLicencia
    {
        public int IdImportacionMapa { get; set; }
        public int IdLote { get; set; }
        public decimal? RendimientoPorHa { get; set; }
        public decimal? Superficie { get; set; }
        public string? Cultivo { get; set; }
        public DateOnly? Fecha { get; set; }
        public string? Observacion { get; set; }
        public ImportacionMapa? ImportacionMapa { get; set; }
    }
}
