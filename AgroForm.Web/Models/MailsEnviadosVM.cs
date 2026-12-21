using AgroForm.Model.Auditoria;

namespace AgroForm.Web.Models
{
    public sealed class MailsEnviadosVM
    {
        public EmailEnviadoFiltro Filtro { get; set; } = new();
        public IReadOnlyList<EmailEnviadoResumen> Mails { get; set; } = Array.Empty<EmailEnviadoResumen>();
        public IReadOnlyList<string> Tipos { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> Estados { get; set; } = Array.Empty<string>();
        public string? Error { get; set; }
        public int Total => Mails.Count;
        public int Enviados => Mails.Count(m => m.Estado == EstadoEmailEnviado.Enviado);
        public int ConError => Mails.Count(m => m.Estado == EstadoEmailEnviado.Error);
        public int Omitidos => Mails.Count(m => m.Estado == EstadoEmailEnviado.Omitido);
    }
}
