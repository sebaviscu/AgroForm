using Microsoft.AspNetCore.Http;

namespace AgroForm.Web.Utilities
{
    /// <summary>
    /// Reglas de arranque/middleware extraídas para poder testearlas directamente
    /// sin levantar la aplicación completa.
    /// </summary>
    public static class StartupPolicy
    {
        /// <summary>
        /// Rutas habilitadas para un SuperAdmin autenticado sin licencia (consola global).
        /// </summary>
        public static bool EsRutaAdminPermitida(PathString path)
            => path.StartsWithSegments("/Administrador")
               || path.StartsWithSegments("/Licencia")
               || path.StartsWithSegments("/Catalogo")
               || path.StartsWithSegments("/Cultivo")
               || path.StartsWithSegments("/Access")
               || path.StartsWithSegments("/MailsEnviados")
               || path.StartsWithSegments("/ApiKey")
               || path.StartsWithSegments("/Suscripcion")
               || path.StartsWithSegments("/Portal")
               || path.StartsWithSegments("/SuperAdminPanel")
               || path.StartsWithSegments("/Simulacion")
               || EsRutaConsolaPlanes(path);

        /// <summary>
        /// Consola de catálogo de planes para SuperAdmin sin licencia. No abre
        /// /Plan/MiPlan (requiere licencia activa).
        /// </summary>
        private static bool EsRutaConsolaPlanes(PathString path)
            => path.StartsWithSegments("/Plan/Index")
               || path.StartsWithSegments("/Plan/GetAll")
               || path.StartsWithSegments("/Plan/GetById")
               || path.StartsWithSegments("/Plan/Create")
               || path.StartsWithSegments("/Plan/Update")
               || path.StartsWithSegments("/Plan/Deactivate")
               || path.StartsWithSegments("/Plan/CambiarPlan");

        /// <summary>
        /// En producción la URL pública usada en links e imágenes de mails debe ser
        /// HTTPS absoluta; el arranque falla cerrado si falta o es inválida.
        /// </summary>
        public static void ValidarPublicBaseUrl(string? publicBaseUrl)
        {
            if (string.IsNullOrWhiteSpace(publicBaseUrl)
                || !Uri.TryCreate(publicBaseUrl.Trim(), UriKind.Absolute, out var publicUri)
                || publicUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException(
                    "Falta App:PublicBaseUrl o no es una URL HTTPS absoluta válida. Configurala por variable de entorno (por ejemplo App__PublicBaseUrl=https://app.tudominio.com).");
            }
        }
    }
}
