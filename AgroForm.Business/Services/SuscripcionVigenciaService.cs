using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Evalúa en el tiempo el ciclo de vida de las suscripciones de Mercado Pago:
    /// - authorized con período vencido: pasa a período de gracia configurable
    ///   (GraciaHasta) y, si la gracia también venció, suspende la licencia.
    /// - paused con período vencido: período de gracia y luego suspensión.
    /// - cancelled/expired: mantiene acceso hasta FechaFinPeriodo y luego suspende.
    /// Cada transición deja auditoría, notificación in-app y aviso por email a
    /// los administradores activos de la licencia.
    /// </summary>
    public class SuscripcionVigenciaService : ISuscripcionVigenciaService
    {
        public const int DefaultGraciaDias = 5;
        private const string UsuarioSistema = "vigencia-suscripcion";

        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<SuscripcionVigenciaService> _logger;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IEmailService? _emailService;
        private readonly int _graciaDias;
        private readonly ISesionInvalidacionService? _sesionInvalidacion;

        public SuscripcionVigenciaService(
            IUnitOfWork unitOfWork,
            ILogger<SuscripcionVigenciaService> logger,
            ITenantScopeAccessor tenantAccessor,
            IEmailService? emailService = null,
            Microsoft.Extensions.Configuration.IConfiguration? configuration = null,
            ISesionInvalidacionService? sesionInvalidacion = null)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _tenantAccessor = tenantAccessor;
            _emailService = emailService;
            _sesionInvalidacion = sesionInvalidacion;

            var gracia = DefaultGraciaDias;
            if (int.TryParse(configuration?["MercadoPago:GraciaDias"], out var configurada) && configurada >= 0)
                gracia = configurada;
            _graciaDias = gracia;
        }

        public Task<int> EvaluarVencimientosAsync(CancellationToken cancellationToken = default)
            => EvaluarAsync(TimeHelper.GetArgentinaTime(), null, cancellationToken);

        public async Task<bool> EvaluarLicenciaAsync(int idLicencia, CancellationToken cancellationToken = default)
        {
            if (idLicencia <= 0)
                return false;

            var cambios = await EvaluarAsync(TimeHelper.GetArgentinaTime(), idLicencia, cancellationToken);
            return cambios > 0;
        }

        public async Task<int> EvaluarAsync(
            DateTime ahora,
            int? idLicencia = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                using var _ = _tenantAccessor.BeginSystemScope("evaluación de vigencia de suscripciones");

                var licenciasQuery = _unitOfWork.Repository<Licencia>().Query();
                if (idLicencia.HasValue)
                    licenciasQuery = licenciasQuery.Where(l => l.Id == idLicencia.Value);
                var licencias = await licenciasQuery.ToListAsync(cancellationToken);
                if (licencias.Count == 0)
                    return 0;

                var idsLicencias = licencias.Select(l => l.Id).ToList();
                var suscripciones = await _unitOfWork.Repository<SuscripcionMercadoPago>().Query()
                    .Where(s => s.IdLicencia.HasValue && idsLicencias.Contains(s.IdLicencia.Value))
                    .OrderByDescending(s => s.Id)
                    .ToListAsync(cancellationToken);
                var suscripcionesPorLicencia = suscripciones
                    .GroupBy(s => s.IdLicencia!.Value)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Id).ToList());

                var avisos = new List<(Licencia Licencia, string Mensaje)>();
                var licenciasConCambioDeSesion = new List<int>();
                var cambios = 0;

                foreach (var licencia in licencias)
                {
                    if (!licencia.Activo || !suscripcionesPorLicencia.TryGetValue(licencia.Id, out var lista))
                        continue;

                    var activoAntes = licencia.Activo;
                    var esPruebaAntes = licencia.EsPrueba;
                    var finPruebaAntes = licencia.FechaFinPrueba;

                    var resultado = EvaluarLicencia(licencia, lista, ahora);
                    if (!resultado.Cambio)
                        continue;

                    cambios++;
                    if (licencia.Activo != activoAntes
                        || licencia.EsPrueba != esPruebaAntes
                        || licencia.FechaFinPrueba != finPruebaAntes)
                    {
                        licenciasConCambioDeSesion.Add(licencia.Id);
                    }
                    if (!string.IsNullOrWhiteSpace(resultado.Aviso))
                        avisos.Add((licencia, resultado.Aviso!));

                    await AgregarAuditoriaAsync(
                        licencia.Id,
                        resultado.Accion,
                        resultado.Detalle,
                        ahora);
                }

                if (cambios == 0)
                    return 0;

                foreach (var aviso in avisos)
                {
                    await SuscripcionAvisos.CrearNotificacionesAsync(
                        _unitOfWork, aviso.Licencia.Id, aviso.Mensaje, ahora, cancellationToken);
                }

                await _unitOfWork.SaveAsync();

                if (_sesionInvalidacion != null)
                {
                    foreach (var idLicenciaAfectada in licenciasConCambioDeSesion)
                        await _sesionInvalidacion.InvalidarLicenciaAsync(idLicenciaAfectada);
                }

                foreach (var aviso in avisos)
                {
                    await SuscripcionAvisos.EnviarEmailsAsync(
                        _emailService,
                        _unitOfWork,
                        _logger,
                        aviso.Licencia.Id,
                        "Aviso de tu suscripción en RindeCampo",
                        aviso.Mensaje,
                        cancellationToken);
                }

                return cambios;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al evaluar la vigencia de suscripciones");
                return 0;
            }
        }

        internal enum NivelAcceso
        {
            Activo,
            GraciaNueva,
            Vencido
        }

        private (bool Cambio, string Accion, string Detalle, string? Aviso) EvaluarLicencia(
            Licencia licencia,
            List<SuscripcionMercadoPago> suscripciones,
            DateTime ahora)
        {
            // Una licencia en Plan Gratuito o en período de prueba conserva el
            // acceso (la prueba vence por el login), aunque tenga una
            // suscripción pending/cancelada nunca pagada.
            if (licencia.EsPlanGratuito
                || (licencia.EsPrueba && licencia.FechaFinPrueba.HasValue && licencia.FechaFinPrueba.Value > ahora))
                return (false, string.Empty, string.Empty, null);

            var relevantes = suscripciones
                .Select(s => (Suscripcion: s, Estado: s.Estado.Trim().ToLowerInvariant()))
                .Where(x => x.Estado == SuscripcionMercadoPagoService.EstadoAutorizada
                    || x.Estado == SuscripcionMercadoPagoService.EstadoPausada
                    || x.Estado == SuscripcionMercadoPagoService.EstadoCancelada
                    || x.Estado == SuscripcionMercadoPagoService.EstadoExpirada)
                .ToList();
            if (relevantes.Count == 0)
                return (false, string.Empty, string.Empty, null);

            // Iniciar la gracia de la suscripción vencida que aún esté dentro
            // del período de gracia. Las pending nunca otorgan ni quitan acceso
            // y no deben opacar a una cancelada/expirada anterior.
            foreach (var item in relevantes)
            {
                if (ClasificarAcceso(item.Suscripcion, item.Estado, ahora, _graciaDias) == NivelAcceso.GraciaNueva)
                    return AplicarGracia(item.Suscripcion, item.Estado, ahora);
            }

            // Si cualquier suscripción vigente (período pagado o gracia) otorga
            // acceso, no se suspende la licencia aunque otra esté vencida.
            if (relevantes.Any(item =>
                    ClasificarAcceso(item.Suscripcion, item.Estado, ahora, _graciaDias) == NivelAcceso.Activo))
                return (false, string.Empty, string.Empty, null);

            // Ninguna otorga acceso: suspender según la suscripción más reciente.
            var principal = relevantes[0];
            return SuspenderLicencia(licencia, principal.Suscripcion, principal.Estado, ahora);
        }

        internal static NivelAcceso ClasificarAcceso(
            SuscripcionMercadoPago suscripcion,
            string estado,
            DateTime ahora,
            int graciaDias)
        {
            if (estado == SuscripcionMercadoPagoService.EstadoCancelada
                || estado == SuscripcionMercadoPagoService.EstadoExpirada)
            {
                // Sin FechaFinPeriodo no hay evidencia de período pagado (p. ej.
                // una pending nunca pagada que se cancela/expira): vencida ya.
                var fin = suscripcion.FechaFinPeriodo ?? ahora;
                return fin > ahora ? NivelAcceso.Activo : NivelAcceso.Vencido;
            }

            if (estado != SuscripcionMercadoPagoService.EstadoAutorizada
                && estado != SuscripcionMercadoPagoService.EstadoPausada)
                return NivelAcceso.Vencido;

            var finPeriodo = ObtenerFinPeriodoEfectivo(suscripcion) ?? ahora;
            if (finPeriodo > ahora)
                return NivelAcceso.Activo;

            var gracia = suscripcion.GraciaHasta;
            if (gracia.HasValue && gracia.Value > finPeriodo)
                return gracia.Value > ahora ? NivelAcceso.Activo : NivelAcceso.Vencido;

            // Si la gracia guardada quedó antes del fin del período (p. ej.
            // rechazo temprano), se recalcula desde el fin del período.
            var finGracia = finPeriodo.AddDays(graciaDias);
            return finGracia > ahora ? NivelAcceso.GraciaNueva : NivelAcceso.Vencido;
        }

        private (bool Cambio, string Accion, string Detalle, string? Aviso) AplicarGracia(
            SuscripcionMercadoPago suscripcion,
            string estado,
            DateTime ahora)
        {
            var finPeriodo = ObtenerFinPeriodoEfectivo(suscripcion) ?? ahora;
            if (!suscripcion.FechaFinPeriodo.HasValue)
                suscripcion.FechaFinPeriodo = finPeriodo;
            var finGracia = finPeriodo.AddDays(_graciaDias);
            suscripcion.GraciaHasta = finGracia;
            suscripcion.ModificationDate = ahora;
            suscripcion.ModificationUser = UsuarioSistema;

            if (estado == SuscripcionMercadoPagoService.EstadoAutorizada)
            {
                return (true, "Suscripción en período de gracia",
                    $"Período vencido el {finPeriodo:yyyy-MM-dd}; gracia hasta {finGracia:yyyy-MM-dd}.",
                    $"No recibimos el pago de renovación de tu suscripción. Tenés tiempo hasta el {finGracia:dd/MM/yyyy} para regularizarla.");
            }

            return (true, "Suscripción pausada en período de gracia",
                $"Suspendida el {finPeriodo:yyyy-MM-dd}; gracia hasta {finGracia:yyyy-MM-dd}.",
                $"Tu suscripción está pausada. Tenés tiempo hasta el {finGracia:dd/MM/yyyy} para reanudarla antes de que se suspenda el acceso.");
        }

        private (bool Cambio, string Accion, string Detalle, string? Aviso) SuspenderLicencia(
            Licencia licencia,
            SuscripcionMercadoPago suscripcion,
            string estado,
            DateTime ahora)
        {
            licencia.Activo = false;
            licencia.ModificationDate = ahora;
            licencia.ModificationUser = UsuarioSistema;

            if (estado == SuscripcionMercadoPagoService.EstadoCancelada
                || estado == SuscripcionMercadoPagoService.EstadoExpirada)
            {
                var finPeriodo = suscripcion.FechaFinPeriodo ?? ahora;
                if (!suscripcion.FechaFinPeriodo.HasValue)
                    suscripcion.FechaFinPeriodo = finPeriodo;
                var cancelada = estado == SuscripcionMercadoPagoService.EstadoCancelada;
                return (true,
                    cancelada ? "Suscripción cancelada finalizada" : "Suscripción expirada finalizada",
                    $"Período pagado finalizado el {finPeriodo:yyyy-MM-dd}; licencia suspendida.",
                    cancelada
                        ? "Tu suscripción cancelada llegó al fin del período pagado y el acceso quedó suspendido."
                        : "Tu suscripción expiró y el acceso quedó suspendido.");
            }

            var fin = ObtenerFinPeriodoEfectivo(suscripcion) ?? ahora;
            if (!suscripcion.FechaFinPeriodo.HasValue)
                suscripcion.FechaFinPeriodo = fin;
            if (!suscripcion.GraciaHasta.HasValue || suscripcion.GraciaHasta.Value <= fin)
            {
                suscripcion.GraciaHasta = fin.AddDays(_graciaDias);
                suscripcion.ModificationDate = ahora;
                suscripcion.ModificationUser = UsuarioSistema;
            }
            var graciaHasta = suscripcion.GraciaHasta.Value;

            if (estado == SuscripcionMercadoPagoService.EstadoAutorizada)
            {
                return (true, "Suscripción vencida",
                    $"Venció el período de gracia ({graciaHasta:yyyy-MM-dd}); licencia suspendida.",
                    "Tu suscripción venció por falta de pago y el acceso quedó suspendido. Regularizá el pago para reactivarla.");
            }

            return (true, "Suscripción pausada vencida",
                $"Venció el período de gracia ({graciaHasta:yyyy-MM-dd}); licencia suspendida.",
                "Tu suscripción pausada superó el período de gracia y el acceso quedó suspendido.");
        }

        private static DateTime? ObtenerFinPeriodoEfectivo(SuscripcionMercadoPago suscripcion)
        {
            if (suscripcion.FechaFinPeriodo.HasValue)
                return suscripcion.FechaFinPeriodo;
            if (suscripcion.FechaProximoPago.HasValue)
                return suscripcion.FechaProximoPago;
            if (suscripcion.FechaInicio.HasValue)
                return suscripcion.FechaInicio.Value.AddMonths(Math.Max(1, suscripcion.FrecuenciaMeses));
            return null;
        }

        private async Task AgregarAuditoriaAsync(int idLicencia, string accion, string detalle, DateTime ahora)
        {
            await _unitOfWork.Repository<AuditoriaAdmin>().AddAsync(new AuditoriaAdmin
            {
                IdLicenciaAfectada = idLicencia,
                Accion = accion,
                Detalle = detalle,
                Usuario = UsuarioSistema,
                Fecha = ahora
            });
        }
    }

    /// <summary>
    /// Helpers compartidos para registrar avisos de suscripción in-app y por email.
    /// Los llamadores deben estar en un scope de sistema acotado.
    /// </summary>
    internal static class SuscripcionAvisos
    {
        public static async Task CrearNotificacionesAsync(
            IUnitOfWork unitOfWork,
            int idLicencia,
            string mensaje,
            DateTime ahora,
            CancellationToken cancellationToken = default)
        {
            var usuarios = await unitOfWork.Repository<Usuario>().Query()
                .AsNoTracking()
                .Where(u => u.IdLicencia == idLicencia && u.Rol == Roles.Administrador && u.Activo)
                .Select(u => u.Id)
                .ToListAsync(cancellationToken);
            if (usuarios.Count == 0)
                return;

            var fecha = ahora.Date;
            var repo = unitOfWork.Repository<Notificacion>();
            foreach (var idUsuario in usuarios)
            {
                var existente = await repo.Query()
                    .FirstOrDefaultAsync(n => n.IdLicencia == idLicencia
                        && n.IdUsuario == idUsuario
                        && n.Tipo == TipoNotificacion.Suscripcion
                        && n.FechaReferencia == fecha, cancellationToken);
                if (existente != null)
                {
                    existente.Mensaje = mensaje;
                    existente.Leida = false;
                    existente.FechaLeida = null;
                    continue;
                }

                await repo.AddAsync(new Notificacion
                {
                    IdLicencia = idLicencia,
                    IdUsuario = idUsuario,
                    Tipo = TipoNotificacion.Suscripcion,
                    FechaReferencia = fecha,
                    Mensaje = mensaje,
                    Leida = false
                });
            }
        }

        public static async Task EnviarEmailsAsync(
            IEmailService? emailService,
            IUnitOfWork unitOfWork,
            ILogger logger,
            int idLicencia,
            string asunto,
            string mensaje,
            CancellationToken cancellationToken = default)
        {
            if (emailService == null)
                return;

            try
            {
                var marcaEmail = await ResolverMarcaEmailAsync(unitOfWork, logger, idLicencia, cancellationToken);
                var usuarios = await unitOfWork.Repository<Usuario>().Query()
                    .AsNoTracking()
                    .Where(u => u.IdLicencia == idLicencia && u.Rol == Roles.Administrador && u.Activo)
                    .ToListAsync(cancellationToken);
                foreach (var usuario in usuarios.Where(u => !string.IsNullOrWhiteSpace(u.Email)))
                {
                    try
                    {
                        await emailService.EnviarAvisoSuscripcionAsync(
                            usuario.Email,
                            usuario.Nombre,
                            asunto,
                            mensaje,
                            $"Licencia:{idLicencia}",
                            marcaEmail);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "No se pudo enviar el aviso de suscripción al usuario {IdUsuario}", usuario.Id);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudieron cargar los administradores para avisos de suscripción");
            }
        }

        /// <summary>
        /// Resuelve en servidor la marca de email de la licencia (los llamadores
        /// están en un system scope acotado). Ante cualquier error cae a RindeCampo
        /// (null) para no bloquear el aviso.
        /// </summary>
        private static async Task<MarcaEmailDto?> ResolverMarcaEmailAsync(
            IUnitOfWork unitOfWork,
            ILogger logger,
            int idLicencia,
            CancellationToken cancellationToken)
        {
            try
            {
                var licencia = await unitOfWork.Repository<Licencia>().Query()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(l => l.Id == idLicencia, cancellationToken);
                if (licencia == null)
                    return null;

                var marca = await MarcaAsesorResolucion.ResolverMarcaEfectivaAsync(
                    unitOfWork, licencia, null, cancellationToken);
                return EmailMarcaHelper.CrearDesdeMarca(marca);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "No se pudo resolver la marca de email para la licencia {IdLicencia}; se usa RindeCampo.",
                    idLicencia);
                return null;
            }
        }
    }
}
