using AgroForm.Model;
using Microsoft.EntityFrameworkCore;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Alcance server-side por <see cref="ClienteAsesor"/> para usuarios
    /// Productor/Lectura (Fase 2 - B3).
    ///
    /// - Los roles Productor/Lectura quedan acotados al cliente de su usuario.
    ///   Si el usuario no tiene cliente asignado, las consultas fallan cerradas
    ///   (vacías / NOT_FOUND). El cliente sale del claim/sesión, nunca del request.
    /// - Administrador, Operador, Contador y SuperAdmin no se filtran.
    /// </summary>
    public static class AlcanceClienteAsesor
    {
        public const string MensajeSinPermisoEscritura = "No tiene permisos para modificar datos.";
        public const string MensajeNoEncontrado = "No se encontró el registro";

        public static bool EsUsuarioAcotado(IUserContext? userContext)
            => PermisosRol.EsSoloLectura(userContext?.User?.IdRol);

        public static int? ObtenerIdCliente(IUserContext? userContext)
            => EsUsuarioAcotado(userContext) ? userContext!.User.IdClienteAsesor : null;

        public static bool SinClienteAsignado(IUserContext? userContext)
            => EsUsuarioAcotado(userContext) && !userContext!.User.IdClienteAsesor.HasValue;

        public static bool PuedeEscribir(IUserContext? userContext)
            => !EsUsuarioAcotado(userContext);

        public static bool PuedeVerCliente(IUserContext? userContext, int? idClienteAsesor)
        {
            if (!EsUsuarioAcotado(userContext))
                return true;

            var idCliente = userContext!.User.IdClienteAsesor;
            return idCliente.HasValue && idClienteAsesor == idCliente;
        }

        public static OperationResult FalloEscritura()
            => OperationResult.Failure(MensajeSinPermisoEscritura, "FORBIDDEN");

        public static OperationResult<T> FalloEscritura<T>()
            => OperationResult<T>.Failure(MensajeSinPermisoEscritura, "FORBIDDEN");

        public static OperationResult FalloNoEncontrado()
            => OperationResult.Failure(MensajeNoEncontrado, "NOT_FOUND");

        public static OperationResult<T> FalloNoEncontrado<T>()
            => OperationResult<T>.Failure(MensajeNoEncontrado, "NOT_FOUND");

        public static IQueryable<Campo> FiltrarCampos(IQueryable<Campo> query, IUserContext? userContext)
        {
            if (!EsUsuarioAcotado(userContext))
                return query;

            var idCliente = userContext!.User.IdClienteAsesor;
            return idCliente.HasValue
                ? query.Where(c => c.IdClienteAsesor == idCliente.Value)
                : query.Where(_ => false);
        }

        public static IQueryable<Lote> FiltrarLotes(IQueryable<Lote> query, IUserContext? userContext)
        {
            if (!EsUsuarioAcotado(userContext))
                return query;

            var idCliente = userContext!.User.IdClienteAsesor;
            return idCliente.HasValue
                ? query.Where(l => l.Campo.IdClienteAsesor == idCliente.Value)
                : query.Where(_ => false);
        }

        public static IQueryable<Campania> FiltrarCampanias(IQueryable<Campania> query, IUserContext? userContext)
        {
            if (!EsUsuarioAcotado(userContext))
                return query;

            var idCliente = userContext!.User.IdClienteAsesor;
            return idCliente.HasValue
                ? query.Where(c => c.Lotes.Any(l => l.Campo.IdClienteAsesor == idCliente.Value))
                : query.Where(_ => false);
        }

        public static IQueryable<ReporteCierreCampania> FiltrarReportesCierre(
            IQueryable<ReporteCierreCampania> query,
            IUserContext? userContext)
        {
            if (!EsUsuarioAcotado(userContext))
                return query;

            var idCliente = userContext!.User.IdClienteAsesor;
            return idCliente.HasValue
                ? query.Where(r => r.Campania.Lotes.Any(l => l.Campo.IdClienteAsesor == idCliente.Value))
                : query.Where(_ => false);
        }

        public static IQueryable<ClienteAsesor> FiltrarClientes(
            IQueryable<ClienteAsesor> query,
            IUserContext? userContext)
        {
            if (!EsUsuarioAcotado(userContext))
                return query;

            var idCliente = userContext!.User.IdClienteAsesor;
            return idCliente.HasValue
                ? query.Where(c => c.Id == idCliente.Value)
                : query.Where(_ => false);
        }

        /// <summary>
        /// Verifica que la campaña tenga lotes y que todos pertenezcan al
        /// cliente indicado. Un reporte de cierre es de toda la campaña: si es
        /// compartida con otro cliente no debe exponerse ni generarse su PDF.
        /// </summary>
        public static async Task<bool> CampaniaEsExclusivaDeClienteAsync(
            IQueryable<Campania> campaniasQuery,
            int idCampania,
            int idClienteAsesor)
        {
            var lotesCliente = await campaniasQuery
                .Where(c => c.Id == idCampania)
                .SelectMany(c => c.Lotes)
                .Select(l => new { l.Campo.IdClienteAsesor })
                .ToListAsync();

            return lotesCliente.Count > 0
                && lotesCliente.All(l => l.IdClienteAsesor == idClienteAsesor);
        }
    }
}
