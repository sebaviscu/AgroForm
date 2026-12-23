using AgroForm.Model.Tenancy;

namespace AgroForm.Model.Auditoria
{
    /// <summary>
    /// Auditoría de un email enviado por la plataforma (tabla EmailEnviado).
    /// Guarda el HTML tal cual se envió, los destinatarios, el asunto, el tipo,
    /// el estado (Enviado/Error/Omitido) y el contexto (emisor, referencia).
    /// Es una entidad global de plataforma: no pertenece a una licencia ni lleva RLS.
    /// </summary>
    public class EmailEnviado : IGlobalEntity
    {
        public long Id { get; set; }

        /// <summary>Hora Argentina (TimeHelper.GetArgentinaTime) del envío o intento.</summary>
        public DateTime Fecha { get; set; }

        /// <summary>Tipo de email (ver <see cref="TipoEmail"/>).</summary>
        public string Tipo { get; set; } = string.Empty;

        /// <summary>Direcciones destino separadas por ';'.</summary>
        public string Destinatarios { get; set; } = string.Empty;

        public string Asunto { get; set; } = string.Empty;

        /// <summary>El email tal cual se envió (HTML).</summary>
        public string CuerpoHtml { get; set; } = string.Empty;

        /// <summary>Enviado | Error | Omitido (ver <see cref="EstadoEmailEnviado"/>).</summary>
        public string Estado { get; set; } = EstadoEmailEnviado.Enviado;

        /// <summary>Mensaje de error cuando el envío falló (Estado = Error).</summary>
        public string? Error { get; set; }

        /// <summary>Marca/nombre comercial con el que salió el email.</summary>
        public string? Emisor { get; set; }

        /// <summary>Referencia libre del envío (licencia/usuario/solicitud).</summary>
        public string? Referencia { get; set; }
    }

    /// <summary>Tipos de email de la plataforma que se auditan en EmailEnviado.Tipo.</summary>
    public static class TipoEmail
    {
        public const string ActivacionCuenta = "ActivacionCuenta";
        public const string AvisoSuscripcion = "AvisoSuscripcion";

        public static IReadOnlyList<string> Todos { get; } = new[]
        {
            ActivacionCuenta,
            AvisoSuscripcion
        };

        public static string Etiqueta(string? tipo) => tipo switch
        {
            ActivacionCuenta => "Activación de cuenta",
            AvisoSuscripcion => "Aviso de suscripción",
            _ => tipo ?? "Sin tipo"
        };
    }

    /// <summary>Estados posibles de un email auditado.</summary>
    public static class EstadoEmailEnviado
    {
        public const string Enviado = "Enviado";
        public const string Error = "Error";

        /// <summary>No se envió (por ejemplo, Email:OmitirEnvios activo en dev/tests).</summary>
        public const string Omitido = "Omitido";
    }
}
