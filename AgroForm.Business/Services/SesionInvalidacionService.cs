using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace AgroForm.Business.Services
{
    /// <summary>
    /// Invalidación explícita del cache de sesión (TTL 60 s) ante cambios de
    /// usuario o licencia que afectan la autorización de la cookie.
    /// </summary>
    public class SesionInvalidacionService : ISesionInvalidacionService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly ITenantScopeAccessor _tenantAccessor;
        private readonly IMemoryCache _cache;
        private readonly ILogger<SesionInvalidacionService> _logger;

        public SesionInvalidacionService(
            IUnitOfWork unitOfWork,
            ITenantScopeAccessor tenantAccessor,
            IMemoryCache cache,
            ILogger<SesionInvalidacionService> logger)
        {
            _unitOfWork = unitOfWork;
            _tenantAccessor = tenantAccessor;
            _cache = cache;
            _logger = logger;
        }

        public void InvalidarUsuario(int idUsuario)
        {
            if (idUsuario <= 0)
                return;

            _cache.Remove(UtilidadService.ObtenerClaveCacheSesion(idUsuario));
        }

        public async Task InvalidarLicenciaAsync(int idLicencia)
        {
            if (idLicencia <= 0)
                return;

            try
            {
                List<int> idsUsuarios;

                // Usuarios tiene RLS estricta y query filter fail-closed: la
                // resolución de ids necesita un scope de sistema acotado.
                using (_tenantAccessor.BeginSystemScope("invalidación de sesiones por licencia"))
                {
                    idsUsuarios = await _unitOfWork.Repository<Usuario>().Query()
                        .AsNoTracking()
                        .Where(u => u.IdLicencia == idLicencia)
                        .Select(u => u.Id)
                        .ToListAsync();
                }

                foreach (var idUsuario in idsUsuarios)
                    InvalidarUsuario(idUsuario);
            }
            catch (Exception ex)
            {
                // La invalidación es best-effort: no debe romper la operación
                // que ya persistió el cambio; el TTL máximo sigue siendo 60 s.
                _logger.LogError(ex, "No se pudieron invalidar las sesiones de la licencia {IdLicencia}", idLicencia);
            }
        }
    }
}
