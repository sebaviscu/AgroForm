namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Fila de una importación de campos/lotes. Se usa tanto en la vista previa
    /// (Estado: Valida/Omitida/Error) como en el resultado de la confirmación
    /// (Estado: Creada/Omitida/Error).
    /// </summary>
    public class ImportacionFilaDto
    {
        public int NumeroFila { get; set; }
        public string? CampoNombre { get; set; }
        public string? LoteNombre { get; set; }
        public decimal? SuperficieHectareas { get; set; }
        public double? Latitud { get; set; }
        public double? Longitud { get; set; }
        public string? Ubicacion { get; set; }
        public bool TienePoligono { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string? Mensaje { get; set; }
        public int? CampoId { get; set; }
        public int? LoteId { get; set; }
    }

    /// <summary>
    /// Proyección del uso de campos, lotes y superficie si se confirmara la
    /// importación. Se calcula sobre las filas válidas de la vista previa y el
    /// uso actual de la licencia, sin persistir ni bloquear la vista previa.
    /// Un límite nulo significa que el plan no tiene tope configurado para ese
    /// recurso (en <c>PlanLicenciaDto</c>, 0 representa ausencia de límite).
    /// </summary>
    public class UsoProyectadoImportacionDto
    {
        public int CamposActuales { get; set; }
        public int CamposNuevos { get; set; }
        public int CamposProyectados { get; set; }
        public int? MaxCampos { get; set; }

        public int LotesActuales { get; set; }
        public int LotesNuevos { get; set; }
        public int LotesProyectados { get; set; }
        public int? MaxLotes { get; set; }

        public decimal HectareasActuales { get; set; }
        public decimal HectareasNuevas { get; set; }
        public decimal HectareasProyectadas { get; set; }
        public decimal? MaxHectareas { get; set; }

        public bool EsPlanGratuito { get; set; }
        public string? PlanNombre { get; set; }
    }

    public class ImportacionPreviewDto
    {
        public string Formato { get; set; } = string.Empty;
        public int TotalFilas { get; set; }
        public int FilasValidas { get; set; }
        public int FilasOmitidas { get; set; }
        public int FilasConError { get; set; }
        public List<ImportacionFilaDto> Filas { get; set; } = new();

        /// <summary>
        /// True si la proyección supera algún límite del plan activo. No bloquea
        /// la vista previa: la confirmación sigue validando fila por fila.
        /// </summary>
        public bool ExcedeLimites { get; set; }
        public string? AdvertenciaPlan { get; set; }
        public string? PlanCodigo { get; set; }
        public UsoProyectadoImportacionDto UsoProyectado { get; set; } = new();
    }

    public class ImportacionResumenDto
    {
        public string Formato { get; set; } = string.Empty;
        public int TotalFilas { get; set; }
        public int CamposCreados { get; set; }
        public int LotesCreados { get; set; }
        public int Omitidos { get; set; }
        public int Errores { get; set; }
        public List<ImportacionFilaDto> Filas { get; set; } = new();
    }
}
