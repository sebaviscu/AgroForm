namespace AgroForm.Business.Contracts
{
    public class AdminDashboardDto
    {
        public int LicenciasActivas { get; set; }
        public int LicenciasGratuitas { get; set; }
        public int LicenciasPremium { get; set; }
        public int LicenciasAsesorEmpresa { get; set; }
        public int LicenciasPruebaPorVencer { get; set; }
        public int LicenciasSuspendidas { get; set; }
        public int SuscripcionesActivas { get; set; }
        public int SuscripcionesEnGracia { get; set; }
        public int SuscripcionesCanceladas { get; set; }
        public int PagosAConciliar { get; set; }
        public int AltasRecientes { get; set; }
        public decimal IngresosMesARS { get; set; }
        public decimal MRR { get; set; }
        public List<AdminUsoPlanDto> UsoPorPlan { get; set; } = new();
    }

    public class AdminUsoPlanDto
    {
        public string PlanCodigo { get; set; } = string.Empty;
        public string PlanNombre { get; set; } = string.Empty;
        public int Licencias { get; set; }
        public decimal PromedioCampos { get; set; }
        public decimal PromedioHectareas { get; set; }
        public decimal PromedioLotes { get; set; }
        public decimal PromedioUsuarios { get; set; }
        public decimal PromedioCampanias { get; set; }
    }

    public class AdminClienteDto
    {
        public int IdLicencia { get; set; }
        public string? RazonSocial { get; set; }
        public string? NombreContacto { get; set; }
        public string? NumeroContacto { get; set; }
        public bool Activo { get; set; }
        public bool EsPrueba { get; set; }
        public DateTime? FechaFinPrueba { get; set; }
        public bool EsPlanGratuito { get; set; }
        public int? IdPlan { get; set; }
        public string? PlanCodigo { get; set; }
        public string? PlanNombre { get; set; }
        public string? EstadoSuscripcion { get; set; }
        public DateTime? FechaProximoPago { get; set; }
        public DateTime? GraciaHasta { get; set; }
        public int Campos { get; set; }
        public decimal Hectareas { get; set; }
        public int Lotes { get; set; }
        public int Usuarios { get; set; }
        public int Campanias { get; set; }
        public DateTime? UltimaActividad { get; set; }
        public string NivelRiesgo { get; set; } = "Bajo";
        public string MotivoRiesgo { get; set; } = string.Empty;
        public int CantidadNotas { get; set; }
    }

    public class AdminNuevaLicenciaDto
    {
        public int IdLicencia { get; set; }
        public string? RazonSocial { get; set; }
        public DateTime? FechaAlta { get; set; }
        public string? PlanNombre { get; set; }
        public string EtapaActual { get; set; } = string.Empty;
        public int PorcentajeActivacion { get; set; }
        public bool TieneCampo { get; set; }
        public bool TieneLotes { get; set; }
        public bool TieneCampania { get; set; }
        public bool TienePrimeraLabor { get; set; }
        public bool TienePrimerPdf { get; set; }
    }

    public class AdminNuevasDto
    {
        public int Dias { get; set; }
        public int TotalAltas { get; set; }
        public decimal PorcentajeActivacionPromedio { get; set; }
        public List<AdminNuevaLicenciaDto> Licencias { get; set; } = new();
    }

    public class AdminRiesgoItemDto
    {
        public int IdLicencia { get; set; }
        public string? RazonSocial { get; set; }
        public string? PlanNombre { get; set; }
        public string NivelRiesgo { get; set; } = "Bajo";
        public string Motivo { get; set; } = string.Empty;
        public bool EsPrueba { get; set; }
        public DateTime? FechaFinPrueba { get; set; }
        public DateTime? FechaProximoPago { get; set; }
        public DateTime? GraciaHasta { get; set; }
        public string? EstadoSuscripcion { get; set; }
        public int CantidadNotas { get; set; }
    }

    public class AdminMetricaMensualDto
    {
        public string Periodo { get; set; } = string.Empty;
        public int Altas { get; set; }
        public int Bajas { get; set; }
        public int Activos { get; set; }
        public decimal CobradoARS { get; set; }
        public int CantidadPagos { get; set; }
        public decimal TicketPromedioARS { get; set; }
        public decimal ChurnPct { get; set; }
    }

    public class AdminMetricasDto
    {
        public List<AdminMetricaMensualDto> Serie { get; set; } = new();
    }

    public class AdminNotaDto
    {
        public int Id { get; set; }
        public string Contenido { get; set; } = string.Empty;
        public bool Importante { get; set; }
        public DateTime? Fecha { get; set; }
        public string? Usuario { get; set; }
    }

    public class AdminAuditoriaDto
    {
        public int Id { get; set; }
        public string Accion { get; set; } = string.Empty;
        public string Detalle { get; set; } = string.Empty;
        public string Usuario { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
    }

    public class AdminFichaDto
    {
        public int IdLicencia { get; set; }
        public string? RazonSocial { get; set; }
        public string? NombreContacto { get; set; }
        public string? NumeroContacto { get; set; }
        public bool Activo { get; set; }
        public bool EsPrueba { get; set; }
        public DateTime? FechaFinPrueba { get; set; }
        public bool EsPlanGratuito { get; set; }
        public int? IdPlan { get; set; }
        public string? PlanCodigo { get; set; }
        public string? PlanNombre { get; set; }
        public string? EstadoSuscripcion { get; set; }
        public DateTime? FechaProximoPago { get; set; }
        public DateTime? GraciaHasta { get; set; }
        public int Campos { get; set; }
        public decimal Hectareas { get; set; }
        public int Lotes { get; set; }
        public int Usuarios { get; set; }
        public int Campanias { get; set; }
        public string NivelRiesgo { get; set; } = "Bajo";
        public string MotivoRiesgo { get; set; } = string.Empty;
        public DateTime? FechaAlta { get; set; }
        public List<PagoSuscripcionDto> Pagos { get; set; } = new();
        public List<AdminNotaDto> Notas { get; set; } = new();
        public List<AdminAuditoriaDto> Auditoria { get; set; } = new();
    }

    public class CrearNotaAdminRequest
    {
        public int IdLicencia { get; set; }
        public string? Contenido { get; set; }
        public bool Importante { get; set; }
    }

    public class ExtenderPruebaRequest
    {
        public int IdLicencia { get; set; }
        public int Dias { get; set; }
    }

    public class AdminAccionLicenciaRequest
    {
        public int IdLicencia { get; set; }
        public string? Motivo { get; set; }
    }

    public class AdminEventoWebhookDto
    {
        public int Id { get; set; }
        public string Tipo { get; set; } = string.Empty;
        public string? ResourceId { get; set; }
        public bool Procesado { get; set; }
        public string? Error { get; set; }
        public DateTime FechaRecepcion { get; set; }
        public DateTime? FechaProcesamiento { get; set; }
    }
}
