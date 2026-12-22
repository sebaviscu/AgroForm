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

        // La consola de licencias escribe tablas globales (Licencias). Se abre
        // un scope de sistema explícito para que la escritura use el login de
        // sistema y el rol de aplicación quede sólo con SELECT sobre Licencias.
        public override async Task<OperationResult<Licencia>> CreateAsync(Licencia entity)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("alta de licencia")
                : null;
            return await base.CreateAsync(entity);
        }

        public override async Task<OperationResult<List<Licencia>>> CreateRangeAsync(List<Licencia> entityList)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("alta de licencias")
                : null;
            return await base.CreateRangeAsync(entityList);
        }

        public override async Task<OperationResult<Licencia>> UpdateAsync(Licencia entity)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("actualización de licencia")
                : null;
            return await base.UpdateAsync(entity);
        }

        public override async Task<OperationResult<List<Licencia>>> UpdateRangeAsync(List<Licencia> entityList)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("actualización de licencias")
                : null;
            return await base.UpdateRangeAsync(entityList);
        }

        public override async Task<OperationResult> DeleteAsync(int id)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("baja de licencia")
                : null;
            return await base.DeleteAsync(id);
        }

        public override async Task<OperationResult> DeleteRangeAsync(List<int> ids)
        {
            using var scope = _userContext.IsSuperAdmin
                ? _tenantAccessor.BeginSystemScope("baja de licencias")
                : null;
            return await base.DeleteRangeAsync(ids);
        }

        public async Task<OperationResult<Licencia>> CreateLicenseWithAdminAsync(Licencia licencia, string adminName, string adminEmail, string adminPassword)
        {
            try
            {
                // Alta de un tenant nuevo: es una operación administrativa que
                // escribe filas de otra licencia (usuario admin y visibilidades).
                using var _ = _tenantAccessor.BeginSystemScope("alta de licencia");

                var adminEmailNormalizado = UsuarioService.NormalizarEmail(adminEmail);
                var strategy = _unitOfWork.Context.Database.CreateExecutionStrategy();

                return await strategy.ExecuteAsync(async () =>
                {
                    // Si el execution strategy reintenta tras un error transitorio, la
                    // transacción anterior se revirtió: limpiar tracker y resetear el Id
                    // de identidad para no reinsertar la licencia con un Id ya asignado.
                    _unitOfWork.Context.ChangeTracker.Clear();
                    licencia.Id = 0;

                    await using var transaction = _unitOfWork.Context.Database.IsRelational()
                        ? await _unitOfWork.Context.Database.BeginTransactionAsync()
                        : null;

                    // 1. Validar si ya existe un usuario con ese email
                    var userRepo = _unitOfWork.Repository<Usuario>();
                    var existingUser = await userRepo.Query().FirstOrDefaultAsync(u => u.Email == adminEmailNormalizado);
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
                        Email = adminEmailNormalizado,
                        Rol = Roles.Administrador,
                        Activo = true,
                        PasswordHash = passwordHash,
                        PasswordSalt = Array.Empty<byte>(),
                        // El alta administrativa no pasa por el flujo de activación por mail.
                        EmailConfirmed = true,
                        IdMonedaReferencia = (int)Monedas.DolarOficial
                    };

                    await userRepo.AddAsync(user);
                    await _unitOfWork.SaveAsync();

                    // 4. Poblar cultivos y catálogos globales para la licencia nueva.
                    await LicenciaProvisioningHelper.SembrarCatalogosYCultivosAsync(_unitOfWork, licencia.Id);

                    // 5. Guardar todas las relaciones
                    await _unitOfWork.SaveAsync();

                    if (transaction != null)
                        await transaction.CommitAsync();

                    return OperationResult<Licencia>.SuccessResult(licencia);
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear la licencia con su administrador");
                return OperationResult<Licencia>.Failure($"Error al crear la licencia.", "DATABASE_ERROR");
            }
        }

    }
}
