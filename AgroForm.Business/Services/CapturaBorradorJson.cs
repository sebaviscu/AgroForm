using System.Text.Json;
using System.Text.Json.Serialization;
using AgroForm.Business.Contracts;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Serialización y validación de esquema del borrador JSON persistido en
    /// CapturaEntrante.BorradorJson. Un borrador con tipos inválidos o JSON
    /// corrupto se trata como inválido y nunca se usa para crear operaciones.
    /// </summary>
    public static class CapturaBorradorJson
    {
        private static readonly JsonSerializerOptions Opciones = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            WriteIndented = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static string Serializar(BorradorCapturaDto borrador)
            => JsonSerializer.Serialize(borrador, Opciones);

        public static BorradorCapturaDto? Deserializar(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                var borrador = JsonSerializer.Deserialize<BorradorCapturaDto>(json, Opciones);
                if (borrador == null)
                    return null;

                if (!EsEsquemaValido(borrador))
                    return null;

                return borrador;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// Validación mínima de tipos del esquema: los campos numéricos y las
        /// listas deben ser coherentes y los valores monetarios/cantidades no
        /// pueden ser negativos.
        /// </summary>
        public static bool EsEsquemaValido(BorradorCapturaDto borrador)
        {
            if (borrador == null)
                return false;

            if (borrador.Dosis.HasValue && borrador.Dosis.Value < 0)
                return false;
            if (borrador.Volumen.HasValue && borrador.Volumen.Value < 0)
                return false;
            if (borrador.Cantidad.HasValue && borrador.Cantidad.Value < 0)
                return false;
            if (borrador.Superficie.HasValue && borrador.Superficie.Value < 0)
                return false;
            if (borrador.Densidad.HasValue && borrador.Densidad.Value < 0)
                return false;
            if (borrador.Costo.HasValue && borrador.Costo.Value < 0)
                return false;
            if (borrador.CantidadProductoStock.HasValue && borrador.CantidadProductoStock.Value < 0)
                return false;

            if (borrador.Faltantes != null && borrador.Faltantes.Any(string.IsNullOrWhiteSpace))
                return false;
            if (borrador.Ambiguedades != null && borrador.Ambiguedades.Any(string.IsNullOrWhiteSpace))
                return false;

            return true;
        }
    }
}
