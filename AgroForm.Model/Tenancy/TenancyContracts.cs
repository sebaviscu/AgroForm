namespace AgroForm.Model.Tenancy
{
    /// <summary>
    /// Entidad que pertenece a una licencia. Toda lectura debe filtrarse por
    /// <see cref="IdLicencia"/> y toda escritura debe validar el tenant activo.
    /// </summary>
    public interface ITenantEntity
    {
        int? IdLicencia { get; set; }
    }

    /// <summary>
    /// Entidad que puede ser global (<c>IdLicencia == null</c>) o propia de una
    /// licencia. Se usa solo para catálogos y usuarios heredados.
    /// </summary>
    public interface IOptionalTenantEntity
    {
        int? IdLicencia { get; set; }
    }

    /// <summary>
    /// Entidad compartida por todas las licencias (monedas, tipos de actividad,
    /// unidades de medida, etc.). Debe declararse explícitamente para que el
    /// test de arquitectura la verifique.
    /// </summary>
    public interface IGlobalEntity
    {
    }
}
