using System;

namespace AgroForm.Model
{
    public enum CanalCaptura
    {
        WhatsApp = 1
    }

    public enum TipoMensajeCaptura
    {
        Texto = 1,
        Audio = 2,
        Imagen = 3
    }

    public enum EstadoCaptura
    {
        PendienteConfirmacion = 1,
        Confirmada = 2,
        Cancelada = 3,
        Error = 4,
        Expirada = 5
    }

    public enum EstadoVinculoWhatsApp
    {
        Pendiente = 1,
        Verificado = 2,
        Revocado = 3
    }

    /// <summary>
    /// Vínculo entre un teléfono normalizado de WhatsApp y un usuario de la
    /// licencia. Requiere verificación por código de un solo uso.
    /// </summary>
    public class VinculoWhatsApp : EntityBaseWithLicencia
    {
        public int IdUsuario { get; set; }
        public string TelefonoNormalizado { get; set; } = string.Empty;
        public EstadoVinculoWhatsApp Estado { get; set; }
        public string? CodigoVerificacionHash { get; set; }
        public DateTime? CodigoExpira { get; set; }
        public DateTime? FechaVerificacion { get; set; }
        public bool Activo { get; set; } = true;
        public Usuario? Usuario { get; set; }
    }

    /// <summary>
    /// Mensaje entrante capturado (texto, audio o imagen) con su borrador
    /// extraído por IA a la espera de confirmación explícita del usuario.
    /// </summary>
    public class CapturaEntrante : EntityBaseWithLicencia
    {
        public int IdUsuario { get; set; }
        public CanalCaptura Canal { get; set; }
        public string ProveedorMessageId { get; set; } = string.Empty;
        public TipoMensajeCaptura TipoMensaje { get; set; }
        public string? Texto { get; set; }
        public string? Transcripcion { get; set; }
        public string? BorradorJson { get; set; }
        public EstadoCaptura Estado { get; set; }
        public int? IdOperacionResultado { get; set; }
        public DateTime? FechaExpira { get; set; }
        public string? Error { get; set; }
        public Usuario? Usuario { get; set; }
    }

    /// <summary>
    /// Consumo mensual por licencia y servicio (WhatsApp, IA, etc.) con
    /// tokens y costo estimado en USD. Una fila por licencia/servicio/periodo.
    /// </summary>
    public class ConsumoServicio : EntityBaseWithLicencia
    {
        public string Servicio { get; set; } = string.Empty;
        public string Periodo { get; set; } = string.Empty;
        public int Cantidad { get; set; }
        public long TokensEntrada { get; set; }
        public long TokensSalida { get; set; }
        public decimal CostoEstimadoUsd { get; set; }
    }
}
