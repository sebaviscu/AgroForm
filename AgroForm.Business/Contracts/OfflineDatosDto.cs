namespace AgroForm.Business.Contracts
{
    public class OfflineDatosDto
    {
        public int IdLicencia { get; set; }
        public int IdUsuario { get; set; }
        public CampaniaOfflineDto? Campania { get; set; }
        public List<LoteOfflineDto> Lotes { get; set; } = new();
        public List<CultivoOfflineDto> Cultivos { get; set; } = new();
        public UnidadesOfflineDto Unidades { get; set; } = new();
        public OperacionesOfflineDto Operaciones { get; set; } = new();
        public string FechaServidor { get; set; } = string.Empty;
        public bool EsDolarDefault { get; set; }
        public string CsrfToken { get; set; } = string.Empty;
    }

    public class CampaniaOfflineDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
    }

    public class LoteOfflineDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string CampoNombre { get; set; } = string.Empty;
        public int? IdCicloActivo { get; set; }
        public int? IdCultivoActivo { get; set; }
    }

    public class CultivoOfflineDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    public class UnidadesOfflineDto
    {
        public UnidadOfflineDto Superficie { get; set; } = new();
        public UnidadOfflineDto Densidad { get; set; } = new();
        public UnidadOfflineDto Volumen { get; set; } = new();
        public UnidadOfflineDto DosisPulverizacion { get; set; } = new();
        public UnidadOfflineDto DosisFertilizacion { get; set; } = new();
        public UnidadOfflineDto Cantidad { get; set; } = new();
        public UnidadOfflineDto Rendimiento { get; set; } = new();
        public UnidadOfflineDto SuperficieCosechada { get; set; } = new();
    }

    public class UnidadOfflineDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Sigla { get; set; } = string.Empty;
    }

    public class OpcionOfflineDto
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = string.Empty;
    }

    public class OperacionesOfflineDto
    {
        public SiembraOfflineDto Siembra { get; set; } = new();
        public PulverizacionOfflineDto Pulverizacion { get; set; } = new();
        public FertilizacionOfflineDto Fertilizacion { get; set; } = new();
        public CosechaOfflineDto Cosecha { get; set; } = new();
        public GastoOfflineDto Gasto { get; set; } = new();
    }

    public class SiembraOfflineDto
    {
        public int IdTipoActividad { get; set; }
        public List<OpcionOfflineDto> MetodosSiembra { get; set; } = new();
    }

    public class PulverizacionOfflineDto
    {
        public int IdTipoActividad { get; set; }
        public List<OpcionOfflineDto> Productos { get; set; } = new();
    }

    public class FertilizacionOfflineDto
    {
        public int IdTipoActividad { get; set; }
        public List<OpcionOfflineDto> Nutrientes { get; set; } = new();
        public List<OpcionOfflineDto> TiposFertilizante { get; set; } = new();
        public List<OpcionOfflineDto> MetodosAplicacion { get; set; } = new();
    }

    public class CosechaOfflineDto
    {
        public int IdTipoActividad { get; set; }
    }

    public class GastoOfflineDto
    {
        public List<OpcionOfflineDto> TiposGasto { get; set; } = new();
    }
}
