namespace AgroForm.Business.Contracts
{
    public class ApiKeyLicenciaDto
    {
        public int Id { get; set; }
        public int IdLicencia { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Prefijo { get; set; } = string.Empty;
        public bool Activo { get; set; }
        public DateTime? FechaCreacion { get; set; }
        public DateTime? FechaExpiracion { get; set; }
        public DateTime? FechaRevocacion { get; set; }
        public string? MotivoRevocacion { get; set; }
        public DateTime? UltimoUso { get; set; }
        public long CantidadUsos { get; set; }
    }

    public class ApiKeyLicenciaCreadaDto
    {
        public int Id { get; set; }
        public int IdLicencia { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Prefijo { get; set; } = string.Empty;
        public DateTime? FechaCreacion { get; set; }
        public DateTime? FechaExpiracion { get; set; }

        /// <summary>
        /// Clave completa en texto plano. Sólo se devuelve en la respuesta de
        /// creación o rotación; no se persiste ni se vuelve a exponer.
        /// </summary>
        public string ApiKey { get; set; } = string.Empty;
    }

    public class ApiKeyValidadaDto
    {
        public int Id { get; set; }
        public int IdLicencia { get; set; }
        public string Prefijo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
    }
}
