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
            int horasVigencia, string? referencia = null, MarcaEmailDto? marca = null);

        /// <summary>
        /// Envía un aviso transaccional de suscripción (gracia, vencimiento o
        /// suspensión) al administrador de la licencia. Queda auditado en
        /// EmailEnviado como AvisoSuscripcion.
        /// </summary>
        Task EnviarAvisoSuscripcionAsync(string emailDestino, string nombre, string asunto,
            string mensaje, string? referencia = null, MarcaEmailDto? marca = null);
    }
}
