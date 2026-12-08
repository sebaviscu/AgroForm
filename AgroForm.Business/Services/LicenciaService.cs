using AgroForm.Business.Contracts;
using AgroForm.Data.DBContext;
using AgroForm.Data.Repository;
using AgroForm.Model;
using AgroForm.Model.Actividades;
using AgroForm.Model.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static AgroForm.Model.EnumClass;

namespace AgroForm.Business.Services
{
    public class LicenciaService : ServiceBase<Licencia>, ILicenciaService
    {

        public readonly IGenericRepository<PagoLicencia> _pagoLicenciaRepository;
        private readonly ITenantScopeAccessor _tenantAccessor;

        public LicenciaService(IUnitOfWork unitOfWork, ILogger<ServiceBase<Licencia>> logger, IUserContext userContext, ITenantScopeAccessor tenantAccessor)
            : base(unitOfWork, logger, userContext)
        {
            _pagoLicenciaRepository = _unitOfWork.Repository<PagoLicencia>();
            _tenantAccessor = tenantAccessor;
        }

        public override async Task<OperationResult<Licencia>> GetByIdAsync(int id)
        {
            try
            {
                // La consola de administración (SuperAdmin) necesita ver los pagos
                // de cualquier licencia. Es un scope de sistema explícito.
                using var scope = _userContext.IsSuperAdmin
                    ? _tenantAccessor.BeginSystemScope("consulta admin de licencia")
                    : null;

                var query = GetQuery().Include(_ => _.PagoLicencias).FirstOrDefaultAsync(l => l.Id == id);
                var licencia = await query;

                if (licencia == null)
                    return OperationResult<Licencia>.Failure("No se encontró la licencia", "NOT_FOUND");

                return OperationResult<Licencia>.SuccessResult(licencia);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer la licencia con ID {Id}", id);
                return OperationResult<Licencia>.Failure($"Ocurrió un problema al leer la licencia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> CreatePagarLicencia(PagoLicencia pagoLicencia)
        {
            try
            {
                // Los pagos se gestionan desde la consola de SuperAdmin, que
                // registra pagos de cualquier licencia.
                using var scope = _userContext.IsSuperAdmin
                    ? _tenantAccessor.BeginSystemScope("registro de pago de licencia")
                    : null;

                await _pagoLicenciaRepository.AddAsync(pagoLicencia);
                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al pagar la licencia");
                return OperationResult.Failure($"Ocurrio un error al pagar la licencia.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult> DeletePagoLicencia(int idPagoLicencia)
        {
            try
            {
                using var scope = _userContext.IsSuperAdmin
                    ? _tenantAccessor.BeginSystemScope("baja de pago de licencia")
                    : null;

                // DeleteByIdAsync respeta el filtro de licencia.
                var eliminado = await _pagoLicenciaRepository.DeleteByIdAsync(idPagoLicencia);
                if (!eliminado)
                    return OperationResult.Failure("El pago no existe.", "NOT_FOUND");

                await _unitOfWork.SaveAsync();
                return OperationResult.SuccessResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar el pago de la licencia");
                return OperationResult.Failure($"Ocurrio un error al eliminar el pago.", "DATABASE_ERROR");
            }
        }

        public async Task<OperationResult<Licencia>> CreateLicenseWithAdminAsync(Licencia licencia, string adminName, string adminEmail, string adminPassword)
        {
            try
            {
                // Alta de un tenant nuevo: es una operación administrativa que
                // escribe filas de otra licencia (usuario admin y visibilidades).
                using var _ = _tenantAccessor.BeginSystemScope("alta de licencia");

                await using var transaction = _unitOfWork.Context.Database.IsRelational()
                    ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                    : null;

                // 1. Validar si ya existe un usuario con ese email
                var userRepo = _unitOfWork.Repository<Usuario>();
                var existingUser = await userRepo.Query().FirstOrDefaultAsync(u => u.Email == adminEmail);
                if (existingUser != null)
                {
                    return OperationResult<Licencia>.Failure("El email del administrador ya está en uso.", "EMAIL_ALREADY_EXISTS");
                }

                // 2. Crear la licencia
                await _repository.AddAsync(licencia);
                await _unitOfWork.SaveAsync(); // Guardamos para obtener el Id de la licencia

                // 3. Crear el usuario administrador asociado
                var passwordHash = UsuarioService.HashPassword(adminPassword);

                var user = new Usuario
                {
                    IdLicencia = licencia.Id,
                    Nombre = adminName,
                    Email = adminEmail,
                    Rol = Roles.Administrador,
                    Activo = true,
                    PasswordHash = passwordHash,
                    PasswordSalt = Array.Empty<byte>(),
                    EmailConfirmed = false,
                    IdMonedaReferencia = (int)Monedas.DolarOficial
                };

                await userRepo.AddAsync(user);
                await _unitOfWork.SaveAsync();

                // 4. Poblar LicenciasCultivos con todos los cultivos globales (IdLicencia == null)
                var cultivosGlobales = await _unitOfWork.Repository<Cultivo>()
                    .Query()
                    .Where(c => c.IdLicencia == null)
                    .ToListAsync();

                if (cultivosGlobales.Count > 0)
                {
                    var licenciasCultivos = cultivosGlobales.Select(c => new LicenciasCultivos
                    {
                        IdLicencia = licencia.Id,
                        IdCultivo = c.Id,
                        Activo = true,
                        Orden = c.Orden
                    }).ToList();

                    await _unitOfWork.Repository<LicenciasCultivos>().AddRangeAsync(licenciasCultivos);
                }

                // 5. Poblar LicenciasCatalogos con todos los catálogos globales (IdLicencia == null)
                var catalogosGlobales = await _unitOfWork.Repository<Catalogo>()
                    .Query()
                    .Where(c => c.IdLicencia == null)
                    .ToListAsync();

                if (catalogosGlobales.Count > 0)
                {
                    var licenciasCatalogos = catalogosGlobales.Select(c => new LicenciasCatalogos
                    {
                        IdLicencia = licencia.Id,
                        IdCatalogo = c.Id,
                        Activo = true
                    }).ToList();

                    await _unitOfWork.Repository<LicenciasCatalogos>().AddRangeAsync(licenciasCatalogos);
                }

                // 6. Guardar todas las relaciones
                await _unitOfWork.SaveAsync();

                if (transaction != null)
                    await transaction.CommitAsync();

                return OperationResult<Licencia>.SuccessResult(licencia);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear la licencia con su administrador");
                return OperationResult<Licencia>.Failure($"Error al crear la licencia.", "DATABASE_ERROR");
            }
        }

    }
}
