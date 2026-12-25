namespace AgroForm.Model
{
    /// <summary>
    /// Registro de idempotencia para las operaciones que la PWA sincroniza
    /// desde el campo. La clave es única dentro de cada licencia.
    /// </summary>
    public class OperacionIdempotente : EntityBaseWithLicencia
    {
        public string ClaveIdempotencia { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty;
        public int? IdResultado { get; set; }
        public DateTime Fecha { get; set; }
    }

    public static class TiposOperacionIdempotente
    {
        public const string Labor = "Labor";
        public const string Gasto = "Gasto";
        public const string LaborActualizar = "LaborActualizar";
        public const string GastoActualizar = "GastoActualizar";
        public const string LaborEliminar = "LaborEliminar";
        public const string GastoEliminar = "GastoEliminar";

        public static readonly IReadOnlyList<string> Todos = new[]
        {
            Labor,
            Gasto,
            LaborActualizar,
            GastoActualizar,
            LaborEliminar,
            GastoEliminar
        };

        public static bool EsValido(string? tipo)
            => !string.IsNullOrWhiteSpace(tipo) && Todos.Contains(tipo, StringComparer.Ordinal);
    }
}
