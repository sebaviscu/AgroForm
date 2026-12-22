namespace AgroForm.Model
{
    /// <summary>
    /// API key emitida a una licencia para integraciones externas (scheduler
    /// satelital, Activepieces). Sólo se guarda el hash SHA-256 de la clave;
    /// el valor en claro se muestra una única vez al crearla o rotarla.
    /// La configuración de tabla, índices y FK vive en AppDbContext.
    /// </summary>
    public class ApiKeyLicencia : EntityBaseWithLicencia
    {
        public string Nombre { get; set; } = string.Empty;

        /// <summary>
        /// Identificador público (no secreto) incluido en la clave para ubicar
        /// el registro sin recorrer todas las filas.
        /// </summary>
        public string Prefijo { get; set; } = string.Empty;

        /// <summary>
        /// SHA-256 en hexadecimal (64 caracteres) de la clave completa.
        /// </summary>
        public string Hash { get; set; } = string.Empty;

        public bool Activo { get; set; } = true;

        public DateTime? FechaExpiracion { get; set; }

        public DateTime? FechaRevocacion { get; set; }

        public string? MotivoRevocacion { get; set; }

        public DateTime? UltimoUso { get; set; }

        public long CantidadUsos { get; set; }
    }
}
