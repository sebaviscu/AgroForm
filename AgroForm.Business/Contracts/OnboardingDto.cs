namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Estado del onboarding guiado (campo → lote → campaña → primera labor →
    /// cierre de campaña) junto con el plan y uso actual de la licencia.
    /// </summary>
    public class OnboardingDto
    {
        public bool EsPlanGratuito { get; set; }
        public bool TieneCampo { get; set; }
        public bool TieneLote { get; set; }
        public bool TieneCampania { get; set; }
        public bool TieneLabor { get; set; }
        public bool TieneCierreCampania { get; set; }
        public int PasosCompletados { get; set; }
        public int TotalPasos { get; set; } = 5;
        public int Porcentaje { get; set; }
        public bool Completado { get; set; }
        public int MaxCampos { get; set; }
        public int MaxLotes { get; set; }
        public decimal MaxHectareas { get; set; }
        public int MaxUsuarios { get; set; }
        public int MaxPdfPorCampania { get; set; }
        public int CamposActuales { get; set; }
        public int LotesActuales { get; set; }
        public decimal HectareasActuales { get; set; }
        public int UsuariosActuales { get; set; }
    }
}
