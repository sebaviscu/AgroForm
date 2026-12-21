namespace AgroForm.Business.Contracts
{
    public class ResumenLluviaAutomaticaDto
    {
        public DateTime FechaDesde { get; set; }
        public DateTime FechaHasta { get; set; }
        public int CamposProcesados { get; set; }
        public int RegistrosCreados { get; set; }
        public int RegistrosActualizados { get; set; }
        public int RegistrosEliminadosPorCorreccion { get; set; }
        public int OmitidosSinCoordenadas { get; set; }
        public int OmitidosPorManual { get; set; }
        public int OmitidosConfirmados { get; set; }
        public int SinLluvia { get; set; }
        public int NotificacionesCreadas { get; set; }
        public int Errores { get; set; }
    }
}
