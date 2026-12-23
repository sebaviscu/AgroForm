using System;
using System.Collections.Generic;

namespace AgroForm.Business.Contracts
{
    public class NotificacionPendienteDto
    {
        public int Id { get; set; }
        public DateTime FechaReferencia { get; set; }
        public string? Mensaje { get; set; }
        public int CantidadCampos { get; set; }
    }

    public class AvisoSuscripcionDto
    {
        public int Id { get; set; }
        public DateTime FechaReferencia { get; set; }
        public string? Mensaje { get; set; }
    }

    public class AvisoLluviaDto
    {
        public int Id { get; set; }
        public int IdNotificacion { get; set; }
        public DateTime FechaReferencia { get; set; }
        public string? Mensaje { get; set; }
        public List<AvisoLluviaItemDto> Items { get; set; } = new();
    }

    public class AvisoLluviaItemDto
    {
        public int IdRegistroClima { get; set; }
        public int IdCampo { get; set; }
        public string CampoNombre { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public decimal Milimetros { get; set; }
        public bool Confirmado { get; set; }
        public bool HuboGranizo { get; set; }
    }

    public class ConfirmarLluviaRequestDto
    {
        public int IdNotificacion { get; set; }
        public List<ConfirmarLluviaItemDto>? Items { get; set; }
    }

    public class ConfirmarLluviaItemDto
    {
        public int IdRegistroClima { get; set; }
        public decimal Milimetros { get; set; }
        public bool HuboGranizo { get; set; }
    }

    public class ConfirmarLluviaResultadoDto
    {
        public int RegistrosConfirmados { get; set; }
        public int RegistrosModificados { get; set; }
        public int GranizoCreado { get; set; }
        public int GranizoEliminado { get; set; }
    }
}
