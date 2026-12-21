namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Envío de emails transaccionales de la plataforma (Resend por SMTP).
    /// Cada envío queda auditado en EmailEnviado.
    /// </summary>
    public interface IEmailService
    {
        /// <summary>
        /// Envía el mail de activación de cuenta con el link de un solo uso.
        /// Si el envío falla, el EmailService ya auditó el error y relanza la excepción.
        /// </summary>
        Task EnviarActivacionCuentaAsync(string emailDestino, string nombre, string urlActivacion,
            int horasVigencia, string? referencia = null);
    }
}
