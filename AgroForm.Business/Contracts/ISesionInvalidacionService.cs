namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Invalida de inmediato las entradas del cache de revalidación de sesión
    /// (<c>UtilidadService.SessionCacheKeyPrefix + idUsuario</c>) cuando un
    /// cambio de usuario o licencia afecta la validez de la cookie.
    /// </summary>
    public interface ISesionInvalidacionService
    {
        /// <summary>Remueve la entrada cacheada de un usuario.</summary>
        void InvalidarUsuario(int idUsuario);

        /// <summary>
        /// Remueve las entradas cacheadas de todos los usuarios de una licencia.
        /// Resuelve los ids en un scope de sistema acotado; no guarda cambios.
        /// </summary>
        Task InvalidarLicenciaAsync(int idLicencia);
    }
}
