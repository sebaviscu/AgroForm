namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Información del plan de la licencia activa y uso actual de sus recursos.
    /// Los límites corresponden al Plan Gratuito "Campo Único" y sólo se aplican
    /// cuando <see cref="EsPlanGratuito"/> es true; las licencias pagas o creadas
    /// por administración no tienen estos topes.
    /// </summary>
    public class PlanLicenciaDto
    {
        public bool EsPlanGratuito { get; set; }
        public string? PlanCodigo { get; set; }
        public string? PlanNombre { get; set; }
        public decimal PrecioMensual { get; set; }
        public int PeriodicidadMeses { get; set; } = 1;
        public bool PermiteMarcaAsesor { get; set; }
        public bool PermiteSatelite { get; set; }
        public bool PermiteIA { get; set; }
        public bool PermiteWhatsApp { get; set; }
        // null = sin límite; 0 = sin cupo.
        public int? CupoWhatsAppMes { get; set; }
        public int? CupoIAMes { get; set; }
        public int MaxCampos { get; set; }
        public int MaxLotes { get; set; }
        public decimal MaxHectareas { get; set; }
        public int MaxUsuarios { get; set; }
        public int MaxCampanias { get; set; }
        public int MaxPdfPorCampania { get; set; }
        public int CamposActuales { get; set; }
        public int LotesActuales { get; set; }
        public decimal HectareasActuales { get; set; }
        public int UsuariosActuales { get; set; }
        public int CampaniasActuales { get; set; }
    }
}
