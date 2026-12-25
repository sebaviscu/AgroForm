using System;
using System.Collections.Generic;
using System.Linq;

namespace AgroForm.Model
{
    /// <summary>
    /// Foto opcional asociada a una operación de campo (labor o gasto).
    /// Es una entidad estricta de licencia y admite una única foto por
    /// operación (índice único por IdLicencia, TipoEntidad e IdEntidad).
    /// </summary>
    public class AdjuntoOperacion : EntityBaseWithLicencia
    {
        public string TipoEntidad { get; set; } = string.Empty;
        public int IdEntidad { get; set; }
        public string NombreArchivo { get; set; } = string.Empty;
        public string ContentType { get; set; } = string.Empty;
        public int TamanoBytes { get; set; }
        public byte[] Contenido { get; set; } = Array.Empty<byte>();
    }

    public static class TiposAdjuntoOperacion
    {
        public const string Siembra = "siembra";
        public const string Pulverizacion = "pulverizacion";
        public const string Fertilizacion = "fertilizacion";
        public const string Cosecha = "cosecha";
        public const string Gasto = "gasto";

        public static readonly IReadOnlyList<string> Todos = new[]
        {
            Siembra,
            Pulverizacion,
            Fertilizacion,
            Cosecha,
            Gasto
        };

        public static bool EsValido(string? tipo)
            => !string.IsNullOrWhiteSpace(tipo) && Todos.Contains(tipo, StringComparer.Ordinal);

        /// <summary>
        /// Traduce el tipo de labor al tipo de entidad usado por los adjuntos.
        /// Las labores sin foto adjunta devuelven null.
        /// </summary>
        public static string? DesdeTipoActividad(EnumClass.TipoActividadEnum tipoActividad)
            => tipoActividad switch
            {
                EnumClass.TipoActividadEnum.Siembra => Siembra,
                EnumClass.TipoActividadEnum.Pulverizacion => Pulverizacion,
                EnumClass.TipoActividadEnum.Fertilizado => Fertilizacion,
                EnumClass.TipoActividadEnum.Cosecha => Cosecha,
                _ => null
            };
    }
}
