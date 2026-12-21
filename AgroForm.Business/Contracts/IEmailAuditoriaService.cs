using AgroForm.Model.Auditoria;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Auditoría de los emails enviados por la plataforma (tabla global EmailEnviado).
    /// </summary>
    public interface IEmailAuditoriaService
    {
        /// <summary>
        /// Registra un intento de envío (Enviado/Error/Omitido). Nunca lanza: un fallo
        /// de auditoría no debe afectar el envío ni la operación que lo disparó.
        /// </summary>
        Task RegistrarAsync(EmailEnviado email, CancellationToken ct = default);

        /// <summary>Lista los mails para el visor, sin el cuerpo HTML. Orden descendente por fecha.</summary>
        Task<IReadOnlyList<EmailEnviadoResumen>> ListarAsync(EmailEnviadoFiltro filtro, CancellationToken ct = default);

        /// <summary>Devuelve un mail completo (incluye CuerpoHtml) para la vista previa.</summary>
        Task<EmailEnviado?> ObtenerAsync(long id, CancellationToken ct = default);
    }
}
