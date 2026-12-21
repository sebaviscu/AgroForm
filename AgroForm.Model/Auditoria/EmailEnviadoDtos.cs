namespace AgroForm.Model.Auditoria
{
    /// <summary>
    /// Filtros del visor de mails enviados.
    /// <see cref="Hasta"/> es inclusivo: se compara contra el inicio del día siguiente.
    /// </summary>
    public sealed class EmailEnviadoFiltro
    {
        public DateTime? Desde { get; set; }
        public DateTime? Hasta { get; set; }
        public string? Tipo { get; set; }
        public string? Estado { get; set; }

        /// <summary>Busca en destinatarios, asunto y referencia.</summary>
        public string? Texto { get; set; }

        /// <summary>Tope duro de filas para que una consulta amplia no traiga la tabla entera.</summary>
        public int Tope { get; set; } = 2000;
    }

    /// <summary>Fila del visor: no incluye CuerpoHtml para que la grilla sea liviana.</summary>
    public sealed class EmailEnviadoResumen
    {
        public long Id { get; set; }
        public DateTime Fecha { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string Destinatarios { get; set; } = string.Empty;
        public string Asunto { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public string? Error { get; set; }
        public string? Emisor { get; set; }
        public string? Referencia { get; set; }
    }
}
