using AgroForm.Business.Services;

namespace AgroForm.Business.Externos.WhatsApp
{
    public class WhatsAppMediaDescarga
    {
        public byte[] Contenido { get; set; } = System.Array.Empty<byte>();
        public string ContentType { get; set; } = string.Empty;
    }

    /// <summary>
    /// Cliente server-side de WhatsApp Business Cloud API. Se abstrae para
    /// poder usar un proveedor falso en tests sin llamadas reales.
    /// </summary>
    public interface IWhatsAppCloudClient
    {
        Task<OperationResult<WhatsAppMediaDescarga>> DescargarMediaAsync(
            string mediaId,
            bool esAudio,
            CancellationToken cancellationToken = default);

        Task<OperationResult> EnviarTextoAsync(
            string telefonoNormalizado,
            string mensaje,
            CancellationToken cancellationToken = default);
    }
}
