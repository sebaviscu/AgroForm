using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Model;
using AgroForm.Model.Auditoria;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Persistencia de la auditoría de emails. No hereda de ServiceBase porque
    /// EmailEnviado es una entidad global de plataforma (sin EntityBase ni licencia).
    /// La tabla es global sensible: la RLS sólo permite lectura/escritura dentro
    /// de un scope de sistema explícito, por lo que cada operación lo abre acotado.
    /// </summary>
    public class EmailAuditoriaService : IEmailAuditoriaService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ILogger<EmailAuditoriaService> _logger;
        private readonly IUserContext _userContext;
        private readonly ITenantScopeAccessor _tenantAccessor;

        public EmailAuditoriaService(
            IUnitOfWork unitOfWork,
            ILogger<EmailAuditoriaService> logger,
            IUserContext userContext,
            ITenantScopeAccessor tenantAccessor)
        {
            _unitOfWork = unitOfWork;
            _logger = logger;
            _userContext = userContext;
            _tenantAccessor = tenantAccessor;
        }

        public async Task RegistrarAsync(EmailEnviado email, CancellationToken ct = default)
        {
            try
            {
                if (email.Fecha == default)
                    email.Fecha = TimeHelper.GetArgentinaTime();

                // La auditoría puede dispararse fuera de un scope (registro,
                // activación, avisos): se abre un scope de sistema acotado al
                // insert y se cierra antes de volver.
                using var _ = _tenantAccessor.BeginSystemScope("auditoría de email");
                await _unitOfWork.Repository<EmailEnviado>().AddAsync(email);
                await _unitOfWork.SaveAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo registrar la auditoría del email '{Tipo}'.", email.Tipo);
                try
                {
                    // Si el Save falló, la entidad puede quedar Added en el change tracker
                    // del request y romper el próximo Save. Se desacopla del contexto.
                    var entry = _unitOfWork.Context.Entry(email);
                    if (entry.State != EntityState.Detached)
                        entry.State = EntityState.Detached;
                }
                catch
                {
                    // La auditoría es best-effort: nunca debe propagar.
                }
            }
        }

        public async Task<IReadOnlyList<EmailEnviadoResumen>> ListarAsync(EmailEnviadoFiltro filtro,
            CancellationToken ct = default)
        {
            if (!_userContext.IsSuperAdmin)
            {
                _logger.LogWarning("Consulta de mails enviados rechazada: el usuario no es SuperAdmin.");
                return Array.Empty<EmailEnviadoResumen>();
            }

            filtro ??= new EmailEnviadoFiltro();
            var tope = Math.Clamp(filtro.Tope, 1, 5000);

            using var _ = _tenantAccessor.BeginSystemScope("consulta de mails enviados");
            var query = _unitOfWork.Repository<EmailEnviado>().Query().AsNoTracking();

            if (filtro.Desde.HasValue)
                query = query.Where(e => e.Fecha >= filtro.Desde.Value.Date);

            if (filtro.Hasta.HasValue)
            {
                var hasta = filtro.Hasta.Value.Date;
                if (hasta < DateTime.MaxValue.Date)
                {
                    var hastaExclusivo = hasta.AddDays(1);
                    query = query.Where(e => e.Fecha < hastaExclusivo);
                }
                else
                {
                    // Evita ArgumentOutOfRangeException con Hasta = 9999-12-31.
                    query = query.Where(e => e.Fecha <= hasta);
                }
            }

            if (!string.IsNullOrWhiteSpace(filtro.Tipo))
            {
                var tipo = filtro.Tipo.Trim();
                query = query.Where(e => e.Tipo == tipo);
            }

            if (!string.IsNullOrWhiteSpace(filtro.Estado))
            {
                var estado = filtro.Estado.Trim();
                query = query.Where(e => e.Estado == estado);
            }

            if (!string.IsNullOrWhiteSpace(filtro.Texto))
            {
                var texto = filtro.Texto.Trim();
                query = query.Where(e =>
                    e.Destinatarios.Contains(texto)
                    || e.Asunto.Contains(texto)
                    || (e.Referencia != null && e.Referencia.Contains(texto)));
            }

            return await query
                .OrderByDescending(e => e.Fecha)
                .ThenByDescending(e => e.Id)
                .Take(tope)
                .Select(e => new EmailEnviadoResumen
                {
                    Id = e.Id,
                    Fecha = e.Fecha,
                    Tipo = e.Tipo,
                    Destinatarios = e.Destinatarios,
                    Asunto = e.Asunto,
                    Estado = e.Estado,
                    Error = e.Error,
                    Emisor = e.Emisor,
                    Referencia = e.Referencia
                })
                .ToListAsync(ct);
        }

        public async Task<EmailEnviado?> ObtenerAsync(long id, CancellationToken ct = default)
        {
            if (!_userContext.IsSuperAdmin)
            {
                _logger.LogWarning("Consulta de mail enviado rechazada: el usuario no es SuperAdmin.");
                return null;
            }

            using var _ = _tenantAccessor.BeginSystemScope("consulta de mail enviado");
            return await _unitOfWork.Repository<EmailEnviado>().Query()
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == id, ct);
        }
    }
}
