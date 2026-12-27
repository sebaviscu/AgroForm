using System;
using System.Collections.Generic;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Borrador estructurado extraído por IA (o reglas) a partir de un mensaje.
    /// Se persiste como JSON en CapturaEntrante.BorradorJson y se valida y
    /// resuelve contra los catálogos reales de la licencia antes de confirmar.
    /// </summary>
    public class BorradorCapturaDto
    {
        public string? Tipo { get; set; }
        public string? TipoLabor { get; set; }
        public string? TipoGasto { get; set; }
        public string? Lote { get; set; }
        public int? IdLote { get; set; }
        public string? Cultivo { get; set; }
        public int? IdCultivo { get; set; }
        public int? IdCicloCultivo { get; set; }
        public string? Producto { get; set; }
        public int? IdProducto { get; set; }
        public int? IdProductoAgroquimico { get; set; }
        public int? IdNutriente { get; set; }
        public decimal? Dosis { get; set; }
        public decimal? Volumen { get; set; }
        public decimal? Cantidad { get; set; }
        public decimal? Superficie { get; set; }
        public decimal? Densidad { get; set; }
        public string? Unidad { get; set; }
        public int? IdUnidadDosis { get; set; }
        public int? IdUnidadVolumen { get; set; }
        public int? IdUnidadCantidad { get; set; }
        public int? IdUnidadSuperficie { get; set; }
        public int? IdUnidadDensidad { get; set; }
        public int? IdProductoStock { get; set; }
        public decimal? CantidadProductoStock { get; set; }
        public int? IdDepositoStock { get; set; }
        public int? IdMetodoSiembra { get; set; }
        public decimal? Costo { get; set; }
        public bool EsDolar { get; set; }
        public string? Observacion { get; set; }
        public DateTime? Fecha { get; set; }
        public double? Confianza { get; set; }
        public List<string>? Faltantes { get; set; }
        public List<string>? Ambiguedades { get; set; }
        public int TurnosAclaracion { get; set; }
        public string? PreguntaAclaracion { get; set; }
        public bool ConsumoRegistrado { get; set; }
        public string? Resumen { get; set; }
    }

    public class CapturaEntranteDto
    {
        public int Id { get; set; }
        public int IdUsuario { get; set; }
        public string? UsuarioNombre { get; set; }
        public string Canal { get; set; } = string.Empty;
        public string ProveedorMessageId { get; set; } = string.Empty;
        public string TipoMensaje { get; set; } = string.Empty;
        public string? Texto { get; set; }
        public string? Transcripcion { get; set; }
        public BorradorCapturaDto? Borrador { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int? IdOperacionResultado { get; set; }
        public DateTime? FechaExpira { get; set; }
        public DateTime? FechaCreacion { get; set; }
        public DateTime? FechaModificacion { get; set; }
        public string? Error { get; set; }
    }

    public class GenerarCodigoRequest
    {
        public string Telefono { get; set; } = string.Empty;
    }

    public class GenerarCodigoResultadoDto
    {
        public int IdVinculo { get; set; }
        public string TelefonoNormalizado { get; set; } = string.Empty;
        public DateTime Expira { get; set; }
        public string Mensaje { get; set; } = string.Empty;
    }

    public class VerificarCodigoRequest
    {
        public string Telefono { get; set; } = string.Empty;
        public string Codigo { get; set; } = string.Empty;
    }

    public class VerificarCodigoResultadoDto
    {
        public int IdVinculo { get; set; }
        public string TelefonoNormalizado { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public DateTime? FechaVerificacion { get; set; }
    }

    public class DesvincularRequest
    {
        public int? Id { get; set; }
        public string? Telefono { get; set; }
    }

    public class WhatsAppEstadoDto
    {
        public bool Vinculado { get; set; }
        public string? TelefonoNormalizado { get; set; }
        public string Estado { get; set; } = "SinVinculo";
        public bool Activo { get; set; }
        public DateTime? FechaVerificacion { get; set; }
        public DateTime? CodigoExpira { get; set; }
        public bool Configurado { get; set; }
        public bool PermiteWhatsApp { get; set; }
        public bool PermiteIA { get; set; }
        public int? CupoWhatsAppMes { get; set; }
        public int? CupoIAMes { get; set; }
        public int ConsumoWhatsAppMes { get; set; }
        public int ConsumoIAMes { get; set; }
        public string Periodo { get; set; } = string.Empty;
    }

    public class ResultadoWebhookDto
    {
        public int MensajesRecibidos { get; set; }
        public int Procesados { get; set; }
        public int Duplicados { get; set; }
        public int Omitidos { get; set; }
        public int Encolados { get; set; }
        public int Errores { get; set; }
    }

    public class ConsumoResumenDto
    {
        public string Servicio { get; set; } = string.Empty;
        public string Periodo { get; set; } = string.Empty;
        public int Cantidad { get; set; }
        public long TokensEntrada { get; set; }
        public long TokensSalida { get; set; }
        public decimal CostoEstimadoUsd { get; set; }
    }
}
