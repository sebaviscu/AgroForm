using System;
using System.Collections.Generic;

namespace AgroForm.Web.Models
{
    public class NotificacionPendienteVM
    {
        public int Id { get; set; }
        public DateTime FechaReferencia { get; set; }
        public string? Mensaje { get; set; }
        public int CantidadCampos { get; set; }
    }

    public class AvisoLluviaVM
    {
        public int Id { get; set; }
        public int IdNotificacion { get; set; }
        public DateTime FechaReferencia { get; set; }
        public string? Mensaje { get; set; }
        public List<AvisoLluviaItemVM> Items { get; set; } = new();
    }

    public class AvisoLluviaItemVM
    {
        public int IdRegistroClima { get; set; }
        public int IdCampo { get; set; }
        public string CampoNombre { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public decimal Milimetros { get; set; }
        public bool Confirmado { get; set; }
        public bool HuboGranizo { get; set; }
    }

    public class ConfirmarLluviaResultadoVM
    {
        public int RegistrosConfirmados { get; set; }
        public int RegistrosModificados { get; set; }
        public int GranizoCreado { get; set; }
        public int GranizoEliminado { get; set; }
    }
}
