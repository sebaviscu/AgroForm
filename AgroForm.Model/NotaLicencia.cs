namespace AgroForm.Model
{
    /// <summary>
    /// Nota interna de SuperAdmin sobre una licencia (soporte/seguimiento).
    /// </summary>
    public class NotaLicencia : EntityBaseWithLicencia
    {
        public string Contenido { get; set; } = string.Empty;
        public bool Importante { get; set; }
    }
}
