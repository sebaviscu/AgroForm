namespace AgroForm.Web.Models
{
    public class ImportacionVM
    {
        public int MaxBytes { get; set; }
        public int MaxFilas { get; set; }
        public string TamanoMaximoTexto { get; set; } = string.Empty;
        public string AcceptArchivo { get; set; } = string.Empty;
    }
}
