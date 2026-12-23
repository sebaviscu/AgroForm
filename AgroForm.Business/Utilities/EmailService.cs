using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using AgroForm.Business.Contracts;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Utilities
{
    /// <summary>
    /// Envío de emails con Resend por SMTP, replicando el patrón de PointOfSale:
    /// SMTP host smtp.resend.com, usuario "resend", puerto 587 con SSL, timeout de
    /// 30 s por CancellationToken, multipart texto + HTML y auditoría en EmailEnviado.
    /// </summary>
    public class EmailService : IEmailService
    {
        private const string SmtpServer = "smtp.resend.com";
        private const string SmtpUser = "resend";
        private const int SmtpPort = 587;
        private const int SmtpTimeoutSegundos = 30;
        private const string MarcaDefault = "RindeCampo";
        private const string BaseUrlDefault = "https://localhost:7001";

        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;
        private readonly IEmailAuditoriaService _emailAuditoria;

        public EmailService(IConfiguration configuration, ILogger<EmailService> logger,
            IEmailAuditoriaService emailAuditoria)
        {
            _configuration = configuration;
            _logger = logger;
            _emailAuditoria = emailAuditoria;
        }

        public async Task EnviarActivacionCuentaAsync(string emailDestino, string nombre,
            string urlActivacion, int horasVigencia, string? referencia = null)
        {
            var html = ActivacionCuentaBody(nombre, urlActivacion, LogoUrlEmail(), horasVigencia);

            await SendEmailAsync(
                origen: "Activación",
                recipientEmails: new[] { emailDestino },
                subject: "Activá tu cuenta en RindeCampo",
                body: html,
                marca: MarcaConfigurada(),
                auditoriaTipo: TipoEmail.ActivacionCuenta,
                auditoriaReferencia: referencia);
        }

        public async Task EnviarAvisoSuscripcionAsync(string emailDestino, string nombre, string asunto,
            string mensaje, string? referencia = null)
        {
            var html = AvisoSuscripcionBody(nombre, asunto, mensaje, LogoUrlEmail());

            await SendEmailAsync(
                origen: "Suscripción",
                recipientEmails: new[] { emailDestino },
                subject: string.IsNullOrWhiteSpace(asunto) ? "Aviso de tu suscripción en RindeCampo" : asunto.Trim(),
                body: html,
                marca: MarcaConfigurada(),
                auditoriaTipo: TipoEmail.AvisoSuscripcion,
                auditoriaReferencia: referencia);
        }

        public static string AvisoSuscripcionBody(string? nombre, string? asunto, string? mensaje, string logoUrl)
        {
            var saludo = string.IsNullOrWhiteSpace(nombre)
                ? "Hola"
                : $"Hola {WebUtility.HtmlEncode(nombre)}";
            var titulo = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(asunto) ? "Aviso de tu suscripción" : asunto.Trim());
            var cuerpo = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(mensaje) ? string.Empty : mensaje.Trim());

            var contenido = $$"""
                <div style="background-color:#198754;border-radius:10px;padding:24px;text-align:center;color:#ffffff;">
                    <div style="font-size:22px;font-weight:bold;">{{titulo}}</div>
                    <div style="font-size:14px;color:#e8f5ec;margin-top:6px;">RindeCampo</div>
                </div>

                <p style="margin:24px 0 0;">{{saludo}}:</p>
                <p style="margin:12px 0 0;">{{cuerpo}}</p>
                <p style="margin:16px 0 0;font-size:13px;color:#6c757d;">Podés revisar el estado de tu plan desde la aplicación, en Plan y suscripción.</p>
                """;

            return LayoutEmail(contenido, logoUrl);
        }

        private async Task SendEmailAsync(string origen, IEnumerable<string> recipientEmails, string subject,
            string body, string marca, string auditoriaTipo, string? auditoriaReferencia)
        {
            var html = body;

            var destinatarios = recipientEmails
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Select(d => d.Trim())
                .ToList();

            // Envío deshabilitado por configuración (dev/tests): se audita como Omitido
            // sin abrir SMTP, igual que el modo demo de PointOfSale.
            if (OmitirEnvios())
            {
                _logger.LogInformation("Envío de email omitido por configuración (Email:OmitirEnvios).");
                await AuditarAsync(auditoriaTipo, auditoriaReferencia, destinatarios, subject, html,
                    marca, EstadoEmailEnviado.Omitido, "Envío omitido por configuración.");
                return;
            }

            var nombreEmpresa = marca;
            try
            {
                if (destinatarios.Count == 0)
                    throw new InvalidOperationException("El email no tiene destinatarios.");

                var resendKey = _configuration["Email:ResendKey"];
                if (string.IsNullOrWhiteSpace(resendKey))
                    throw new InvalidOperationException("Email:ResendKey no está configurada.");

                var fromAddress = _configuration["Email:FromAddress"];
                if (string.IsNullOrWhiteSpace(fromAddress))
                    throw new InvalidOperationException("Email:FromAddress no está configurada.");

                using var smtpClient = new SmtpClient(SmtpHostConfigurado())
                {
                    Port = SmtpPuertoConfigurado(),
                    Credentials = new NetworkCredential(SmtpUser, resendKey),
                    EnableSsl = SmtpSslConfigurado(),
                    Timeout = SmtpTimeoutSegundos * 1000
                };

                using var mailMessage = new MailMessage
                {
                    From = new MailAddress(fromAddress.Trim(), $"{nombreEmpresa} {origen}"),
                    Subject = subject,
                    SubjectEncoding = Encoding.UTF8,
                    BodyEncoding = Encoding.UTF8,
                    Body = HtmlToPlainText(html),
                    IsBodyHtml = false
                };

                using var vistaHtml = AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, "text/html");
                mailMessage.AlternateViews.Add(vistaHtml);

                var replyTo = _configuration["Email:ReplyTo"];
                if (!string.IsNullOrWhiteSpace(replyTo))
                    mailMessage.ReplyToList.Add(replyTo.Trim());

                var listUnsubscribe = _configuration["Email:ListUnsubscribe"];
                if (!string.IsNullOrWhiteSpace(listUnsubscribe))
                    mailMessage.Headers.Add("List-Unsubscribe",
                        $"<mailto:{listUnsubscribe.Trim()}?subject=Unsubscribe>");

                // Header recomendado por Resend: identifica el envío y evita agrupaciones raras.
                mailMessage.Headers.Add("X-Entity-Ref-ID", Guid.NewGuid().ToString());

                foreach (var destinatario in destinatarios)
                    mailMessage.To.Add(destinatario);

                // SendMailAsync ignora SmtpClient.Timeout (esa propiedad aplica al Send
                // sincrónico): el tope real se aplica con el CancellationToken.
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(SmtpTimeoutSegundos));
                await smtpClient.SendMailAsync(mailMessage, cts.Token);

                await AuditarAsync(auditoriaTipo, auditoriaReferencia, destinatarios, subject, html,
                    nombreEmpresa, EstadoEmailEnviado.Enviado, null);
            }
            catch (Exception ex)
            {
                await AuditarAsync(auditoriaTipo, auditoriaReferencia, destinatarios, subject, html,
                    nombreEmpresa, EstadoEmailEnviado.Error, ex.Message);
                throw new Exception($"Error al enviar el correo: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Registra el intento en EmailEnviado. Nunca lanza: un fallo de auditoría no
        /// debe afectar el envío ni la respuesta al cliente.
        /// </summary>
        private async Task AuditarAsync(string tipo, string? referencia, IEnumerable<string> destinatarios,
            string asunto, string cuerpoHtml, string? emisor, string estado, string? error)
        {
            try
            {
                await _emailAuditoria.RegistrarAsync(new EmailEnviado
                {
                    Fecha = TimeHelper.GetArgentinaTime(),
                    Tipo = tipo,
                    Destinatarios = string.Join("; ", destinatarios),
                    Asunto = asunto,
                    CuerpoHtml = cuerpoHtml,
                    Estado = estado,
                    Error = error,
                    Emisor = emisor,
                    Referencia = referencia
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo registrar la auditoría del email '{Tipo}'.", tipo);
            }
        }

        private bool OmitirEnvios()
            => bool.TryParse(_configuration["Email:OmitirEnvios"], out var omitir) && omitir;

        internal string SmtpHostConfigurado()
        {
            var host = _configuration["Email:SmtpHost"];
            return string.IsNullOrWhiteSpace(host) ? SmtpServer : host.Trim();
        }

        internal int SmtpPuertoConfigurado()
        {
            var configurado = _configuration["Email:SmtpPort"];
            return int.TryParse(configurado, out var puerto) && puerto > 0 && puerto <= 65535
                ? puerto
                : SmtpPort;
        }

        internal bool SmtpSslConfigurado()
        {
            var configurado = _configuration["Email:SmtpEnableSsl"];
            return !bool.TryParse(configurado, out var ssl) || ssl;
        }

        private string MarcaConfigurada()
        {
            var fromName = _configuration["Email:FromName"];
            return string.IsNullOrWhiteSpace(fromName) ? MarcaDefault : fromName.Trim();
        }

        private string BaseUrlPublica()
        {
            var baseUrl = _configuration["App:PublicBaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl))
                baseUrl = BaseUrlDefault;
            return baseUrl.Trim().TrimEnd('/');
        }

        private string LogoUrlEmail() => $"{BaseUrlPublica()}/images/logo.png";

        /// <summary>
        /// HTML del mail de activación. Estático y puro (sin SMTP) para poder testear
        /// el contenido y el escapado de datos.
        /// </summary>
        public static string ActivacionCuentaBody(string? nombre, string urlActivacion, string logoUrl,
            int horasVigencia)
        {
            var saludo = string.IsNullOrWhiteSpace(nombre)
                ? "Hola"
                : $"Hola {WebUtility.HtmlEncode(nombre)}";
            var url = WebUtility.HtmlEncode(urlActivacion);
            var vigencia = Math.Max(1, horasVigencia);

            var contenido = $$"""
                <div style="background-color:#198754;border-radius:10px;padding:24px;text-align:center;color:#ffffff;">
                    <div style="font-size:22px;font-weight:bold;">¡Bienvenido a RindeCampo!</div>
                    <div style="font-size:14px;color:#e8f5ec;margin-top:6px;">Activá tu cuenta para empezar a usar el sistema</div>
                </div>

                <p style="margin:24px 0 0;">{{saludo}}, gracias por registrarte. Hacé clic en el botón para activar tu cuenta:</p>

                <p style="text-align:center;margin:26px 0;">
                    <a href="{{url}}" style="display:inline-block;background-color:#198754;color:#ffffff;text-decoration:none;font-weight:bold;font-size:15px;padding:14px 30px;border-radius:8px;">Activar mi cuenta</a>
                </p>

                <div style="background-color:#e8f5ec;border:1px solid #c7e6d2;border-radius:10px;padding:18px 20px;">
                    <div style="font-size:12px;letter-spacing:.08em;text-transform:uppercase;color:#198754;font-weight:bold;margin-bottom:8px;">Importante</div>
                    <div>El link vence en <strong>{{vigencia}} horas</strong> y se puede usar <strong>una sola vez</strong>.</div>
                    <div style="font-size:13px;color:#6c757d;margin-top:10px;">Si no fuiste vos, ignorá este mail: tu cuenta no se activa sin este paso.</div>
                </div>

                <p style="margin:16px 0 0;font-size:13px;color:#6c757d;">Si el botón no abre, copiá y pegá este link en el navegador:<br>
                    <span style="word-break:break-all;color:#198754;">{{url}}</span>
                </p>
                """;

            return LayoutEmail(contenido, logoUrl);
        }

        /// <summary>
        /// Layout visual común de los emails: HTML autocontenido con estilos inline y
        /// tablas (los clientes de correo ignoran hojas de estilo externas).
        /// </summary>
        public static string LayoutEmail(string contenidoHtml, string logoUrl)
        {
            var logoUrlSeguro = WebUtility.HtmlEncode(logoUrl ?? string.Empty);

            return $$"""
                <!DOCTYPE html>
                <html lang="es">
                <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                </head>
                <body style="margin:0;padding:0;background-color:#f5f6fa;">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background-color:#f5f6fa;">
                <tr>
                <td align="center" style="padding:24px 12px;">
                <table role="presentation" width="600" cellpadding="0" cellspacing="0" style="width:600px;max-width:600px;background-color:#ffffff;border-radius:12px;">
                <tr>
                <td align="center" style="padding:28px 24px 4px;">
                <img src="{{logoUrlSeguro}}" alt="RindeCampo" width="72" style="display:block;width:72px;height:auto;border:0;" />
                </td>
                </tr>
                <tr>
                <td style="padding:20px 32px 32px;font-family:Arial,Helvetica,sans-serif;color:#212529;font-size:15px;line-height:1.6;">
                {{contenidoHtml}}
                </td>
                </tr>
                <tr>
                <td style="padding:18px 32px;background-color:#f5f6fa;border-radius:0 0 12px 12px;font-family:Arial,Helvetica,sans-serif;font-size:12px;color:#6c757d;text-align:center;">
                Este es un correo automático. Por favor no responder.
                </td>
                </tr>
                </table>
                </td>
                </tr>
                </table>
                </body>
                </html>
                """;
        }

        /// <summary>
        /// Convierte el HTML del email a texto plano legible para la parte text/plain del
        /// multipart/alternative. No pretende ser un conversor perfecto.
        /// </summary>
        public static string HtmlToPlainText(string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
                return string.Empty;

            var conSaltos = Regex.Replace(html, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
            conSaltos = Regex.Replace(conSaltos, @"</\s*(p|div|tr|h1|h2|h3|table|li)\s*>", "\n", RegexOptions.IgnoreCase);

            var sinTags = Regex.Replace(conSaltos, "<[^>]+>", string.Empty);
            var texto = WebUtility.HtmlDecode(sinTags);

            texto = Regex.Replace(texto, "[ \t]+", " ");
            texto = Regex.Replace(texto, @"\n[ \t]*(\n[ \t]*)+", "\n\n");
            return texto.Trim();
        }
    }
}
